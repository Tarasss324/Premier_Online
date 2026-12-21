[CmdletBinding()]
param(
    [string]$Mode = 'STANDARD', [string]$Phase = 'full', [string]$Site,
    [string]$Profile, [string]$Filter, [string]$Browser = 'chromium', [string]$Workers = '1',
    [string]$OutputDirectory, [switch]$AllowTests, [switch]$AllowOperations, [switch]$SkipTests
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Push-Location $root
$checks = [ordered]@{}
$labels = @('Compilation','Static Analysis','Architecture','Test Execution','Functional Coverage','Stability','Code Review')
for ($i = 1; $i -le 7; $i++) {
    $checks["Q$i"] = [ordered]@{name=$labels[$i-1]; status='NOT RUN'; required=$i -le 4; detail=''}
}
$checks.Q5.detail = 'Manual coverage assessment required against approved scope.'
$checks.Q6.detail = 'Risk-based stability assessment required; no automatic retries.'
$checks.Q7.detail = 'Manual code review required; this script cannot approve its own changes.'
$nativeFailure = $false
$exitCode = 2; $automated = 'BLOCKED'; $status = 'BLOCKED'
$reason = 'Gate did not complete.'; $suiteOutcome = 'skipped'; $reporterOutcome = 'skipped'
$manifest = @()
$counts = @(); $out = $null; $raw = $null; $head = $null; $tree = @()
$phaseName = 'configuration'
function Stop-Gate([string]$Message) {
    $failure = [InvalidOperationException]::new($Message)
    $failure.Data['QualityGateSafe'] = $true
    throw $failure
}
function Run-Logged([string]$Name, [string]$Command, [string[]]$Arguments) {
    & $Command @Arguments *> (Join-Path $out "$Name.log")
    return $LASTEXITCODE
}
function Read-TestResult([string]$Path, [int]$CommandExit) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Stop-Gate 'Required TRX is unavailable.' }
    $settings = [System.Xml.XmlReaderSettings]::new()
    $settings.DtdProcessing = [System.Xml.DtdProcessing]::Prohibit
    $settings.XmlResolver = $null
    $reader = [System.Xml.XmlReader]::Create($Path, $settings)
    try { $doc = [System.Xml.XmlDocument]::new(); $doc.XmlResolver = $null; $doc.Load($reader) }
    finally { $reader.Dispose() }
    $ns = [System.Xml.XmlNamespaceManager]::new($doc.NameTable)
    $ns.AddNamespace('t', 'http://microsoft.com/schemas/VisualStudio/TeamTest/2010')
    $counter = $doc.SelectSingleNode('/t:TestRun/t:ResultSummary/t:Counters', $ns)
    $rows = @($doc.SelectNodes('/t:TestRun/t:Results/t:UnitTestResult', $ns))
    $executed = @($rows | Where-Object { $_.outcome -in @('Passed','Failed','Error','Timeout','Aborted') }).Count
    $failed = @($rows | Where-Object { $_.outcome -in @('Failed','Error','Timeout','Aborted') }).Count
    $passed = @($rows | Where-Object { $_.outcome -eq 'Passed' }).Count
    $skipped = @($rows | Where-Object { $_.outcome -in @('NotExecuted','Inconclusive','Pending') }).Count
    $unknown = $rows.Count - $executed - $skipped
    if ($null -eq $counter -or $rows.Count -eq 0 -or $executed -eq 0 -or
        [int]$counter.total -ne $rows.Count -or [int]$counter.executed -ne $executed -or
        [int]$counter.passed -ne $passed -or [int]$counter.failed -ne $failed -or $unknown -gt 0) {
        Stop-Gate 'TRX is empty, unexecuted, inconsistent or has unknown outcomes.'
    }
    $runOutcome = $doc.SelectSingleNode('/t:TestRun/t:ResultSummary', $ns).outcome
    if ($runOutcome -notin @('Completed','Passed','Failed')) { Stop-Gate 'TRX run did not complete.' }
    return [ordered]@{total=$rows.Count; executed=$executed; passed=$passed; failed=$failed; skipped=$skipped;
        command_exit=$CommandExit; status=$(if ($CommandExit -ne 0 -or $failed -gt 0 -or $runOutcome -eq 'Failed') { 'FAILED' }
            elseif ($skipped -gt 0) { 'PASSED WITH WARNINGS' } else { 'PASSED' })}
}
try {
    if ($Mode -cnotin @('MINIMAL','STANDARD','EXTENDED','DEEP') -or $Phase -cnotin @('full','build','test') -or
        $Browser -cnotin @('chromium','firefox','webkit') -or $Workers -notin @('1','2','4')) {
        $exitCode = 64; Stop-Gate 'Invalid mode, phase, browser or workers.'
    }
    # A unique subdirectory also prevents stale TRX files from satisfying this invocation.
    $base = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory, $root) } else { Join-Path $root 'results/quality-gate' }
    $out = Join-Path $base ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Import-Module (Join-Path $PSScriptRoot 'Test-RunPlan.psm1') -Force
    if (!$Profile) { $Profile = if ($Site -and $Site -ne 'All') { "$Site-All" } else { 'Unit' } }
    $plan = Get-TestProfile -Profile $Profile
    if ($Site -and $Site -cne $plan.Target) { Stop-Gate 'Site must match the selected approved profile.' }
    if ($Filter -match '[\r\n]' -or $Filter.Length -gt 2048) { $exitCode = 64; Stop-Gate 'Invalid filter.' }
    # The existing runner owns event/profile/filter policy, including PR and push overrides.
    $planArgs = @('-NoLogo','-NoProfile','-File',(Join-Path $PSScriptRoot 'Invoke-Tests.ps1'),
        '-Profile',$Profile,'-Browser',$Browser,'-Workers',$Workers,'-PlanOnly')
    if ($Filter) { $planArgs += @('-Filter',$Filter) }
    $planCode = Run-Logged 'resolved-plan' pwsh $planArgs
    if ($planCode -ne 0) { Stop-Gate 'Execution policy rejected the requested profile or workflow event.' }
    $plan = Get-Content (Join-Path $out 'resolved-plan.log') -Raw | ConvertFrom-Json
    $head = (& git rev-parse HEAD 2>$null)
    $tree = @(& git status --porcelain=v1 --untracked-files=all 2>$null)
    $changedPaths = @(& git diff --name-only HEAD) + @(& git ls-files --others --exclude-standard)
    foreach ($path in ($changedPaths | Sort-Object -Unique)) {
        if ($path -match '(^|/)(bin|obj|results|TestResults|node_modules)/') { continue }
        $manifest += [ordered]@{path=$path; sha256=$(if (Test-Path -LiteralPath $path -PathType Leaf) {
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        } else { $null })}
    }
    $checks.Q4.required = $Phase -ne 'build'
    if ($Phase -eq 'build') { $checks.Q4.status = 'NOT APPLICABLE'; $checks.Q4.detail = 'Explicit build-only scope.' }
    if ($Phase -eq 'test') {
        foreach ($q in @('Q1','Q2','Q3')) {
            $checks[$q].status = 'NOT APPLICABLE'; $checks[$q].required = $false
            $checks[$q].detail = 'Explicit test-only scope; build phase evidence must be assessed separately.'
        }
    }
    if ($Phase -ne 'build' -and !$SkipTests -and (!$AllowTests -or
        (($plan.NeedsOperations -or 'Finmore' -in $plan.Targets) -and !$AllowOperations))) {
        $checks.Q4.status = 'BLOCKED'; Stop-Gate 'Explicit test/operation permission is required.'
    }
    if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { Stop-Gate '.NET SDK is unavailable.' }
    if ($Phase -ne 'test') {
        $phaseName = 'compilation'
        $projects = @('TestProject.csproj','tools/TestReporting.Tests/TestReporting.Tests.csproj')
        foreach ($project in $projects) {
            $name = if ($project -eq 'TestProject.csproj') { 'main' } else { 'reporter' }
            $code = Run-Logged "restore-$name" dotnet @('restore', $project, '--ignore-failed-sources')
            if ($code -ne 0) { $checks.Q1.status = 'BLOCKED'; Stop-Gate 'Restore unavailable; inspect local logs.' }
            $code = Run-Logged "build-$name" dotnet @('build',$project,'--no-restore','--no-incremental','--nologo','-v','minimal')
            if ($code -ne 0) { $checks.Q1.status = 'FAILED'; $exitCode = $code; $nativeFailure = $true; Stop-Gate 'Compilation/analyzers failed; inspect local logs.' }
        }
        $checks.Q1.status = 'PASSED'
        $phaseName = 'static-analysis'
        $buildLogs = (Get-Content (Join-Path $out 'build-*.log') -Raw) -join "`n"
        $checks.Q2.status = if ($buildLogs -match '(?im)\bwarning\s+(?:[A-Z]+\d+|NU\d+)\b') { 'PASSED WITH WARNINGS' } else { 'PASSED' }
        $checks.Q2.detail = 'SDK and NUnit analyzers ran during build; formatting checks changed C# files only.'
        $changed = @(@(& git diff --name-only HEAD -- '*.cs') + @(& git ls-files --others --exclude-standard -- '*.cs')) |
            Sort-Object -Unique | Where-Object { (Test-Path -LiteralPath $_ -PathType Leaf) -and $_ -notmatch '(^|/)(bin|obj|results|TestResults)/' }
        foreach ($project in $projects) {
            $files = @($changed | Where-Object {
                if ($project -eq 'TestProject.csproj') { $_ -notlike 'tools/*' }
                else { $_ -like 'tools/TestReporting/*' -or $_ -like 'tools/TestReporting.Tests/*' }
            })
            if ($files.Count -gt 0) {
                $code = Run-Logged ('format-' + [IO.Path]::GetFileNameWithoutExtension($project)) dotnet (@('format',$project,
                    '--no-restore','--verify-no-changes','--severity','warn','--include') + $files)
                if ($code -ne 0) { $checks.Q2.status = 'FAILED'; $exitCode = $code; $nativeFailure = $true; Stop-Gate 'Changed C# formatting/static checks failed.' }
            }
        }
        $phaseName = 'architecture'
        $issues = @()
        $paths = @(& git ls-files -- '*.cs' '*.csproj') + @(& git ls-files --others --exclude-standard -- '*.cs' '*.csproj')
        foreach ($path in ($paths | Sort-Object -Unique)) {
            if (!(Test-Path -LiteralPath $path -PathType Leaf) -or $path -match '(^|/)(bin|obj|results|TestResults)/') { continue }
            $text = Get-Content -LiteralPath $path -Raw
            if ($text -match 'TechTalk\.SpecFlow|using\s+Reqnroll|PackageReference\s+Include="(?:Reqnroll|SpecFlow)[^"]*"') { $issues += "BDD dependency: $path" }
            if ($path -match '^(Pages|Components|Action|TestData)/' -and $text -match '\[(?:Test|TestCase|TestCaseSource)(?:\(|\])') { $issues += "Test below implementation layer: $path" }
            if ($path -match '\.csproj$' -and $text -notmatch '<TargetFramework>net10\.0</TargetFramework>') { $issues += "Unexpected target framework: $path" }
        }
        # Existing code is not refactored to satisfy stylistic rules; enforce the agreed boundaries only.
        $issues | Set-Content (Join-Path $out 'architecture.log')
        if ($issues.Count) { $checks.Q3.status = 'FAILED'; $exitCode = 1; Stop-Gate 'Architecture rules failed; inspect local logs.' }
        $checks.Q3.status = 'PASSED'
        $checks.Q3.detail = 'No BDD, no NUnit test entry points in implementation layers, net10.0 projects. Not a full architecture proof.'
    }
    if ($Phase -ne 'build' -and !$SkipTests) {
        $phaseName = 'test-execution'
        $raw = Join-Path $out 'raw'
        # Children cannot mutate the gate environment; reporter metadata is set explicitly below.
        $runnerArgs = @('-NoLogo','-NoProfile','-File',(Join-Path $PSScriptRoot 'Invoke-Tests.ps1'),
            '-Profile',$Profile,'-Browser',$Browser,'-Workers',$Workers,'-NoBuild','-SuiteOnly','-ResultsDirectory',$raw)
        if ($Filter) { $runnerArgs += @('-Filter',$Filter) }
        if ($env:GITHUB_EVENT_NAME) {
            # Preserve current workflow path for existing report generation and artifact steps.
            if (!$env:RAW_RESULTS) { Stop-Gate 'RAW_RESULTS is required in CI.' }
            $raw = $env:RAW_RESULTS
        }
        if ((Test-Path (Join-Path $raw 'suite/suite.trx')) -or (Test-Path (Join-Path $raw 'reporter/reporter.trx'))) {
            Stop-Gate 'Result directory already contains TRX; stale results cannot satisfy this invocation.'
        }
        $suiteCode = Run-Logged 'suite-command' pwsh $runnerArgs
        $suiteOutcome = if ($suiteCode -eq 0) { 'success' } else { 'failure' }
        New-Item -ItemType Directory -Force (Join-Path $raw 'reporter') | Out-Null
        $reporterCode = Run-Logged 'reporter-command' dotnet @('test','tools/TestReporting.Tests/TestReporting.Tests.csproj',
            '--no-build','--no-restore','--logger','trx;LogFileName=reporter.trx','--results-directory',(Join-Path $raw 'reporter'),'--nologo','-v','minimal')
        $reporterOutcome = if ($reporterCode -eq 0) { 'success' } else { 'failure' }
        # Preserve original runner failure even if TRX/report processing also fails.
        if ($suiteCode -ne 0) { $exitCode = $suiteCode; $nativeFailure = $true } elseif ($reporterCode -ne 0) { $exitCode = $reporterCode; $nativeFailure = $true } else { $exitCode = 1 }
        $checks.Q4.status = 'FAILED'
        $reportCode = 0
        if (!$env:GITHUB_EVENT_NAME) {
            $env:SUITE_OUTCOME = $suiteOutcome; $env:REPORTER_OUTCOME = $reporterOutcome
            $env:TEST_TARGET = $plan.Target; $env:TEST_PROFILE = $Profile; $env:TEST_SUITE = $plan.Suite
            $env:TARGET_ENVIRONMENT = $plan.TargetEnvironment; $env:PLAYWRIGHT_BROWSER = $Browser
            $reportCode = Run-Logged 'report' dotnet @('run','--no-build','--project','tools/TestReporting/TestReporting.csproj','--',
                'workflow-report',$raw,(Join-Path $out 'report'))
        }
        $counts += Read-TestResult (Join-Path $raw 'suite/suite.trx') $suiteCode
        $counts += Read-TestResult (Join-Path $raw 'reporter/reporter.trx') $reporterCode
        if ($reportCode -ne 0) { Stop-Gate 'HTML/summary generation failed; inspect local logs.' }
        if (@($counts | Where-Object { $_.status -eq 'FAILED' }).Count) { Stop-Gate 'Tests failed; original exit code retained.' }
        $checks.Q4.status = if (@($counts | Where-Object { $_.status -eq 'PASSED WITH WARNINGS' }).Count) { 'PASSED WITH WARNINGS' } else { 'PASSED' }
        $checks.Q4.detail = 'Suite and reporter both executed nonzero tests; counters checked independently.'
    } elseif ($SkipTests -and $Phase -ne 'build') {
        $checks.Q4.detail = 'Explicit --skip-tests; mandatory execution is incomplete.'
    }
    $automated = if ($checks.Q4.required -and $checks.Q4.status -eq 'NOT RUN') { 'NOT RUN' }
        elseif (@($checks.Values | Where-Object { $_.required -and $_.status -eq 'PASSED WITH WARNINGS' }).Count) { 'PASSED WITH WARNINGS' }
        else { 'PASSED' }
    $status = if ($automated -eq 'NOT RUN') { 'NOT RUN' } else { 'PASSED WITH WARNINGS' }
    $reason = 'Automated scope completed; Q5/Q6/Q7 require separate human/AI evidence. Partial phases do not certify a full gate.'
    $exitCode = 0
}
catch {
    # Do not serialize exception values, credential-bearing call logs, filter or environment values.
    $failed = @($checks.Values | Where-Object { $_.status -eq 'FAILED' }).Count -gt 0
    $automated = if ($failed -or $exitCode -eq 1) { 'FAILED' } else { 'BLOCKED' }
    $status = $automated
    $reason = if ($_.Exception.Data['QualityGateSafe']) { "Gate stopped at ${phaseName}: $($_.Exception.Message)" }
        else { "Gate stopped at $phaseName; inspect local logs. No raw exception is published." }
    if ($phaseName -eq 'static-analysis') { $checks.Q2.status = 'FAILED'; $automated = 'FAILED'; $status = 'FAILED' }
    if ($phaseName -eq 'architecture') { $checks.Q3.status = 'FAILED'; $automated = 'FAILED'; $status = 'FAILED' }
    if ($phaseName -eq 'test-execution') { $checks.Q4.status = 'FAILED'; $automated = 'FAILED'; $status = 'FAILED' }
    if ($status -eq 'FAILED' -and $exitCode -eq 2 -and !$nativeFailure) { $exitCode = 1 }
}
finally {
    if ($out) {
        $result = [ordered]@{schema_version=1; mode=$Mode; phase=$Phase; status=$status; automated_status=$automated;
            reason=$reason; exit_code=$exitCode; profile=$plan.Profile; requested_profile=$Profile; site=$plan.Target; browser=$Browser; workers=$Workers;
            revision=$head; working_tree_dirty=($tree.Count -gt 0); verified_state='working tree, not committed HEAD';
            working_tree_sources=@($manifest); completed_at=[DateTimeOffset]::UtcNow.ToString('o'); checks=$checks; test_runs=@($counts)}
        $result | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $out 'quality-gate.json')
        $summary = @("Quality Gate: $status (automated: $automated; phase: $Phase)")
        foreach ($key in $checks.Keys) { $summary += "$key $($checks[$key].name): $($checks[$key].status)" }
        $summary += $reason
        $summary | Set-Content (Join-Path $out 'summary.txt')
        $summary | Write-Output
        Write-Output "Gate artifacts: $out"
        if ($env:GITHUB_OUTPUT) {
            @("suite_outcome=$suiteOutcome", "reporter_outcome=$reporterOutcome", "gate_status=$status", "gate_directory=$out") |
                Add-Content -LiteralPath $env:GITHUB_OUTPUT
        }
    } else { Write-Output "Quality Gate: $status (configuration/usage; exit $exitCode)." }
    Pop-Location
}
exit $exitCode
