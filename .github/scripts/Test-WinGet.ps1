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

function Get-OriginalState {
    $key = Get-Item -LiteralPath $legacy
    foreach ($name in ($key.GetValueNames() | Sort-Object)) {
        "Registry | $name | $($key.GetValueKind($name)) | $($key.GetValue($name) | ConvertTo-Json -Compress)"
    }
    $items = Get-ChildItem -LiteralPath $original, $group -File -Recurse -Force | Sort-Object FullName
    foreach ($item in $items) {
        "File | $($item.FullName) | $((Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash)"
    }
}

function Assert-OriginalUnchanged {
    if (Compare-Object $firstLinks @(Read-OriginalLinks)) { throw 'Upstream shortcut targets or arguments changed.' }
    $current = @(Get-OriginalState)
    $diff = Compare-Object -ReferenceObject $baseline -DifferenceObject $current
    if ($diff) {
        $diff | Format-List
        throw 'The original installation changed.'
    }
    Invoke-BcuWinGet @('list','--id','Klocman.BulkCrapUninstaller','--exact','--source','winget','--disable-interactivity','--accept-source-agreements')
    Write-Host "Intact upstream 6.3 after fork operation: $numFiles files (including $numLinks Start menu links) and $numValues uninstall values match."
}

Invoke-BcuWinGet @('--version')
Invoke-BcuWinGet @('validate','--manifest',$manifest)
if (Get-ForkRegistration) { throw 'The fork is already present.' }
foreach ($path in $legacy,$original,$group,"$group.lnk","$links\bcu-crazysmile.exe","$links\bcu-crazysmile-console.exe") {
    if (Test-Path -LiteralPath $path) { throw "Fixture path already exists: $path" }
}

Invoke-BcuWinGet @('install','--id','Klocman.BulkCrapUninstaller','--exact','--version','6.3.0.0','--source','winget',
    '--silent','--disable-interactivity','--accept-source-agreements','--accept-package-agreements')
