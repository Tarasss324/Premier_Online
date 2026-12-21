[CmdletBinding()]
param(
    [string]$Profile, [string]$Browser, [string]$Workers, [string]$ResultsDirectory, [string]$Filter,
    [switch]$SuiteOnly,
    [switch]$ValidateOnly, [switch]$PlanOnly, [switch]$NoBuild, [switch]$CheckCredentials, [switch]$CheckConnectivity
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Test-RunPlan.psm1') -Force
$projectRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Push-Location $projectRoot
$preflightStage = 'configuration'
$missing = @()
try {
    $eventName = $env:GITHUB_EVENT_NAME
    $isCi = -not [string]::IsNullOrEmpty($eventName)
    if ($isCi -and $eventName -notin @('push', 'pull_request', 'workflow_dispatch')) { throw 'Unsupported workflow event.' }
    $manual = -not $isCi -or $eventName -eq 'workflow_dispatch'
    if (-not $PSBoundParameters.ContainsKey('Profile')) { $Profile = if ($manual -and $env:INPUT_PROFILE) { $env:INPUT_PROFILE } else { 'Unit' } }
    if (-not $PSBoundParameters.ContainsKey('Browser')) { $Browser = if ($manual -and $env:INPUT_BROWSER) { $env:INPUT_BROWSER } else { 'chromium' } }
    if (-not $PSBoundParameters.ContainsKey('Workers')) { $Workers = if ($manual -and $env:INPUT_WORKERS) { $env:INPUT_WORKERS } else { '1' } }
    if ($Browser -notin @('chromium', 'firefox', 'webkit')) { throw 'Unknown browser.' }
    if ($Workers -notin @('1', '2', '4')) { throw 'Workers must be 1, 2 or 4.' }
    if ($manual -and $isCi -and $Profile -ne 'Unit' -and $env:GITHUB_REF_NAME -ne $env:DEFAULT_BRANCH) {
        throw 'Manual site profiles must run from the default branch. Unit is allowed on feature branches without site secrets or Telegram.'
    }
    if (-not $manual) { $Profile = 'Unit'; $Browser = 'chromium'; $Workers = '1' }
    $plan = Get-TestProfile -Profile $Profile
    if (-not $manual -and $eventName -eq 'push') {
        $plan.Profile = 'CI-Smoke'
        $plan.Filter = 'TestCategory=Unit|CaseId=AUTH-019'
        $plan.NeedsBrowser = $true
        $plan.TargetEnvironment = 'DEMO'
    }
    $Profile = $plan.Profile
    $Target = $plan.Target
    $Suite = $plan.Suite
    $Browser = $Browser.ToLowerInvariant()
    if ($Filter) {
        # Parentheses prevent an OR expression from widening the approved site/suite scope.
        $plan.Filter = if ($plan.Filter) { "($($plan.Filter))&($Filter)" } else { $Filter }
    }
    if ($PlanOnly) { $plan | ConvertTo-Json -Depth 4; exit 0 }

    if (-not $isCi -and -not $NoBuild -and -not $ValidateOnly) {
        & dotnet build TestProject.csproj --no-restore --nologo
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & dotnet build tools/TestReporting.Tests/TestReporting.Tests.csproj --no-restore --nologo
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    if (-not $isCi) {
        Import-LocalTestSettings -Keys @($plan.RequiredSettings) -Files @(Join-Path $projectRoot '.env') -AssemblyDirectory (Join-Path $projectRoot 'bin/Debug/net10.0')
    }
    $preflightStage = 'credentials'
    if (-not $ValidateOnly -or $CheckCredentials) {
        $missing = @($plan.RequiredSettings | Where-Object { [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($_)) })
        if ($missing.Count) { throw ('Missing selected-suite settings: ' + ($missing -join ', ')) }
    }
    $preflightStage = 'connectivity'
    if (($CheckConnectivity -or (-not $isCi -and -not $ValidateOnly)) -and $plan.Targets.Count -gt 0) {
        $sites = Get-Content Config/sites.json -Raw | ConvertFrom-Json -AsHashtable
        $endpoint = [Uri]$sites[$Target].Url
        if ($endpoint.Scheme -ne 'https' -or $endpoint.UserInfo -or $endpoint.Query -or $endpoint.Fragment) {
            throw 'Configuration blocked: the profile requires a fixed approved HTTPS endpoint.'
        }
        try {
            # Public GET only: no credentials, redirects, browser state or test-data writes.
            $response = Invoke-WebRequest -Uri $endpoint.AbsoluteUri -Method Get -TimeoutSec 15 -MaximumRedirection 0 -SkipHttpErrorCheck
            if ([int]$response.StatusCode -lt 200 -or [int]$response.StatusCode -ge 300) { throw 'Unhealthy endpoint.' }
        }
        catch { throw "Connectivity failed for profile=$Profile. The public endpoint must return HTTP 2xx; no credentials were sent." }
    }
    if ($ValidateOnly) {
        if ($isCi -and $env:GITHUB_OUTPUT) {
            @(
                "needs_browser=$($plan.NeedsBrowser.ToString().ToLowerInvariant())"
                "profile=$Profile"; "target=$Target"; "suite=$Suite"
                "github_environment=$($plan.GitHubEnvironment)"
                "target_environment=$($plan.TargetEnvironment)"
            ) | Add-Content -LiteralPath $env:GITHUB_OUTPUT
        }
        Write-Output "Validated: profile=$Profile target=$Target environment=$($plan.TargetEnvironment) browser=$Browser suite=$Suite workers=$Workers"
        exit 0
    }
    if ('Finmore' -in $plan.Targets) { $env:FINMORE_ALLOW_AUTH_OPERATIONS = 'true' }
    if ($plan.TargetIgnored) { Write-Output 'Unit profile: shared tests only; no site tests run.' }
    $env:PLAYWRIGHT_BROWSER = $Browser
    $env:TEST_TARGET = $Target
    $env:TEST_PROFILE = $Profile
    $env:TARGET_ENVIRONMENT = $plan.TargetEnvironment
    $env:TEST_SUITE = if (-not $manual -and $eventName -eq 'push') { 'Unit + guest Smoke' } else { $Suite }
    if ($isCi) {
        $raw = $env:RAW_RESULTS
        if (-not $raw) { throw 'RAW_RESULTS is required in CI.' }
    } elseif ($SuiteOnly) {
        if (!$ResultsDirectory) { throw 'ResultsDirectory is required for SuiteOnly.' }
        $raw = $ResultsDirectory
    } else {
        $base = if ($ResultsDirectory) { $ResultsDirectory } else { 'results/local' }
        $runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
        $output = Join-Path $base "$runId-$Profile-$Browser"
        $raw = Join-Path $output 'raw'
    }
    New-Item -ItemType Directory -Force -Path "$raw/suite" | Out-Null
    $arguments = @('test', 'TestProject.csproj', '--no-build', '--no-restore', '--logger', 'trx;LogFileName=suite.trx', '--results-directory', "$raw/suite", '--nologo', '-v', 'minimal')
    if ($plan.Filter) { $arguments += @('--filter', $plan.Filter) }
    $arguments += @('--', "Playwright.BrowserName=$Browser", "NUnit.NumberOfTestWorkers=$Workers")
    & dotnet @arguments *> "$raw/suite.console.log"
    $suiteCode = $LASTEXITCODE
    Write-Output "Selected suite completed with exit code $suiteCode. Raw console remains local."
    if ($isCi -or $SuiteOnly) { exit $suiteCode }

    New-Item -ItemType Directory -Force -Path "$raw/reporter" | Out-Null
    & dotnet test tools/TestReporting.Tests/TestReporting.Tests.csproj --no-build --no-restore --logger 'trx;LogFileName=reporter.trx' --results-directory "$raw/reporter" *> "$raw/reporter.console.log"
    $reporterCode = $LASTEXITCODE
    $env:SUITE_OUTCOME = if ($suiteCode -eq 0) { 'success' } else { 'failure' }
    $env:REPORTER_OUTCOME = if ($reporterCode -eq 0) { 'success' } else { 'failure' }
    & dotnet run --no-build --project tools/TestReporting/TestReporting.csproj -- workflow-report $raw (Join-Path $output 'report')
    $reportCode = $LASTEXITCODE
    Write-Output "Local run results: $output (no Telegram sent)."
    if ($suiteCode -ne 0) { exit $suiteCode }
    if ($reporterCode -ne 0) { exit $reporterCode }
    exit $reportCode
}
catch {
    $originalFailure = $_
    # Only stage and allowlisted key names are persisted; never raw exceptions/values.
    if ($env:PREFLIGHT_STATUS_PATH) {
        try {
            $parent = Split-Path $env:PREFLIGHT_STATUS_PATH -Parent
            if ($parent) { New-Item -ItemType Directory -Force $parent | Out-Null }
            $allowed = @('WP_USER','WP_APP_PASSWORD','FINMORE_USER_EMAIL','FINMORE_USER_PASSWORD','FINMORE_ABSENT_EMAIL')
            @{stage=$preflightStage; missingSettings=@($missing | Where-Object { $_ -in $allowed })} |
                ConvertTo-Json | Set-Content -LiteralPath $env:PREFLIGHT_STATUS_PATH
        } catch { Write-Warning 'Safe preflight diagnostic could not be saved; original error retained.' }
    }
    throw $originalFailure
}
finally { Pop-Location }
