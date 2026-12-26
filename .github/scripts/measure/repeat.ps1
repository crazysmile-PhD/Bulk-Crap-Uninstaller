# Untouched vendor packages, digests taken from their GitHub release asset metadata.
# Install and remove are executed once per disposable x64 runner, never on a user PC.
param([Parameter(Mandatory)][ValidateSet('Install','Remove')][string]$Stage)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    !$env:RUNNER_TEMP -or !$env:GITHUB_WORKSPACE -or $env:RUNNER_ARCH -ne 'X64') {
    throw 'Use a disposable GitHub-hosted Windows x64 runner.'
}

$id = $env:BCU_APP_ID

if ($id -notin 'brave','codium','sublime','vlc','pdf','image','winrar') { throw 'Unexpected trial ID' }
. "$PSScriptRoot\trial-$id.ps1"
$out = Join-Path $env:GITHUB_WORKSPACE measurements
$manifest = Join-Path $out app.json
$label = $spec.name
$roots = @($spec.roots)
$locations = $spec.locations
$documents = Join-Path ([Environment]::GetFolderPath('MyDocuments')) "BCU-Corpus-$id"
$watch = @($spec.registry)
foreach ($hive in 'HKEY_CURRENT_USER','HKEY_LOCAL_MACHINE') {
    foreach ($stem in $spec.name,[IO.Path]::GetFileName($spec.process)) {
        $watch += "$hive\Software\$stem","$hive\Software\Classes\$stem","$hive\Software\Microsoft\Windows\CurrentVersion\App Paths\$stem.exe"
    }
}

function Get-AppRegistration {
    foreach ($base in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node','HKCU:\Software\WOW6432Node') {
        $branch = "$base\Microsoft\Windows\CurrentVersion\Uninstall"
        if (!(Test-Path -LiteralPath $branch)) { continue }
        foreach ($key in Get-ChildItem -LiteralPath $branch) {
            try {
                if ($key.GetValue('DisplayName') -notmatch $spec.displayPattern) { continue }
                [pscustomobject]@{
                    registration=$key.Name; name=$key.GetValue('DisplayName'); version=$key.GetValue('DisplayVersion')
                    uninstall=$key.GetValue('UninstallString'); displayIcon=$key.GetValue('DisplayIcon')
                    installLocation=$key.GetValue('InstallLocation'); publisher=$key.GetValue('Publisher')
                }
            } finally { $key.Close() }
        }
    }
}


