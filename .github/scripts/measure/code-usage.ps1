# Microsoft.VisualStudioCode x64 user EXEs, hashes from microsoft/winget-pkgs.
$Profiles['vscode'] = @{
    Name = 'Microsoft Visual Studio Code (User)'
    Version = '1.151.0'
    Uri = 'https://vscode.download.prss.microsoft.com/dbazure/download/stable/b0a88f1ae0e77a6c2f8c67a67ff4f514ab307a97/VSCodeUserSetup-x64-1.151.0.exe'
    Sha256 = '591833ABD37E16767E97630DCD8A3D4695736B0AB813813864553E3C988ECC45'
    Match = '^Microsoft Visual Studio Code \(User\)$'
    DefaultDir = "$env:LOCALAPPDATA\Programs\Microsoft VS Code"
    InstallArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-','/MERGETASKS=!runcode')
    Exe = 'Code.exe'
    LaunchArgs = @('--new-window','--skip-welcome','--skip-release-notes','--disable-updates',"$Scratch\demo.txt")
    UninstallArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
    Data = @("$env:APPDATA\Code","$env:USERPROFILE\.vscode")
    Keys = @('HKCU:\Software\Classes\vscode','HKCU:\Software\Microsoft\Windows\CurrentVersion\App Paths\Code.exe')
}

function Get-CodePackages {
    # Marketplace downloads are normally extensionless ZIPs. Exclude metadata and signatures.
    $cache = "$env:APPDATA\Code\CachedExtensionVSIXs"
    if (!(Test-Path -LiteralPath $cache)) { return }
    foreach ($file in Get-ChildItem -LiteralPath $cache -File -Force) {
        try {
            $archive = [IO.Compression.ZipFile]::OpenRead($file.FullName)
            try {
                if ($archive.GetEntry('extension.vsixmanifest') -and $archive.GetEntry('extension/package.json')) {
                    [pscustomobject]@{name=$file.Name; bytes=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName).Hash}
                }
            } finally { $archive.Dispose() }
        } catch [IO.InvalidDataException] { continue }
    }
}

function Invoke-CodeUsage([string]$Exe) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
        $Exe -ne "$env:LOCALAPPDATA\Programs\Microsoft VS Code\Code.exe" -or
        (Get-Process -Name Code -ErrorAction SilentlyContinue)) { throw 'Expected a fresh hosted Code user installation.' }
    $cli = Join-Path (Split-Path -Parent $Exe) 'bin\code.cmd'
    $upgrade = [ordered]@{
        version='1.151.1'
        uri='https://vscode.download.prss.microsoft.com/dbazure/download/stable/5333c1dd678257d8b3d71cbd683e0923ad2d3d0d/VSCodeUserSetup-x64-1.151.1.exe'
        sha256='D83D74EA0A886445C3860B73C7D4CA2EE8C346E89540F0419B4E122F9BB8F4DA'
    }
    $extensions = @('esbenp.prettier-vscode','dbaeumer.vscode-eslint','redhat.vscode-yaml','ms-vscode.powershell')
    $sessions = @()
    $projects = @(
        @{folder='frontend'; name='index.js'; content='export const formatPrice = value => value.toFixed(2);'}
        @{folder='service'; name='config.yaml'; content="service: inventory"+[Environment]::NewLine+"port: 8000"}
        @{folder='reports'; name='report.ps1'; content='Get-Date -Format yyyy-MM-dd'}
    )
    $initial = @(Get-Registration)
    if ($initial.Count -ne 1 -or $initial[0].version -ne $App.Version -or
        $initial[0].key -notlike 'HKEY_CURRENT_USER\*') { throw 'Unexpected Code installation' }
    foreach ($id in $extensions) {
        & $cli --install-extension $id
        if ($LASTEXITCODE -ne 0) { throw "Code could not install $id" }
    }
    $installed = @(& $cli --list-extensions --show-versions)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list installed extensions' }
    foreach ($id in $extensions) {
        if (!($installed -like "$id@*")) { throw "Missing extension $id" }
    }
    $before = @(Get-CodePackages)
    Write-Host "Extensions $installed, retained VSIX files $($before.Count)"

    foreach ($project in $projects) {
        if ($sessions.Count -eq 2) {
            $setup = Join-Path $Scratch 'code-upgrade.exe'
            Invoke-WebRequest -Uri $upgrade.uri -OutFile $setup -ConnectionTimeoutSeconds 25 -OperationTimeoutSeconds 120 -MaximumRetryCount 2
            if ((Get-FileHash -LiteralPath $setup).Hash -ne $upgrade.sha256) { throw 'Upgrade hash mismatch' }
            Invoke-Installer $setup $App.InstallArgs
            Start-Sleep -Seconds 3
            $updated = @(Get-Registration)
            if ($updated.Count -ne 1 -or $updated[0].key -ne $initial[0].key -or
                $updated[0].version -ne $upgrade.version) { throw 'In-place upgrade did not complete' }
        }
        $dir = Join-Path $Scratch $project.folder
        New-Item -ItemType Directory -Path $dir | Out-Null
        $file = Join-Path $dir $project.name
        Set-Content -LiteralPath $file -Value $project.content -Encoding utf8
        $proc = Start-Program $Exe @('--new-window','--skip-welcome','--skip-release-notes','--disable-updates',$dir,$file)
        Start-Sleep -Seconds 12
        $proc.Refresh()
        if ($proc.HasExited -or $proc.Path -ne $Exe -or !$proc.MainWindowHandle) { throw "Missing Code window for $dir" }
        $record = [ordered]@{project=$project.folder; file=$project.name; title=$proc.MainWindowTitle;
            version=(Get-Item -LiteralPath $Exe).VersionInfo.ProductVersion}
        if (!$proc.CloseMainWindow() -or !$proc.WaitForExit(25000) -or $proc.ExitCode -ne 0) {
            throw "Failed to close Code normally for $dir"
        }
        $record.exitCode = $proc.ExitCode
        $sessions += $record
        Write-Host ('CODE ' + ($record | ConvertTo-Json -Compress))
        Start-Sleep -Seconds 3
    }
    $retained = @(Get-CodePackages)
    $final = @(& $cli --list-extensions --show-versions)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot list extensions after upgrade' }
    Write-Result 'code-usage' ([ordered]@{
        initial=$initial[0]; upgrade=$upgrade; extensions=$installed; afterUpgrade=$final
        sessions=$sessions; packagesAfterInstall=$before; packagesAfterSessions=$retained
        cachedBytes=[long]($retained | Measure-Object bytes -Sum).Sum
    })
    $App.Sha256=$upgrade.sha256
    $App.Version=$upgrade.version
    $App.Uri=$upgrade.uri
}
