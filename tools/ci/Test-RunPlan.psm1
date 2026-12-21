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

function Get-TestProfile {
    param([string]$Profile = 'Unit')
    $root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
    $profiles = Get-Content -LiteralPath (Join-Path $root 'Config/run-profiles.json') -Raw | ConvertFrom-Json -AsHashtable
    if ($Profile -notin @($profiles.Keys)) {
        throw ('Unknown or unavailable run profile. Available: ' + ($profiles.Keys -join ', '))
    }
    $Profile = $profiles.Keys | Where-Object { $_ -eq $Profile } | Select-Object -First 1
    $definition = $profiles[$Profile]
    $plan = Get-TestRunPlan -Target $definition.Target -Suite $definition.Suite
    if ($plan.NeedsPremier -or $definition.GitHubEnvironment -notin @('CI', 'STAGE')) {
        throw 'This profile requires an unavailable or unapproved environment.'
    }
    if ($plan.NeedsOperations) {
        $sites = Get-Content -LiteralPath (Join-Path $root 'Config/sites.json') -Raw | ConvertFrom-Json -AsHashtable
        if ($plan.Target -ne 'WordPress' -or
            -not $definition.ApprovedOperationsUrl -or
            $definition.ApprovedOperationsUrl -cne $sites.WordPress.Url) {
            throw 'The profile does not have approval for operations on this target URL.'
        }
    }
    $plan | Add-Member -NotePropertyMembers @{
        Profile = $Profile
        GitHubEnvironment = $definition.GitHubEnvironment
        TargetEnvironment = $definition.TargetEnvironment
    }
    return $plan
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

Export-ModuleMember -Function Get-TestRunPlan, Get-TestProfile, Import-LocalTestSettings
