function Get-TestRunPlan {
    param([string]$Target = 'All', [string]$Suite = 'All')
    if ($Target -notin @('All', 'Premier', 'WordPress', 'DemoQA', 'Finmore')) { throw 'Unknown target.' }
    if ($Suite -notin @('All', 'Smoke', 'Regression', 'UI', 'API', 'E2E', 'Unit')) { throw 'Unknown suite.' }
    $Target = @('All', 'Premier', 'WordPress', 'DemoQA', 'Finmore') | Where-Object { $_ -eq $Target } | Select-Object -First 1
    $Suite = @('All', 'Smoke', 'Regression', 'UI', 'API', 'E2E', 'Unit') | Where-Object { $_ -eq $Suite } | Select-Object -First 1
    $supported = [ordered]@{
        Premier = @('All', 'Smoke', 'Regression', 'UI')
        WordPress = @('All', 'Regression', 'API')
        DemoQA = @('All', 'Regression', 'UI')
        Finmore = @('All', 'Smoke', 'Regression', 'UI', 'E2E')
    }
    $selected = @()
    if ($Suite -ne 'Unit') {
        $selected = @($supported.Keys | Where-Object { ($Target -eq 'All' -or $_ -eq $Target) -and $Suite -in $supported[$_] })
        if ($selected.Count -eq 0) { throw 'The selected target/suite combination has no supported tests.' }
    }
    $parts = @()
    if ($Suite -eq 'Unit') { $parts += 'TestCategory=Unit' }
    else {
        if ($Target -ne 'All') { $parts += "TestCategory=$Target" }
        if ($Suite -ne 'All') { $parts += "TestCategory=$Suite" }
    }
    $required = @()
    if ('Premier' -in $selected) { $required += @('TEST_USER_EMAIL', 'TEST_USER_PASSWORD') }
    if ('WordPress' -in $selected) { $required += @('WP_USER', 'WP_APP_PASSWORD') }
    if ('Finmore' -in $selected) {
        $required += @('FINMORE_USER_EMAIL', 'FINMORE_USER_PASSWORD')
        if ($Suite -in @('All', 'Regression', 'UI')) { $required += 'FINMORE_ABSENT_EMAIL' }
    }
    [pscustomobject]@{
        Target = $Target; Suite = $Suite; Targets = @($selected)
        Filter = $parts -join '&'; RequiredSettings = @($required)
        NeedsPremier = 'Premier' -in $selected
        NeedsBrowser = @($selected | Where-Object { $_ -ne 'WordPress' }).Count -gt 0
        NeedsOperations = @($selected | Where-Object { $_ -ne 'DemoQA' }).Count -gt 0
        TargetIgnored = $Suite -eq 'Unit'
    }
}

function Import-LocalTestSettings {
    param([string[]]$Keys, [string[]]$Files, [string]$AssemblyDirectory)
    if ($Keys.Count -eq 0) { return }
    $existingFiles = @($Files | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf })
    if ($existingFiles.Count -eq 0) { return }
    if (-not ('DotNetEnv.Env' -as [type])) {
        # Reuse the project's existing parser, including quoted values and interpolation.
        foreach ($name in @('DotNetEnv.dll')) {
            $path = Join-Path $AssemblyDirectory $name
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw 'Build the test project before importing local settings.' }
            Add-Type -Path $path
        }
    }
    $explicit = @{}
    foreach ($key in $Keys) {
        if ($null -ne [Environment]::GetEnvironmentVariable($key)) { $explicit[$key] = $true }
    }
    foreach ($file in $existingFiles) {
        foreach ($setting in [DotNetEnv.Env]::NoEnvVars().Load([string]$file)) {
            if ($setting.Key -in $Keys -and -not $explicit.ContainsKey($setting.Key)) {
                [Environment]::SetEnvironmentVariable($setting.Key, $setting.Value)
            }
        }
    }
}

Export-ModuleMember -Function Get-TestRunPlan, Import-LocalTestSettings
