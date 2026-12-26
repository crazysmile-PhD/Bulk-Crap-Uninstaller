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
$spec = switch ($id) {
    winmerge {
        @{
            name='WinMerge'; version='2.16.60.2'
            url='https://github.com/WinMerge/winmerge/releases/download/v2.16.60.2/WinMerge-2.16.60.2-x64-Setup.exe'
            hash='7b31e9fe35c8be9537237ba30a6b67941855ff0a47721432cc7dde1743f20b34'
        }
    }
    joplin {
        @{
            name='Joplin'; version='3.7.27'
            url='https://github.com/laurent22/joplin/releases/download/v3.7.27/Joplin-Setup-3.7.27.exe'
            hash='b05fc4b5655ff0710163901b6753ab2dff85afbbfa95462b447afe0ac995f947'
            extra=@("$env:USERPROFILE\.config\joplin-desktop","$env:APPDATA\@joplin\app-desktop",
                "$env:LOCALAPPDATA\@joplinapp-desktop-updater","$env:LOCALAPPDATA\@joplin\app-desktop-updater",
                "$env:LOCALAPPDATA\joplin-desktop-updater")
        }
    }
    marktext {
        @{
            name='MarkText'; version='0.24.0'
            url='https://github.com/marktext/marktext/releases/download/v0.24.0/marktext-win-x64-0.24.0-setup.exe'
            hash='5570fb9158e05c81ac7903ce5e8a8e9eac11b33ea0e834c9f10ba1fdfe3d8fec'
        }
    }
    insomnia {
        @{
            name='Insomnia'; version='13.5.0'
            url='https://github.com/Kong/insomnia/releases/download/core%4013.5.0/Insomnia.Core-nsis-13.5.0.exe'
            hash='3b8280225ba96bb89258385502786801fff055673e890b39b18454d72e81332e'
        }
    }
    ferdium {
        @{
            name='Ferdium'; version='7.2.3'
            url='https://github.com/ferdium/ferdium-app/releases/download/v7.2.3/Ferdium-win-AutoSetup-7.2.3-x64.exe'
            hash='ab15d3efcfc7703ac13d159c8a784ff73b22d0c83cd96fbcc33b5527719a9be3'
        }
    }
    default { throw 'Unknown comparison application' }
}

$out = Join-Path $env:GITHUB_WORKSPACE measurements
$manifest = Join-Path $out app.json
$label = $spec.name
$processName = if ($id -eq 'winmerge') { 'WinMergeU' } else { $label }
$roots = @("$env:APPDATA\$label", "$env:LOCALAPPDATA\$label-updater", "$env:LOCALAPPDATA\$label")
if ($spec.extra) { $roots += $spec.extra }
$locations = @("$env:LOCALAPPDATA\Programs\$label", "$env:ProgramFiles\$label")
if ($id -eq 'joplin') { $locations += "$env:LOCALAPPDATA\Programs\@joplin\app-desktop" }

function Get-AppRegistration {
    foreach ($base in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node','HKCU:\Software\WOW6432Node') {
        $branch = "$base\Microsoft\Windows\CurrentVersion\Uninstall"
        if (!(Test-Path -LiteralPath $branch)) { continue }
        foreach ($key in Get-ChildItem -LiteralPath $branch) {
            try {
                if ($key.GetValue('DisplayName') -notmatch "^$label(?: |$)") { continue }
                [pscustomobject]@{
                    registration=$key.Name; name=$key.GetValue('DisplayName'); version=$key.GetValue('DisplayVersion')
                    uninstall=$key.GetValue('UninstallString'); displayIcon=$key.GetValue('DisplayIcon')
                    installLocation=$key.GetValue('InstallLocation'); publisher=$key.GetValue('Publisher')
                }
            } finally { $key.Close() }
        }
    }
}

function Invoke-Setup([string]$Path,[string]$Scope) {
    $switches = if ($id -eq 'winmerge') {
        @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-')
    } else { @('/S',$Scope) }
    Write-Host "Running publisher setup $Path $switches"
    $p = Start-Process -FilePath $Path -ArgumentList $switches -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(180000)) { throw 'Installer timeout' }
    if ($p.ExitCode -ne 0) { throw "Installer returned $($p.ExitCode)" }
    Start-Sleep -Seconds 4
}

