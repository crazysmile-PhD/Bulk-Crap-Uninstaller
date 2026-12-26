param(
    [Parameter(Mandatory)][string] $ManifestDirectory,
    [Parameter(Mandatory)][ValidateSet('x64','arm64')][string] $Architecture
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    !$env:RUNNER_TEMP -or $env:RUNNER_ARCH -ne $Architecture -or
    [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture.ToString() -ne $Architecture) {
    throw 'This test requires a disposable native GitHub-hosted Windows runner.'
}
$manifest = (Resolve-Path -LiteralPath $ManifestDirectory).Path
$id = 'crazysmile-PhD.BulkCrapUninstaller'
$display = 'Bulk Crap Uninstaller (crazysmile-PhD fork)'
$arp = 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall'
$legacy = "HKLM:\$arp\{f4fef76c-1aa9-441c-af7e-d27f58d898d1}_is1"
$original = Join-Path $env:ProgramFiles 'BCUninstaller'
$group = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'BCUninstaller'
$links = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Links'
$aliases = @{ 'bcu-crazysmile' = 'BCUninstaller'; 'bcu-crazysmile-console' = 'BCU-console' }

# Older runner images may lack an App Installer version that reads schema 1.28.
if (!(Get-Command winget.exe -ErrorAction SilentlyContinue) -or
    (winget.exe --version) -notmatch '^v(\d+\.\d+\.\d+)' -or [version]$Matches[1] -lt [version]'1.28.0') {
    $work = [IO.Directory]::CreateTempSubdirectory('BCU-WinGet-').FullName
    $assets = @{
        'Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle' = 'b2e5161a4e767b18965712a709ddb1b9c01e277a315deb0e125637fa2e627a3c'
        'DesktopAppInstaller_Dependencies.zip' = '30201a7a84d2204ec2f22729794f86f726cde5c6f33437d1e54a2bc113b500a0'
    }
    foreach ($name in $assets.Keys) {
        $path = Join-Path $work $name
        Invoke-WebRequest "https://github.com/microsoft/winget-cli/releases/download/v1.30.320/$name" -OutFile $path
        if ((Get-FileHash -LiteralPath $path).Hash -ne $assets[$name]) { throw "Wrong digest for $name" }
    }
    Expand-Archive -LiteralPath "$work\DesktopAppInstaller_Dependencies.zip" -DestinationPath $work
    # Use the native Windows PowerShell Appx module. Windows verifies the package signatures.
    & powershell.exe -NoProfile -NonInteractive -Command {
        param($root, $arch)
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        $deps = Get-ChildItem -LiteralPath "$root\$arch" -File | Where-Object Extension -In '.appx','.msix'
        # Windows Web Experience may still hold a dependency on a new ARM64 runner.
        # Only the disposable test VM may close applications to finish this update.
        Add-AppxPackage -Path "$root\Microsoft.DesktopAppInstaller_8wekyb3d8bbwe.msixbundle" -DependencyPath $deps.FullName -ForceApplicationShutdown
    } -Args $work,$Architecture
    if ($LASTEXITCODE) { throw 'Could not register Microsoft App Installer.' }
    $env:PATH += ";$env:LOCALAPPDATA\Microsoft\WindowsApps"
}

function Invoke-BcuWinGet([string[]] $Arguments) {
    & winget.exe @Arguments
    if ($LASTEXITCODE) { throw "winget $($Arguments[0]) failed with $LASTEXITCODE." }
}

function Get-ForkRegistration {
    Get-ItemProperty -Path "HKCU:\$arp\${id}_*" -ErrorAction SilentlyContinue
}

function Assert-OriginalUnchanged {
    $entry = Get-ItemProperty -LiteralPath $legacy
    if ($entry.DisplayName -ne 'BCUninstaller' -or $entry.DisplayVersion -ne '6.3.0.0' -or
        $entry.UninstallString -ne "$original\unins000.exe" -or
        @(Get-ChildItem -LiteralPath $original -Force).Count -ne 3) {
        throw 'Original Inno Setup registration or directory changed.'
    }
    foreach ($path in $markers) {
        if ((Get-Content -LiteralPath $path -Raw) -cne $sentinel) { throw "Original file changed: $path" }
    }
}

Invoke-BcuWinGet @('--version')
Invoke-BcuWinGet @('validate','--manifest',$manifest)
if (Get-ForkRegistration) { throw 'The fork is already present.' }
foreach ($path in $legacy,$original,$group,"$group.lnk","$links\bcu-crazysmile.exe","$links\bcu-crazysmile-console.exe") {
    if (Test-Path -LiteralPath $path) { throw "Fixture path already exists: $path" }
}

# Inert markers only, in previously unused locations on a single-use VM.
$sentinel = [guid]::NewGuid().ToString()
$markers = "$original\BCUninstaller.exe","$original\BCUninstaller.settings","$original\CustomNotes.xml","$group\BCUninstaller.lnk"
New-Item -ItemType Directory -Path $original,$group | Out-Null
foreach ($path in $markers) { Set-Content -LiteralPath $path -Value $sentinel -NoNewline }
New-Item -Path $legacy | Out-Null
Set-ItemProperty -LiteralPath $legacy -Name DisplayName -Value 'BCUninstaller'
Set-ItemProperty -LiteralPath $legacy -Name DisplayVersion -Value '6.3.0.0'
Set-ItemProperty -LiteralPath $legacy -Name Publisher -Value 'Marcin Szeniak'
Set-ItemProperty -LiteralPath $legacy -Name UninstallString -Value "$original\unins000.exe"
Assert-OriginalUnchanged

Invoke-BcuWinGet @('settings','--enable','LocalManifestFiles')
try {
    Invoke-BcuWinGet @('install','--manifest',$manifest,'--architecture',$Architecture,'--silent',
        '--disable-interactivity','--accept-source-agreements','--accept-package-agreements')
} finally {
    Invoke-BcuWinGet @('settings','--disable','LocalManifestFiles')
}
Assert-OriginalUnchanged
$entry = @(Get-ForkRegistration)
if ($entry.Count -ne 1 -or $entry[0].DisplayName -ne $display -or $entry[0].WinGetInstallerType -ne 'portable') {
    throw 'Missing or ambiguous portable registration.'
}
$code = $entry[0].PSChildName
$target = $entry[0].InstallLocation
if (!$target -or [IO.Path]::GetFileName($target.TrimEnd('\')) -ne $code) { throw "Unexpected WinGet directory: $target" }
$machine = if ($Architecture -eq 'x64') { 'Amd64' } else { 'Arm64' }
$installed = @(Get-ChildItem -LiteralPath $target -File -Recurse -Force).FullName
foreach ($name in $aliases.Keys) {
    $command = Join-Path $target "$name.exe"
    if (!(Test-Path -LiteralPath $command -PathType Leaf) -or (Test-Path -LiteralPath "$links\$name.exe")) {
        throw "Expected the real command beside its dependencies: $name"
    }
}
foreach ($oldName in $aliases.Values) {
    if (Test-Path -LiteralPath "$target\$oldName.exe") { throw "Unexpected upstream command on PATH: $oldName" }
}
foreach ($tool in 'BCUninstaller','BCU-console','UniversalUninstaller','StoreAppHelper','OculusHelper','SteamHelper') {
    foreach ($suffix in 'dll','runtimeconfig.json','deps.json') {
        if (!(Test-Path -LiteralPath "$target\$tool.$suffix" -PathType Leaf)) { throw "Missing $tool.$suffix" }
    }
    if ($tool -notin $aliases.Values -and !(Test-Path -LiteralPath "$target\$tool.exe" -PathType Leaf)) {
        throw "Missing $tool.exe"
    }
    $deps = Get-Content -LiteralPath "$target\$tool.deps.json" -Raw | ConvertFrom-Json -AsHashtable
    if ($deps.runtimeTarget.name -notlike "*/win-$Architecture") { throw "Wrong dependencies for $tool" }
}
foreach ($file in 'bcu-crazysmile.exe','BCUninstaller.dll','bcu-crazysmile-console.exe','coreclr.dll','hostfxr.dll','hostpolicy.dll') {
    $reader = [Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead("$target\$file"))
    try {
        if ($reader.PEHeaders.CoffHeader.Machine.ToString() -ne $machine) { throw "Wrong architecture for $file" }
    } finally { $reader.Dispose() }
}
Write-Host "Verified $Architecture WinGet deployment, dependencies and both commands at $target."

# Demonstrate both public entry points outside their package directory. The app's
# normal runtime manifest requires admin, independently of the WinGet package scope.
$admin = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
if (!$admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Expected elevated VM.' }
Write-Host "Elevated Windows $([Environment]::OSVersion.Version) $Architecture. Working directory: $PWD"
$userPath = [Environment]::GetEnvironmentVariable('Path', 'User')
if ($target.TrimEnd('\') -notin @($userPath.Split(';') | ForEach-Object { $_.TrimEnd('\') })) {
    throw 'WinGet did not register the package directory on the user PATH.'
}
$env:Path = "$env:Path;$userPath"
foreach ($name in $aliases.Keys) {
    $expected = Join-Path $target "$name.exe"
    if ((Get-Command "$name.exe" -CommandType Application -ErrorAction Stop).Source -ne $expected) {
        throw "Wrong command on PATH: $name"
    }
}
$help = & bcu-crazysmile-console.exe --help
if ($LASTEXITCODE -or ($help -join ' ') -notlike '*BCU-console list*') {
    throw "The console command failed to load or did not print help (exit code $LASTEXITCODE)."
}
$gui = (Get-Command 'bcu-crazysmile.exe' -CommandType Application).Source
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($gui)
$expectedTitle = 'v{0}\.{1}\b.*{2}' -f $version.FileMajorPart, $version.FileMinorPart, $Architecture
# No interactive shell exists on a hosted runner. Use the already elevated
# process token to start the exact same apphost a terminal resolves.
$info = [Diagnostics.ProcessStartInfo]::new($gui)
$info.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($info)
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    do {
        Start-Sleep -Milliseconds 400
        $process.Refresh()
        if ($process.HasExited) { throw "GUI exited before main window with $($process.ExitCode)." }
        $title = $process.MainWindowTitle
    } until (($title -match $expectedTitle -and $process.Responding) -or [DateTime]::UtcNow -ge $deadline)
    Write-Host "GUI probe: $gui opened '$title' (PID $($process.Id), responding = $($process.Responding))."
    if (!$process.MainWindowHandle -or $title -notmatch $expectedTitle -or !$process.Responding) {
        throw 'Did not observe the expected main window.'
    }
    Start-Sleep -Seconds 5
    $process.Refresh()
    if ($process.HasExited -or !$process.Responding) { throw 'GUI lost responsiveness.' }
    Write-Host "GUI remains responsive: $($process.MainWindowTitle)"
} finally {
    if (!$process.HasExited) {
        [void]$process.CloseMainWindow()
        if (!$process.WaitForExit(15000)) {
            Write-Host 'Closing only the GUI started in this disposable VM after the launch test.'
            $process.Kill()
            if (!$process.WaitForExit(10000)) { throw 'Timed out waiting for exit.' }
        } else { Write-Host "GUI closed with $($process.ExitCode)." }
    }
    $process.Dispose()
}
Assert-OriginalUnchanged

Invoke-BcuWinGet @('uninstall','--product-code',$code,'--silent','--disable-interactivity','--accept-source-agreements')
Assert-OriginalUnchanged
if (Get-ForkRegistration) { throw 'Portable registration survived uninstall.' }
foreach ($path in $installed) {
    if (Test-Path -LiteralPath $path) { throw "Portable path survived uninstall: $path" }
}
# WinGet leaves files created by the app after installation and may preserve
# unverified PATH entries. Do not delete user-owned data to make a test pass.
if (Test-Path -LiteralPath $target) {
    Get-ChildItem -LiteralPath $target -File -Recurse -Force | ForEach-Object {
        Write-Host "Created after installation: $($_.Name)"
    }
}
if ($target.TrimEnd('\') -in @(([string][Environment]::GetEnvironmentVariable('Path','User')).Split(';') | ForEach-Object { $_.TrimEnd('\') })) {
    Write-Warning 'This WinGet client preserved the package directory in the user PATH.'
}
Write-Host 'WinGet removed the fork. The original Inno Setup markers survived both operations.'
