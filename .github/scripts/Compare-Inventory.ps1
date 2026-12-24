param([Parameter(Mandatory)][array] $Current, [Parameter(Mandatory)][array] $Reference)
$ErrorActionPreference = 'Stop'

# Report counts only. Do not emit the runner inventory, names, keys, paths or commands.
function Test-Child([string] $ParentPath, [string] $ChildPath) {
    if (!$ParentPath -or !$ChildPath) { return $false }
    $root = $ParentPath.TrimEnd('\') + '\'
    return ($ChildPath.TrimEnd('\') + '\').StartsWith($root, [StringComparison]::OrdinalIgnoreCase)
}

function Test-Coverage([array] $Base, [array] $Other, [string] $Label) {
    $registered = @{}
    $directories = @{}
    $identities = @{}
    foreach ($app in $Other) {
        if ($app.IsRegistered -and $app.RegistryPath) { $registered[$app.RegistryPath] = $app }
        if ($app.IsOrphaned -and $app.InstallLocation) { $directories[$app.InstallLocation] = $true }
        if (!$app.IsRegistered -and !$app.IsOrphaned) { $identities[$app.UninstallerKind + '|' + $app.DisplayName] = $true }
    }
    $keys = $commands = $nonfolders = $folders = $shared = $parent = $portable = $msi = $inferred = 0
    foreach ($app in $Base) {
        if ($app.IsRegistered) {
            if (!$app.RegistryPath -or !$registered.ContainsKey($app.RegistryPath)) { $keys++ }
            else {
                $matched = $registered[$app.RegistryPath]
                if ($app.UninstallPossible -and !$matched.UninstallPossible) { $commands++ }
                if ($app.InstallLocation -and !$matched.InstallLocation) { $inferred++ }
            }
        } elseif ($app.IsOrphaned) {
            if (!$app.InstallLocation -or $directories.ContainsKey($app.InstallLocation)) { continue }
            $folders++
            if ($app.UninstallerKind -eq 'SimpleDelete') { $portable++ }
            $cover = @($Other | Where-Object { $_.IsRegistered -and (Test-Child $_.InstallLocation $app.InstallLocation) })
            if ($cover.Count) { $shared++ }
            if ($cover.UninstallerKind -contains 'Msiexec') { $msi++ }
            if (@($Other | Where-Object { $_.IsRegistered -and (Test-Child $app.InstallLocation $_.InstallLocation) }).Count) { $parent++ }
        } elseif (!$identities.ContainsKey($app.UninstallerKind + '|' + $app.DisplayName)) { $nonfolders++ }
    }
    Write-Host "Coverage $Label only: registry=$keys commands=$commands provider=$nonfolders folders=$folders simpleDelete=$portable insideRegistered=$shared insideMsi=$msi containsRegistered=$parent hasExtraLocation=$inferred"
    if ($keys -gt 0 -or ($Label -eq 'reference' -and $commands -gt 0)) { throw 'Registration coverage mismatch.' }
}

Test-Coverage $Reference $Current 'reference'
Test-Coverage $Current $Reference 'current'