function Get-VerifiedUninstaller($Entry) {
    if ($Entry.version -ne $spec.version -or
        $Entry.uninstall -notmatch '^\s*"?(.+?\.exe)"?(?:\s+/(currentuser|allusers))?\s*$') {
        throw "Unexpected version or publisher uninstall command: $($Entry.uninstall)"
    }
    $uninstaller = [IO.Path]::GetFullPath($Matches[1])
    $directory = [IO.Path]::GetDirectoryName($uninstaller)
    $pattern = if ($id -eq 'winmerge') { 'unins000.exe' } else { 'Uninstall *.exe' }
    if ($directory -notin $locations -or !(Test-Path -LiteralPath $uninstaller -PathType Leaf) -or
        [IO.Path]::GetFileName($uninstaller) -notlike $pattern -or
        ((Get-Item -LiteralPath $directory).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        ((Get-Item -LiteralPath $uninstaller).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unexpected uninstaller path $uninstaller"
    }
    $uninstaller
}

if ($Stage -eq 'Remove') {
    $app = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
    $current = @(Get-AppRegistration)
    if ($current.Count -ne 1 -or $current[0].registration -ne $app.registration -or
        $current[0].uninstall -ne $app.uninstall -or $spec.hash -ne $app.hash) { throw 'Registration changed' }
    $command = Get-VerifiedUninstaller $current[0]
    if ((Get-FileHash -LiteralPath $command).Hash -ne $app.uninstallerHash) { throw 'Publisher uninstaller changed' }
    $scope = if ($current[0].registration.StartsWith('HKEY_CURRENT_USER\')) { '/currentuser' } else { '/allusers' }
    Invoke-Setup $command $scope
    for ($i=0; $i -lt 60; $i++) {
        if (!(Test-Path -LiteralPath "Registry::$($app.registration)") -and !(Test-Path -LiteralPath $app.exe)) { break }
        Start-Sleep -Seconds 1
    }
    Start-Sleep -Seconds 4
    if (@(Get-AppRegistration).Count -or (Test-Path -LiteralPath $app.exe)) { throw 'Publisher uninstall incomplete' }
    Write-Host 'Registered product and main executable removed'
    return
}

$existing = @($roots + $locations | Where-Object { Test-Path -LiteralPath $_ })
if (@(Get-AppRegistration).Count -or $existing.Count -or (Test-Path -LiteralPath $manifest)) {
    throw "Expected an unused VM: $existing"
}
[void][IO.Directory]::CreateDirectory($out)
$package = Join-Path $env:RUNNER_TEMP "bcu-$id-setup.exe"
Invoke-WebRequest -Uri $spec.url -OutFile $package -MaximumRetryCount 2 -RetryIntervalSec 4 -ConnectionTimeoutSeconds 25 -OperationTimeoutSeconds 150
if ((Get-FileHash -LiteralPath $package).Hash -ne $spec.hash) { throw 'Unexpected installer SHA-256' }
Write-Host "Verified $label $($spec.version) installer $($spec.hash)"
Invoke-Setup $package /currentuser
$entries = @(Get-AppRegistration)
if ($entries.Count -ne 1) { throw "Expected one new uninstall registration, got $($entries.Count)" }
$entry = $entries[0]
Write-Host ('REGISTRATION ' + ($entry | ConvertTo-Json -Compress))
$uninstaller = Get-VerifiedUninstaller $entry
$installDir = [IO.Path]::GetDirectoryName($uninstaller)
$exe = (Get-Item -LiteralPath (Join-Path $installDir "$processName.exe")).FullName
if ((Get-Item -LiteralPath $exe).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected link' }
$roots += $installDir
$uninstallerHash = (Get-FileHash -LiteralPath $uninstaller).Hash
function Get-TestProcesses {
    if ($id -ne 'insomnia') {
        Get-Process -Name $processName -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }
        return
    }
    # A bootstrap process may launch the window and database service in a subfolder.
    Get-Process -ErrorAction SilentlyContinue | Where-Object {
        $_.Path -and $_.Path.StartsWith("$installDir\",[StringComparison]::OrdinalIgnoreCase)
    }
}

# A short first launch only. No accounts, cloud connections or documents are supplied.
function Start-TestWindow([bool]$Retry) {
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.UseShellExecute = $false
    $start.WorkingDirectory = $installDir
    if ($Retry) { $start.ArgumentList.Add('--disable-gpu') }
    [void][Diagnostics.Process]::Start($start)
}
function Stop-TestRemainder {
    foreach ($p in @(Get-TestProcesses)) {
        if (!$p.HasExited -and $p.Path -and $p.Path.StartsWith("$installDir\",[StringComparison]::OrdinalIgnoreCase)) {
            $session.close='stopped remaining app processes in disposable VM'
            try {
                if ($id -eq 'insomnia') { $p.Kill($true) } else { $p.Kill() }
                $session.forcedCount++
            }
            catch { if (!$p.HasExited) { throw } }
        }
    }
}
$session = [ordered]@{visible=$false; seconds=0; close='normal'; forcedCount=0; retriedWithoutGPU=$false}
foreach ($retry in $false,$true) {
    if ($retry) {
        if ($id -ne 'insomnia') { throw 'No app window appeared' }
        Stop-TestRemainder
        Start-Sleep -Seconds 3
        $session.retriedWithoutGPU = $true
    }
    if (!@(Get-TestProcesses).Count) { Start-TestWindow $retry }
    foreach ($second in 1..38) {
        if ($second -eq 14 -and $id -eq 'insomnia') {
            Get-TestProcesses | Select-Object ProcessName,Id,Path,MainWindowHandle | Format-Table | Out-String | Write-Host
        }
        Start-Sleep -Seconds 1
        $session.seconds++
        $windows = @(Get-TestProcesses | Where-Object { $_.MainWindowHandle -ne 0 })
        if ($windows.Count -gt 0) {
            if (!$session.visible) { $opened = $second }
            $session.visible = $true
        }
        if ($session.visible -and ($second - $opened) -ge 20) { break }
    }
    if ($session.visible) { break }
}
if (!$session.visible) { Write-Warning 'No visible session. Count installation and uninstall only.' }
foreach ($p in $windows) { if (!$p.HasExited) { [void]$p.CloseMainWindow() } }
for ($i=0; $i -lt 15 -and @(Get-TestProcesses).Count; $i++) { Start-Sleep -Seconds 1 }
# Closing some Electron windows leaves a tray process. Explicitly report this case.
Stop-TestRemainder
Start-Sleep -Seconds 4
if (@(Get-TestProcesses).Count) { throw 'Test app still running' }
$app = [ordered]@{
    name=$entry.name; version=$entry.version; publisher=$entry.publisher; registration=$entry.registration
    roots=$roots; exe=$exe; uninstall=$entry.uninstall; installDir=$installDir
    displayIcon=$entry.displayIcon; installLocation=$entry.installLocation
    hash=$spec.hash; url=$spec.url; session=$session; uninstallerHash=$uninstallerHash
}
$app | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifest -Encoding UTF8
Write-Host ('SESSION ' + ($app | ConvertTo-Json -Depth 6 -Compress))
