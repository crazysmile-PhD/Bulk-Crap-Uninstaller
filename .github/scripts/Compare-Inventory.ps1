param([Parameter(Mandatory)][array] $Current, [Parameter(Mandatory)][array] $Reference)
$ErrorActionPreference = 'Stop'

# Report counts only. Do not emit the runner inventory, names, keys, paths or commands.
function Test-Child([string] $ParentPath, [string] $ChildPath) {
    if (!$ParentPath -or !$ChildPath) { return $false }
    $root = $ParentPath.TrimEnd('\') + '\'
    return ($ChildPath.TrimEnd('\') + '\').StartsWith($root, [StringComparison]::OrdinalIgnoreCase)
}

function Get-Identity($App) {
    $key = $App.InstallLocation
    if ($App.UninstallerKind -eq 'StoreApp' -and $App.Comment -match '^([^_]+)_.*_([^_]+)$') {
        $key = $Matches[1] + '_' + $Matches[2]
    } elseif ($App.UninstallerKind -eq 'WindowsFeature') { $key = $App.UninstallString }
    elseif (!$key) { $key = $App.RegistryKeyName }
    if (!$key) { $key = $App.DisplayName }
    return $App.UninstallerKind + '|' + $key
}

function Get-InventoryCommand([string] $Command) {
    return $Command -replace '(?i)[a-z]:\\[^"]*?\\bcu-list-[^\\]+\\', 'BCU\'
}

function Test-Coverage([array] $Base, [array] $Other, [string] $Label) {
    $registered = @{}
    $directories = @{}
    $identities = @{}
    $differences = @{}
    foreach ($app in $Other) {
        if ($app.IsRegistered -and $app.RegistryPath) { $registered[$app.RegistryPath] = $app }
        elseif ($app.UninstallerKind -eq 'SimpleDelete' -and $app.InstallLocation) { $directories[$app.InstallLocation] = $true }
        else { $identities[(Get-Identity $app)] = $app }
    }
    $narrower = $wider = 0
    $keys = $commands = $changed = $versions = $nonfolders = $folders = $shared = $parent = $msi = $inferred = 0
    foreach ($app in $Base) {
        if ($app.IsRegistered) {
            if (!$app.RegistryPath -or !$registered.ContainsKey($app.RegistryPath)) { $keys++ }
            else {
                $matched = $registered[$app.RegistryPath]
                if ($app.UninstallPossible -and !$matched.UninstallPossible) { $commands++ }
                if ((Get-InventoryCommand $matched.UninstallString) -cne (Get-InventoryCommand $app.UninstallString) -or
                    (Get-InventoryCommand $matched.QuietUninstallString) -cne (Get-InventoryCommand $app.QuietUninstallString)) { $changed++ }
                if ($app.InstallLocation -and !$matched.InstallLocation) { $inferred++ }
            }
        } elseif ($app.UninstallerKind -eq 'SimpleDelete') {
            if (!$app.InstallLocation -or $directories.ContainsKey($app.InstallLocation)) { continue }
            $folders++
            if (@($directories.Keys | Where-Object { Test-Child $_ $app.InstallLocation }).Count) { $narrower++ }
            if (@($directories.Keys | Where-Object { Test-Child $app.InstallLocation $_ }).Count) { $wider++ }
            $cover = @($Other | Where-Object { $_.IsRegistered -and (Test-Child $_.InstallLocation $app.InstallLocation) })
            if ($cover.Count) { $shared++ }
            if ($cover.UninstallerKind -contains 'Msiexec') { $msi++ }
            if (@($Other | Where-Object { $_.IsRegistered -and (Test-Child $app.InstallLocation $_.InstallLocation) }).Count) { $parent++ }
        } else {
            $match = $identities[(Get-Identity $app)]
            if (!$match) {
                $nonfolders++
                $kind = $app.UninstallerKind
                if ($kind -notin 'StoreApp','WindowsFeature','Oculus','Steam','Msiexec','Chocolatey','InnoSetup','Nsis','PowerShell','Unknown') { $kind = 'Other' }
                $differences[$kind]++
            } elseif ($app.UninstallerKind -eq 'StoreApp' -and $match.Comment -ne $app.Comment) { $versions++ }
        }
    }
    $sources = ($differences.Keys | Sort-Object | ForEach-Object { "$_=$($differences[$_])" }) -join ' '
    Write-Host "Coverage $Label only: registry=$keys commands=$commands changedCommands=$changed provider=$nonfolders folders=$folders narrower=$narrower wider=$wider insideRegistered=$shared insideMsi=$msi containsRegistered=$parent hasExtraLocation=$inferred storeVersions=$versions $sources"
    if ($keys -gt 0 -or ($Label -eq 'reference' -and $commands -gt 0)) { throw 'Registration coverage mismatch.' }
}

Test-Coverage $Reference $Current 'reference'
Test-Coverage $Current $Reference 'current'