if (Get-ForkRegistration) { throw 'Unexpected registration before installing fork.' }
$roots = @($env:ProgramFiles, [Environment]::GetFolderPath('ProgramFilesX86')) | Select-Object -Unique
$original = $roots | ForEach-Object { Join-Path $_ 'BCUninstaller' } | Where-Object { Test-Path -LiteralPath "$_\BCUninstaller.exe" } | Select-Object -First 1
if (!$original) { throw 'Missing upstream executable.' }
if (!(Test-Path -LiteralPath $legacy)) { $legacy = $legacy.Replace('SOFTWARE\Microsoft','SOFTWARE\WOW6432Node\Microsoft') }
$upstream = Get-ItemProperty -LiteralPath $legacy
if (!$upstream.UninstallString -or !$upstream.DisplayName) { throw 'Missing upstream registration.' }
if (!(Test-Path -LiteralPath $group)) { $group = Join-Path ([Environment]::GetFolderPath('Programs')) 'BCUninstaller' }
function Read-OriginalLinks {
    $shell = New-Object -ComObject WScript.Shell
    $scratch = [IO.Directory]::CreateTempSubdirectory('Check-BCU-links-').FullName
    foreach ($linkFile in (Get-ChildItem -LiteralPath $group -File -Filter '*.lnk' | Sort-Object Name)) {
        $copy = Join-Path $scratch $linkFile.Name
        Copy-Item -LiteralPath $linkFile.FullName -Destination $copy
        $link = $shell.CreateShortcut($copy)
        if (!$link.TargetPath.StartsWith("$original\", [StringComparison]::OrdinalIgnoreCase) -or
            !(Test-Path -LiteralPath $link.TargetPath -PathType Leaf)) { throw "Unexpected upstream link: $($link.TargetPath)" }
        "$($linkFile.Name) | $($link.TargetPath) | $($link.Arguments) | $($link.WorkingDirectory) | $($link.IconLocation)"
    }
}

# The upstream installation alone is the negative control. Never launch the fork during this window.
$initial = @(Get-OriginalState)
$firstLinks = @(Read-OriginalLinks)
Write-Host "Control: upstream only, before installing the fork."
$firstLinks | ForEach-Object { Write-Host $_ }
Start-Sleep -Seconds 30
$settled = @(Get-OriginalState)
$control = Compare-Object -ReferenceObject $initial -DifferenceObject $settled
if ($control) {
    Write-Host 'Control: changes observed while idle, with only upstream installed.'
    $control | Format-List
    if ($control | Where-Object { $_.InputObject -notmatch '\.lnk \|' }) { throw 'Unexpected changes outside the link files.' }
} else { Write-Host 'Control: all hashes stable during idle.' }
Invoke-BcuWinGet @('list','--id','Klocman.BulkCrapUninstaller','--exact','--source','winget','--disable-interactivity','--accept-source-agreements')
Start-Sleep -Seconds 5
if (Compare-Object $firstLinks @(Read-OriginalLinks)) { throw 'Shortcut targets or arguments changed before installing the fork.' }
$baseline = @(Get-OriginalState)
if (Compare-Object $settled $baseline) { throw 'Installation still changing in pre-test control.' }
Write-Host 'Control finished. Targets and arguments stable. All file hashes and registry values stable since secondary check.'
$numFiles = @($baseline | Where-Object { $_.StartsWith('File |') }).Count
$numLinks = @($baseline | Where-Object { $_.StartsWith('File |') -and $_.Contains('.lnk |') }).Count
$numValues = $baseline.Count - $numFiles
if ($numFiles -lt 10 -or $numLinks -lt 1 -or $numValues -lt 2) { throw 'Incomplete reference installation.' }
Write-Host "Upstream $($upstream.DisplayName) $($upstream.DisplayVersion) at $original and $legacy verified before installing the fork."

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
$commands = foreach ($name in $aliases.Keys) {
    $command = Join-Path $target "$name.exe"
    if (!(Test-Path -LiteralPath $command -PathType Leaf) -or (Test-Path -LiteralPath "$links\$name.exe")) {
        throw "Expected the real command beside its dependencies: $name"
    }
    $command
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
$cli = $commands | Where-Object { $_.EndsWith('\bcu-crazysmile-console.exe') }
$gui = $commands | Where-Object { $_.EndsWith('\bcu-crazysmile.exe') }
if (!$cli -or !$gui) { throw 'Could not locate both entry points.' }
$env:Path = "$env:Path;$userPath"
foreach ($name in $aliases.Keys) {
    if ((Get-Command "$name.exe" -CommandType Application -ErrorAction Stop).Source -ne "$target\$name.exe") {
        throw "Wrong command on PATH: $name"
    }
}
foreach ($probe in '', '--help') {
    Write-Host "Starting $cli $probe"
    $info = [Diagnostics.ProcessStartInfo]::new($cli)
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    if ($probe) { $info.ArgumentList.Add($probe) }
    $child = [Diagnostics.Process]::Start($info)
    try {
        $stdout = $child.StandardOutput.ReadToEndAsync()
        $stderr = $child.StandardError.ReadToEndAsync()
        if (!$child.WaitForExit(25000)) {
            Write-Host "Stalled console: $($child.MainWindowTitle)"
            $child.Kill()
            throw "Timed out: $cli $probe"
        }
        $result = $child.ExitCode
        if ($result -ne 0 -or $stdout.Result -notlike '*BCU-console list*') {
            throw "$cli $probe returned $result. Error: $($stderr.Result)"
        }
        Write-Host "Console probe: $cli $probe returned exit code $result and printed help."
    } finally { $child.Dispose() }
}
Write-Host "Starting $gui"
$info = [Diagnostics.ProcessStartInfo]::new($gui)
$info.UseShellExecute = $false
$process = [Diagnostics.Process]::Start($info)
Write-Host "Launched process $($process.Id) from package"
try {
    $deadline = [DateTime]::UtcNow.AddSeconds(45)
    do {
        Start-Sleep -Milliseconds 400
        $process.Refresh()
        if ($process.HasExited) { throw "GUI exited before main window with $($process.ExitCode)." }
        $title = $process.MainWindowTitle
        if ($title -ne $lastTitle) { Write-Host "Window title: $title"; $lastTitle = $title }
    } until (($title -match 'v6\.4\b' -and $title -match $Architecture -and $process.Responding) -or [DateTime]::UtcNow -ge $deadline)
    Write-Host "GUI probe: $gui opened '$title' (PID $($process.Id), responding = $($process.Responding))."
    if (!$process.MainWindowHandle -or $title -notmatch 'v6\.4\b' -or $title -notmatch $Architecture -or !$process.Responding) {
        throw 'Did not observe the expected main window.'
    }
    Start-Sleep -Seconds 5
    $process.Refresh()
    if ($process.HasExited -or !$process.Responding) { throw 'GUI lost responsiveness.' }
    Write-Host "GUI remains responsive: $($process.MainWindowTitle)"
} finally {
    if (!$process.HasExited) {
        Write-Host "Closing $gui"
        [void]$process.CloseMainWindow()
        if (!$process.WaitForExit(15000)) {
            Write-Host 'Closing only the GUI started in this disposable VM after the launch test.'
            $process.Kill()
            if (!$process.WaitForExit(10000)) { throw "Timed out after closing GUI" }
        } else { Write-Host "GUI closed with $($process.ExitCode)." }
    }
    $process.Dispose()
}
Assert-OriginalUnchanged

Invoke-BcuWinGet @('uninstall','--product-code',$code,'--silent','--disable-interactivity','--accept-source-agreements')
Assert-OriginalUnchanged
if (Get-ForkRegistration) { throw 'Portable registration survived uninstall.' }
foreach ($path in $commands) {
    if (Test-Path -LiteralPath $path) { throw "Program survived uninstall: $path" }
}
if (Test-Path -LiteralPath $target) {
    $left = @(Get-ChildItem -LiteralPath $target -Recurse -Force -File)
    $left | ForEach-Object { Write-Host "After WinGet uninstall: $($_.FullName) ($($_.Length) bytes)" }
    if ($left | Where-Object { $_.Extension -in '.exe','.dll','.json','.pdb','.cmd','.bat' }) {
        throw 'Program or runtime components left behind.'
    }
}
if ($target.TrimEnd('\') -in @(([string][Environment]::GetEnvironmentVariable('Path','User')).Split(';') | ForEach-Object { $_.TrimEnd('\') })) {
    Write-Warning 'This WinGet version preserved a reference to the installation directory in the user PATH.'
}
Write-Host 'WinGet removed both commands, program binaries and registration. The installed upstream version survived.'
