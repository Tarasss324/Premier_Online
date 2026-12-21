param(
    [string]$Target, [string]$Suite, [string]$Environment, [string]$Browser,
    [string]$Workers, [string]$ResultsDirectory,
    [switch]$AllowOperations, [switch]$AllowProduction,
    [switch]$ValidateOnly, [switch]$PlanOnly, [switch]$NoBuild, [switch]$CheckCredentials
)
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Test-RunPlan.psm1') -Force
$projectRoot = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
Push-Location $projectRoot
try {
    $eventName = $env:GITHUB_EVENT_NAME
    $isCi = -not [string]::IsNullOrEmpty($eventName)
    if ($isCi -and $eventName -notin @('push', 'pull_request', 'workflow_dispatch')) { throw 'Unsupported workflow event.' }
    $manual = -not $isCi -or $eventName -eq 'workflow_dispatch'
    if (-not $PSBoundParameters.ContainsKey('Target')) { $Target = if ($manual -and $env:INPUT_TARGET) { $env:INPUT_TARGET } else { 'All' } }
    if (-not $PSBoundParameters.ContainsKey('Suite')) { $Suite = if (-not $manual) { 'Unit' } elseif ($env:INPUT_SUITE) { $env:INPUT_SUITE } else { 'All' } }
    if (-not $PSBoundParameters.ContainsKey('Environment')) { $Environment = if (-not $manual) { 'DEMO' } elseif ($env:INPUT_ENVIRONMENT) { $env:INPUT_ENVIRONMENT } else { 'STAGE' } }
    if (-not $PSBoundParameters.ContainsKey('Browser')) { $Browser = if ($manual -and $env:INPUT_BROWSER) { $env:INPUT_BROWSER } else { 'chromium' } }
    if (-not $PSBoundParameters.ContainsKey('Workers')) { $Workers = if ($manual -and $env:INPUT_WORKERS) { $env:INPUT_WORKERS } else { '1' } }
    if (-not $PSBoundParameters.ContainsKey('AllowOperations')) { $AllowOperations = $env:INPUT_ALLOW_OPERATIONS -eq 'true' }
    if (-not $PSBoundParameters.ContainsKey('AllowProduction')) { $AllowProduction = $env:INPUT_ALLOW_PRODUCTION -eq 'true' }
    if ($Environment -notin @('STAGE', 'PROD', 'DEMO')) { throw 'Unknown environment.' }
    if ($Browser -notin @('chromium', 'firefox', 'webkit')) { throw 'Unknown browser.' }
    if ($Workers -notin @('1', '2', '4')) { throw 'Workers must be 1, 2 or 4.' }
    if ($manual -and $isCi -and $env:GITHUB_REF_NAME -ne $env:DEFAULT_BRANCH) { throw 'Live tests must run from the default branch.' }
    if (-not $manual) { $Target = 'All'; $Suite = 'Unit'; $Environment = 'DEMO'; $Browser = 'chromium'; $Workers = '1' }
    $plan = Get-TestRunPlan -Target $Target -Suite $Suite
    $Target = $plan.Target
    $Suite = $plan.Suite
    $Environment = $Environment.ToUpperInvariant()
    $Browser = $Browser.ToLowerInvariant()
    if (-not $manual -and $eventName -eq 'push') {
        $plan.Filter = 'TestCategory=Unit|CaseId=AUTH-019'
        $plan.NeedsBrowser = $true
    }
    if ($PlanOnly) { $plan | ConvertTo-Json -Depth 4; exit 0 }
    if ($manual -and $plan.NeedsOperations -and -not $AllowOperations) { throw "Selected target=$Target suite=$Suite includes Premier or WordPress operations. In Run workflow enable 'allow_operations', or pass -AllowOperations locally. DemoQA and the approved fixed Finmore demo do not require this checkbox." }
    if ($plan.NeedsPremier -and $Environment -eq 'PROD' -and -not $AllowProduction) { throw 'PROD requires explicit AllowProduction.' }
    if ($plan.NeedsPremier -and $Environment -notin @('STAGE', 'PROD')) { throw 'Premier requires STAGE or explicitly enabled PROD.' }

    if (-not $isCi -and -not $NoBuild -and -not $ValidateOnly) {
        & dotnet build TestProject.csproj --no-restore --nologo
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        & dotnet build tools/TestReporting.Tests/TestReporting.Tests.csproj --no-restore --nologo
        if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    }
    if (-not $isCi) {
        $keys = @($plan.RequiredSettings)
        $files = @(Join-Path $projectRoot '.env')
        if ($plan.NeedsPremier) {
            $keys += @('BASE_URL', 'PREMIER_STAGE_URL')
            $files += Join-Path $projectRoot ('.env.' + $Environment.ToLowerInvariant())
        }
        Import-LocalTestSettings -Keys $keys -Files $files -AssemblyDirectory (Join-Path $projectRoot 'bin/Debug/net10.0')
    }
    if ($plan.NeedsPremier) {
        $policy = Get-Content Config/environments.json -Raw | ConvertFrom-Json
        $env:TEST_ENV = $Environment.ToLowerInvariant()
        $env:ALLOW_PRODUCTION_TESTS = if ($Environment -eq 'PROD') { 'true' } else { 'false' }
        if ($Environment -eq 'PROD') { $env:BASE_URL = (Get-Content Config/sites.json -Raw | ConvertFrom-Json).Premier.ProductionUrl }
        else {
            $stageUrl = if ($env:PREMIER_STAGE_URL) { $env:PREMIER_STAGE_URL } elseif (-not $isCi) { $env:BASE_URL } else { $null }
            $uri = $null
            if ([string]::IsNullOrWhiteSpace($stageUrl) -or
                -not [Uri]::TryCreate([string]$stageUrl, [UriKind]::Absolute, [ref]$uri) -or
                $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment -or
                $uri.Host -in $policy.ProductionHosts -or $uri.Host -notin $policy.AllowedHosts.stage) {
                throw 'Premier STAGE requires PREMIER_STAGE_URL with an approved HTTPS non-production host listed in Config/environments.json. Production URLs are not accepted as STAGE.'
            }
            $env:BASE_URL = $uri.AbsoluteUri
        }
    }
    if (-not $ValidateOnly -or $CheckCredentials) {
        $missing = @($plan.RequiredSettings | Where-Object { [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($_)) })
        if ($missing.Count) { throw ('Missing selected-suite settings: ' + ($missing -join ', ')) }
    }
    if ($ValidateOnly) {
        if ($isCi -and $env:GITHUB_OUTPUT) {
            "needs_browser=$($plan.NeedsBrowser.ToString().ToLowerInvariant())" | Add-Content -LiteralPath $env:GITHUB_OUTPUT
        }
        Write-Output "Validated: target=$Target environment=$Environment browser=$Browser suite=$Suite workers=$Workers"
        exit 0
    }
    if ('Finmore' -in $plan.Targets) { $env:FINMORE_ALLOW_AUTH_OPERATIONS = 'true' }
    if ($plan.TargetIgnored) { Write-Output 'Unit selected: target is not applied; no site tests run.' }
    $env:PLAYWRIGHT_BROWSER = $Browser
    $env:TEST_TARGET = $Target
    $env:TEST_SUITE = if (-not $manual -and $eventName -eq 'push') { 'Unit + guest Smoke' } else { $Suite }
    if ($isCi) {
        $raw = $env:RAW_RESULTS
        if (-not $raw) { throw 'RAW_RESULTS is required in CI.' }
    } else {
        $base = if ($ResultsDirectory) { $ResultsDirectory } else { 'results/local' }
        $runId = (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
        $output = Join-Path $base "$runId-$Target-$Browser"
        $raw = Join-Path $output 'raw'
    }
    New-Item -ItemType Directory -Force -Path "$raw/suite" | Out-Null
    $arguments = @('test', 'TestProject.csproj', '--no-build', '--no-restore', '--logger', 'trx;LogFileName=suite.trx', '--results-directory', "$raw/suite", '--nologo', '-v', 'minimal')
    if ($plan.Filter) { $arguments += @('--filter', $plan.Filter) }
    $arguments += @('--', "Playwright.BrowserName=$Browser", "NUnit.NumberOfTestWorkers=$Workers")
    & dotnet @arguments *> "$raw/suite.console.log"
    $suiteCode = $LASTEXITCODE
    Write-Output "Selected suite completed with exit code $suiteCode. Raw console remains local."
    if ($isCi) { exit $suiteCode }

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
finally { Pop-Location }
