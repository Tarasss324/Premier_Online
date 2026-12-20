param([switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'
$eventName = $env:GITHUB_EVENT_NAME
$manual = $eventName -eq 'workflow_dispatch'
$environmentName = if ($manual) { $env:INPUT_ENVIRONMENT } else { 'DEMO' }
$browser = if ($manual) { $env:INPUT_BROWSER } else { 'chromium' }
$suite = if ($manual) { $env:INPUT_SUITE } else { 'Unit' }
$workers = if ($manual) { $env:INPUT_WORKERS } else { '1' }
if ($environmentName -notin @('STAGE', 'PROD', 'DEMO')) { throw 'Unknown environment.' }
if ($browser -notin @('chromium', 'firefox', 'webkit')) { throw 'Unknown browser.' }
if ($suite -notin @('All', 'Smoke', 'Regression', 'UI', 'API', 'E2E', 'Unit')) { throw 'Unknown suite.' }
if ($workers -notin @('1', '2', '4')) { throw 'Workers must be 1, 2 or 4.' }
if ($manual -and $env:GITHUB_REF_NAME -ne $env:DEFAULT_BRANCH) { throw 'Live tests must run from the default branch.' }
$includesPremier = $manual -and $suite -in @('All', 'Smoke', 'Regression', 'UI')
if ($manual -and $suite -ne 'Unit' -and $env:INPUT_ALLOW_OPERATIONS -ne 'true') {
    throw 'Live suites require explicit allow_operations for login and owned test-data changes.'
}
if ($includesPremier) {
    $policy = Get-Content Config/environments.json -Raw | ConvertFrom-Json
    if ($environmentName -eq 'PROD') {
        if ($env:INPUT_ALLOW_PRODUCTION -ne 'true') { throw 'PROD requires explicit allow_production.' }
        $env:TEST_ENV = 'prod'
        $env:BASE_URL = 'https://www.premieronline.com'
        $env:ALLOW_PRODUCTION_TESTS = 'true'
    } else {
        if ($environmentName -ne 'STAGE') { throw 'Premier requires STAGE or explicitly enabled PROD.' }
        $uri = $null
        if (-not [Uri]::TryCreate($env:PREMIER_STAGE_URL, [UriKind]::Absolute, [ref]$uri) -or
            $uri.Scheme -ne 'https' -or $uri.UserInfo -or $uri.Query -or $uri.Fragment) {
            throw 'Set PREMIER_STAGE_URL to an HTTPS STAGE address without credentials/query/fragment.'
        }
        if ($uri.Host -in $policy.ProductionHosts -or $uri.Host -notin $policy.AllowedHosts.stage) {
            throw 'STAGE host must be non-production and included in Config/environments.json.'
        }
        $env:TEST_ENV = 'stage'
        $env:BASE_URL = $uri.AbsoluteUri
        $env:ALLOW_PRODUCTION_TESTS = 'false'
    }
}
if ($ValidateOnly) {
    Write-Output "Validated: environment=$environmentName browser=$browser suite=$suite workers=$workers"
    exit 0
}
if ($manual -and $suite -in @('All', 'Regression', 'API')) {
    if (-not $env:WP_USER -or -not $env:WP_APP_PASSWORD) { throw 'WordPress fixture credentials are required.' }
}
if ($includesPremier -and (-not $env:TEST_USER_EMAIL -or -not $env:TEST_USER_PASSWORD)) {
    throw 'Premier fixture credentials are required.'
}
if ($manual -and $suite -in @('All', 'Smoke', 'Regression', 'UI', 'E2E')) {
    if (-not $env:FINMORE_USER_EMAIL -or -not $env:FINMORE_USER_PASSWORD) { throw 'Finmore demo fixture credentials are required.' }
    if ($suite -in @('All', 'Regression', 'UI') -and -not $env:FINMORE_ABSENT_EMAIL) {
        throw 'Finmore requires a guaranteed-absent fixture email.'
    }
    $env:FINMORE_ALLOW_AUTH_OPERATIONS = 'true'
}
$filters = @{
    Smoke = 'TestCategory=Smoke'; Regression = 'TestCategory=Regression'
    UI = 'TestCategory=UI'; API = 'TestCategory=API'; E2E = 'TestCategory=E2E'; Unit = 'TestCategory=Unit'
}
$filter = if ($suite -eq 'All') { $null } else { $filters[$suite] }
if (-not $manual -and $eventName -eq 'push') {
    $filter = 'TestCategory=Unit|CaseId=AUTH-019'
}
$raw = $env:RAW_RESULTS
if (-not $raw) { throw 'RAW_RESULTS is required.' }
New-Item -ItemType Directory -Force -Path "$raw/suite" | Out-Null
$arguments = @('test', 'TestProject.csproj', '--no-build', '--no-restore', '--logger', 'trx;LogFileName=suite.trx', '--results-directory', "$raw/suite", '--nologo', '-v', 'minimal')
if ($filter) { $arguments += @('--filter', $filter) }
$arguments += @('--', "Playwright.BrowserName=$browser", "NUnit.NumberOfTestWorkers=$workers")
# Raw failure snapshots may contain form values: keep stdout local, never upload it.
& dotnet @arguments *> "$raw/suite.console.log"
$code = $LASTEXITCODE
Write-Output "Test suite completed with exit code $code. Sanitized details are in the report artifact."
exit $code
