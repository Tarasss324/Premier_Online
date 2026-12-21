function Get-TestRunPlan {
    param([string]$Target = 'All', [string]$Suite = 'All')
    $catalogPath = Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'Config/sites.json'
    $catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json -AsHashtable
    $targets = @('All') + @($catalog.Keys)
    if ($Target -notin $targets) { throw 'Unknown target.' }
    if ($Suite -notin @('All', 'Smoke', 'Regression', 'UI', 'API', 'E2E', 'Unit')) { throw 'Unknown suite.' }
    $Target = $targets | Where-Object { $_ -eq $Target } | Select-Object -First 1
    $Suite = @('All', 'Smoke', 'Regression', 'UI', 'API', 'E2E', 'Unit') | Where-Object { $_ -eq $Suite } | Select-Object -First 1
    $selected = @()
    if ($Suite -ne 'Unit') {
        $selected = @($catalog.Keys | Where-Object { ($Target -eq 'All' -or $_ -eq $Target) -and $Suite -in $catalog[$_].Suites })
        if ($selected.Count -eq 0) { throw 'The selected target/suite combination has no supported tests.' }
    }
    $parts = @()
    if ($Suite -eq 'Unit') { $parts += 'TestCategory=Unit' }
    else {
        if ($Target -ne 'All') { $parts += "TestCategory=$Target" }
        if ($Suite -ne 'All') { $parts += "TestCategory=$Suite" }
    }
    $required = @()
    foreach ($site in $selected) {
        $required += @($catalog[$site].RequiredSettings)
        foreach ($key in $catalog[$site].AdditionalSettings.Keys) {
            if ($Suite -in $catalog[$site].AdditionalSettings[$key]) { $required += $key }
        }
    }
    [pscustomobject]@{
        Target = $Target; Suite = $Suite; Targets = @($selected)
        Filter = $parts -join '&'; RequiredSettings = @($required)
        NeedsPremier = 'Premier' -in $selected
        NeedsBrowser = @($selected | Where-Object { $catalog[$_].RequiresBrowser }).Count -gt 0
        NeedsOperations = @($selected | Where-Object { $catalog[$_].RequiresOperations }).Count -gt 0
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