function Invoke-Setup([string]$Path,[string[]]$Switches) {
    Write-Host "Running publisher command $Path $Switches"
    $start = [Diagnostics.ProcessStartInfo]::new($Path)
    $start.UseShellExecute = $false
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    foreach ($arg in $Switches) { $start.ArgumentList.Add($arg) }
    $p = [Diagnostics.Process]::Start($start)
    if (!$p.WaitForExit(180000)) { throw 'Installer timeout' }
    Write-Host "Installer exited with code $($p.ExitCode)"
    if ($p.ExitCode -ne 0 -and $id -ne 'brave') { throw "Installer returned $($p.ExitCode)" }
    Start-Sleep -Seconds 4
}
function Get-VerifiedUninstaller($Entry) {
    if ($Entry.uninstall -notmatch '^\s*"?(.+?\.exe)"?(?:\s+(.*))?\s*$') { throw "Unexpected uninstall command $($Entry.uninstall)" }
    $path = [IO.Path]::GetFullPath($Matches[1])
    $suffix = $Matches[2]
    $directory = [IO.Path]::GetDirectoryName($path)
    if ($id -eq 'brave') {
        if ($directory -notmatch '\\[0-9.]+\\Installer$' -or $suffix -notmatch '--uninstall') { throw 'Unexpected Brave installer' }
        $directory = [IO.Path]::GetDirectoryName([IO.Path]::GetDirectoryName($directory))
    }
    if ($directory -notin $locations -or !(Test-Path -LiteralPath $path -PathType Leaf) -or
        [IO.Path]::GetFileName($path) -ne $spec.uninstaller -or
        ((Get-Item -LiteralPath $directory).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Unexpected uninstaller path $path" }
    $path
}

if ($Stage -eq 'Remove') {
    $app = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    $current = @(Get-AppRegistration)
    if ($current.Count -ne 1 -or $current[0].registration -ne $app.registration -or
        $current[0].uninstall -ne $app.uninstall -or $spec.hash -ne $app.hash) { throw 'Registration changed' }
    $command = Get-VerifiedUninstaller $current[0]
    if ((Get-FileHash -LiteralPath $command).Hash -ne $app.uninstallerHash) { throw 'Publisher uninstaller changed' }
    Invoke-Setup $command $spec.removeArgs
    for ($i=0; $i -lt 60; $i++) {
        if (!(Test-Path -LiteralPath "Registry::$($app.registration)") -and !(Test-Path -LiteralPath $app.exe)) { break }
        Start-Sleep -Seconds 1
    }
    Start-Sleep -Seconds 4
    if (@(Get-AppRegistration).Count -or (Test-Path -LiteralPath $app.exe)) { throw 'Publisher uninstall incomplete' }
    Write-Host 'Registered product and main executable removed'
    return
}

$existing = @($roots + $locations + @($documents) | Where-Object { Test-Path -LiteralPath $_ })
if (@(Get-AppRegistration).Count -or $existing.Count -or (Test-Path -LiteralPath $manifest)) {
    throw "Expected an unused VM: $existing"
}
[void][IO.Directory]::CreateDirectory($out)
$package = Join-Path $env:RUNNER_TEMP "bcu-$id-setup.exe"
Invoke-WebRequest -Uri $spec.url -OutFile $package -MaximumRetryCount 2 -RetryIntervalSec 4 -ConnectionTimeoutSeconds 25 -OperationTimeoutSeconds 150
if ((Get-FileHash -LiteralPath $package).Hash -ne $spec.hash) { throw 'Unexpected installer SHA-256' }
Write-Host "Verified $label $($spec.version) installer $($spec.hash)"
$preexisting = @($watch | Sort-Object -Unique | Where-Object { Test-Path -LiteralPath "Registry::$_" })
Write-Host "Pre-existing registrations: $preexisting"
Invoke-Setup $package $spec.setupArgs
$entries = @(Get-AppRegistration)
if ($entries.Count -ne 1) { throw "Expected one new uninstall registration, got $($entries.Count)" }
$entry = $entries[0]
Write-Host ('REGISTRATION ' + ($entry | ConvertTo-Json -Compress))
$uninstaller = Get-VerifiedUninstaller $entry
$installDir = [IO.Path]::GetDirectoryName($uninstaller)
if ($id -eq 'brave') { $installDir = [IO.Path]::GetDirectoryName([IO.Path]::GetDirectoryName($installDir)) }
$exe = (Get-Item -LiteralPath (Join-Path $installDir "$($spec.process).exe")).FullName
if ((Get-Item -LiteralPath $exe).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link' }
$roots += $installDir
$uninstallerHash = (Get-FileHash -LiteralPath $uninstaller).Hash
[void][IO.Directory]::CreateDirectory($documents)
$timer=[Diagnostics.Stopwatch]::StartNew()
$session = Invoke-UsageTrial $exe $installDir $documents
if (!$session.rounds -or $session.rounds -lt 3 -or $session -is [array]) { throw 'Usage trial missing or incomplete' }
$session['elapsedMs']=$timer.ElapsedMilliseconds
Start-Sleep -Seconds 4
if (Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) { throw 'Trial app still running' }
$app = [ordered]@{
    name=$entry.name; version=$entry.version; publisher=$entry.publisher; registration=$entry.registration
    watch=$watch; preexisting=$preexisting; documents=$documents; singleFiles=@($spec.singleFiles | Where-Object { $_ })
    roots=$roots; exe=$exe; uninstall=$entry.uninstall; installDir=$installDir
    displayIcon=$entry.displayIcon; installLocation=$entry.installLocation
    hash=$spec.hash; url=$spec.url; session=$session; uninstallerHash=$uninstallerHash
}
$app | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifest -Encoding UTF8
Write-Host ('SESSION ' + ($app | ConvertTo-Json -Depth 6 -Compress))
