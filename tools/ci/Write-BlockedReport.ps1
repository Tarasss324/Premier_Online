[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
# Runs on the PowerShell runtime: no SDK, packages, TRX, network or credentials needed.
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$allowedKeys = @('WP_USER','WP_APP_PASSWORD','FINMORE_USER_EMAIL','FINMORE_USER_PASSWORD','FINMORE_ABSENT_EMAIL')
$reasons = @{
    configuration = 'Конфігурацію профілю не підтверджено.'
    credentials = "Відсутні або недоступні обов'язкові налаштування."
    connectivity = 'Публічний endpoint сайту недоступний або не повернув HTTP 2xx.'
    sdk = 'Не вдалося підготувати .NET SDK.'
    build = 'Restore або build завершився помилкою.'
    browser = 'Не вдалося встановити браузер.'
    report = 'Не вдалося сформувати достовірний звіт виконання.'
}
$reason = if ($env:CREDENTIALS_OUTCOME -eq 'failure') { 'configuration' }
    elseif ($env:SDK_OUTCOME -eq 'failure') { 'sdk' }
    elseif ($env:BUILD_OUTCOME -eq 'failure') { 'build' }
    elseif ($env:BROWSER_OUTCOME -eq 'failure') { 'browser' }
    else { 'report' }
$missing = @()
if ($env:CREDENTIALS_OUTCOME -eq 'failure' -and $env:PREFLIGHT_STATUS_PATH -and (Test-Path -LiteralPath $env:PREFLIGHT_STATUS_PATH)) {
    try {
        if ((Get-Item -LiteralPath $env:PREFLIGHT_STATUS_PATH).Length -gt 16384) { throw 'Oversized diagnostic.' }
        $diagnostic = Get-Content -LiteralPath $env:PREFLIGHT_STATUS_PATH -Raw | ConvertFrom-Json
        if ($diagnostic.stage -in @('configuration','credentials','connectivity')) { $reason = $diagnostic.stage }
        $missing = @($diagnostic.missingSettings | Where-Object { $_ -in $allowedKeys } | Select-Object -Unique)
    } catch { $reason = 'configuration'; $missing = @() }
}
$attempted = $env:SUITE_OUTCOME -in @('success','failure','cancelled') -or $env:REPORTER_OUTCOME -in @('success','failure','cancelled')
$title = if ($attempted) { 'Достовірні результати недоступні' } else { 'Тести не запускалися' }
$details = $reasons[$reason]
if ($missing.Count) { $details += ' Потрібні ключі: ' + ($missing -join ', ') + '.' }
$profiles = Get-Content (Join-Path $root 'Config/run-profiles.json') -Raw | ConvertFrom-Json -AsHashtable
$profile = if ($env:TEST_PROFILE -in (@($profiles.Keys) + @('CI-Smoke'))) { $env:TEST_PROFILE } else { 'Unavailable' }
function Field([string]$name, [string]$value) {
    '<div><dt>' + [Net.WebUtility]::HtmlEncode($name) + '</dt><dd>' + [Net.WebUtility]::HtmlEncode($value) + '</dd></div>'
}
$template = (Get-Content (Join-Path $root 'tools/TestReporting/report.html') -Raw).ReplaceLineEndings("`n")
$scriptStart = $template.IndexOf('<script>', [StringComparison]::Ordinal) + '<script>'.Length
$scriptEnd = $template.IndexOf('</script>', $scriptStart, [StringComparison]::Ordinal)
$hash = [Convert]::ToBase64String([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($template.Substring($scriptStart, $scriptEnd-$scriptStart))))
$values = @{
    tone='failed'; status=[Net.WebUtility]::HtmlEncode($title); script_hash=$hash
    metadata=(Field 'Профіль запуску' $profile)
    metrics=(Field 'Підтверджені результати' $(if ($attempted) { 'Недоступно' } else { '0' }))
    issues='<section class="issues"><h2>Причина зупинки</h2><p>' + [Net.WebUtility]::HtmlEncode($details) + '</p></section>'
    options='<option value="failures">Неуспішні та перервані</option>'
    rows=''; empty='<p>' + [Net.WebUtility]::HtmlEncode($title) + '. Нових тестових результатів не створено.</p>'
}
$html = [regex]::Replace($template, '\$([a-z_]+)', [Text.RegularExpressions.MatchEvaluator]{param($match) [string]$values[$match.Groups[1].Value]})
$start = [DateTimeOffset]::MinValue
$started = if ([DateTimeOffset]::TryParse([string]$env:TEST_RUN_STARTED_AT, [ref]$start)) { $start.ToString('O') } else { $null }
$summary = @{
    Statistics=@{Passed=0;Failed=0;Skipped=0;Broken=0;NotExecuted=0;Other=0;Total=0}
    Incomplete=$true; Start=$started; Duration=$null; Browser=$null; Runner=$env:RUNNER_OS
    Groups=@(); Failures=@(); Broken=@(); Previous=$null; TestTypes=@()
}
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$html | Set-Content -LiteralPath (Join-Path $OutputDirectory 'index.html')
$summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'telegram-summary.json')
$text = "# $title`n`nProfile: $profile`n`n$details`n`nIncomplete results. No test results were fabricated.`n"
$text | Set-Content -LiteralPath (Join-Path $OutputDirectory 'report.md')
$text | Set-Content -LiteralPath (Join-Path $OutputDirectory 'diagnostics.log')
if ($env:GITHUB_STEP_SUMMARY) { $text | Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY }
if ($env:GITHUB_OUTPUT) {
    @("reason=$reason", "missing_settings=$($missing -join ',')") | Add-Content -LiteralPath $env:GITHUB_OUTPUT
}
Write-Output 'Blocked/unavailable execution report created. The original job failure remains unchanged.'
