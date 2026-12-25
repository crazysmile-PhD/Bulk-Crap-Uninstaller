param([Parameter(Mandatory)][ValidateSet('x64','arm64')][string] $Architecture)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {
    throw 'This test installs an application and must run on a disposable GitHub-hosted machine.'
}

$published = (Resolve-Path "bin\publish\win-$Architecture").Path
$msi = (Get-Item "bin\installer\win-$Architecture\*.msi").FullName
$work = [IO.Directory]::CreateTempSubdirectory('BCU MSI ')
$target = Join-Path $work.FullName 'Program Files\BCUninstaller'
$log = Join-Path $work.FullName 'install.log'
$arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
$legacy = "$arp\{f4fef76c-1aa9-441c-af7e-d27f58d898d1}_is1"
$shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'BCUninstaller.lnk'

function Invoke-WindowsInstaller([string] $Action, [string] $Package, [int] $Expected = 0) {
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path ([Environment]::SystemDirectory) 'msiexec.exe'))
    $start.UseShellExecute = $false
    # MSI requires PROPERTY="a path with spaces". An argument list quotes the
    # entire assignment, which can open the Windows Installer help dialog.
    $start.Arguments = "$Action `"$Package`" /qn /norestart /l*v `"$log`""
    if ($Action -eq '/i') { $start.Arguments += " INSTALLDIR=`"$target`"" }
    Write-Host "Starting Windows Installer $Action (expected exit $Expected)."
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(100000)) {
            if (Test-Path -LiteralPath $log) {
                Select-String -LiteralPath $log -Pattern '^Action (start|ended)' | Select-Object -Last 5 | Out-Host
            }
            throw "Windows Installer $Action timed out."
        }
        Write-Host "Windows Installer $Action returned $($process.ExitCode)."
        if ($process.ExitCode -ne $Expected) {
            if (Test-Path -LiteralPath $log) {
                Select-String -LiteralPath $log -Pattern 'Return value 3|Error [0-9]{4}|^Product: BCUninstaller|^Property\(S\): (OsBuild|NativeCpu)' -Context 4,0 |
                    Select-Object -First 5 | Out-Host
            }
            throw "Windows Installer returned $($process.ExitCode), expected $Expected."
        }
    } finally { $process.Dispose() }
}

function Get-InstalledCopy([string] $Directory) {
    $code = dotnet source\TestProbe\bin\TestProbe.dll installed-copy $Directory
    if ($LASTEXITCODE -ne 0) { throw 'Could not identify installed copy.' }
    return ([guid]::Parse($code)).ToString('B').ToUpperInvariant()
}

if ((Test-Path -LiteralPath $legacy) -or (Test-Path -LiteralPath $shortcut)) { throw 'BCU is already present.' }
New-Item -Path $legacy | Out-Null
try {
    Set-ItemProperty -LiteralPath $legacy -Name UninstallString -Value 'Test marker'
    Invoke-WindowsInstaller '/i' $msi 1603
    if ((Test-Path -LiteralPath $target) -or
        !(Select-String -LiteralPath $log -SimpleMatch 'Remove the existing BCUninstaller' -Quiet)) {
        throw 'The conflicting EXE registration was not protected.'
    }
} finally { Remove-Item -LiteralPath $legacy }

Invoke-WindowsInstaller '/i' $msi
$product = Get-InstalledCopy $target
if ([guid]$product -eq [guid]::Empty) { throw 'BCU failed to recognize the installed product.' }
try {
    $entry = Get-ItemProperty -LiteralPath "$arp\$product"
    if ($entry.WindowsInstaller -ne 1 -or $entry.InstallLocation.TrimEnd('\') -ne $target -or
        !(Test-Path -LiteralPath $shortcut)) { throw 'Incomplete MSI registration or shortcut.' }
    if ([guid](Get-InstalledCopy $published) -ne [guid]::Empty) { throw 'Portable BCU claimed the installed product.' }
    $expected = @(Get-ChildItem -LiteralPath $published -Recurse -File)
    if (@(Get-ChildItem -LiteralPath $target -Recurse -File).Count -ne $expected.Count) { throw 'Unexpected installed file count.' }
    foreach ($file in $expected) {
        $relative = [IO.Path]::GetRelativePath($published, $file.FullName)
        $installed = Join-Path $target $relative
        if ((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $installed).Hash) {
            throw "Installed file mismatch for $relative."
        }
    }
    Write-Host "Verified $($expected.Count) published files, native registration, portable isolation and Start menu link."
    $sentinel = Join-Path $target 'user.log'
    Set-Content -LiteralPath $sentinel -Value 'User file'
    $manual = Join-Path $target 'BCU_manual.html'
    Remove-Item -LiteralPath $manual
    Invoke-WindowsInstaller '/fp' $msi
    if (!(Test-Path -LiteralPath $manual)) { throw 'Repair did not restore the missing manual.' }
} finally {
    Invoke-WindowsInstaller '/x' $product
}
if ((Test-Path -LiteralPath "$arp\$product") -or (Test-Path -LiteralPath $shortcut) -or
    [guid](Get-InstalledCopy $target) -ne [guid]::Empty) { throw 'The removed installation is still registered.' }
$remaining = @(Get-ChildItem -LiteralPath $target -Recurse -File)
if ($remaining.Count -ne 1 -or $remaining[0].FullName -ne $sentinel -or
    (Get-Content -LiteralPath $sentinel -Raw).Trim() -ne 'User file') { throw 'Incorrect removal or changed user file.' }
Write-Host 'Repair and uninstall verified. Only the user-created file remains.'
