# Official NSIS x64 installers. Digests from the GitHub release assets, also
# published for draw.io in microsoft/winget-pkgs manifests/j/JGraph/Draw.
$Profiles['drawio'] = @{
    Name = 'draw.io'
    Version = '33.0.6'
    Uri = 'https://github.com/jgraph/drawio-desktop/releases/download/v33.0.6/draw.io-33.0.6-windows-installer.exe'
    Sha256 = '49BD1B98F9F0770863799569AA981E9F20E7905B697C68E21F21732B126293D7'
    Match = '^draw\.io(?: [0-9.]+)?$'
    InstallArgs = @('/S','/allusers')
    Exe = 'draw.io.exe'
    LaunchArgs = @()
    UninstallArgs = @('/S','/allusers')
    Data = @("$env:APPDATA\draw.io","$env:LOCALAPPDATA\draw.io-updater")
    Keys = @('HKCU:\Software\draw.io','HKLM:\Software\draw.io')
    DefaultDir = "$env:ProgramFiles\draw.io"
}

function Invoke-ElectronUsage([string]$Exe) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
        !$IsWindows -or $ProfileId -notin 'obsidian','drawio') { throw 'Unexpected usage environment.' }

    $notes = $ProfileId -eq 'obsidian'
    $workspace = Join-Path $Scratch 'Fieldwork'
    New-Item -ItemType Directory -Path $workspace | Out-Null
    if ($notes) {
        $target = '1.16.2'
        $uri = "https://github.com/obsidianmd/obsidian-releases/releases/download/v$target/Obsidian-$target.exe"
        $sha = '7091E2CBB364120D9A217A63C9EB95E09998D19CD888D1A5DCED8B6F461D7F4C'
        # Register the synthetic local vault only. Obsidian builds its own index and layout.
        New-Item -ItemType Directory -Path "$workspace\.obsidian",$App.Data[0] -Force | Out-Null
        $vault = @{path=$workspace;ts=[DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds();open=$true}
        @{vaults=@{'ab4e7101307c9130'=$vault}} | ConvertTo-Json -Depth 4 |
            Set-Content -LiteralPath "$($App.Data[0])\obsidian.json" -Encoding utf8
        foreach ($i in 1..120) {
            @(
                "# Survey $i"
                "Previous site [[Survey-$((($i+118)%120)+1)]] and next site [[Survey-$(($i%120)+1)]]."
                "## Measurements"
                foreach ($j in 1..12) {
                    "- Transect $j, $((13*$i+7*$j)%51) seedlings observed. Compare [[Survey-$(($i*$j%120)+1)]]."
                }
                '- [ ] Confirm observations at the next field visit. #review'
            ) | Set-Content -LiteralPath "$workspace\Survey-$i.md" -Encoding utf8
        }
    } else {
        $target = '33.0.9'
        $uri = "https://github.com/jgraph/drawio-desktop/releases/download/v$target/draw.io-$target-windows-installer.exe"
        $sha = '6F5ADE6338226F7D53CF57875B2324DB7D603475F069B7529AFB08F97267A3FB'
        foreach ($i in 1..4) {
            @(
                '<mxfile host="Electron"><diagram name="Survey"><mxGraphModel><root><mxCell id="0"/><mxCell id="1" parent="0"/>'
                foreach ($j in 2..25) {
                    $x = 30 + (($j-2)%4)*170
                    $y = 30 + [int][math]::Floor(($j-2)/4)*95
                    '<mxCell id="{0}" value="Site {1} / Plot {0}" style="rounded=1;fillColor=#dae8fc;" vertex="1" parent="1"><mxGeometry x="{2}" y="{3}" width="125" height="55" as="geometry"/></mxCell>' -f $j,$i,$x,$y
                    if (($j-2)%4 -ne 0) {
                        '<mxCell id="e{0}" edge="1" parent="1" source="{1}" target="{0}"><mxGeometry relative="1" as="geometry"/></mxCell>' -f $j,($j-1)
                    }
                }
                '</root></mxGraphModel></diagram></mxfile>'
            ) | Set-Content -LiteralPath "$workspace\Site-$i.drawio" -Encoding utf8
        }
    }
    $documents = @(Get-ChildItem -LiteralPath $workspace -File | Get-FileHash -Algorithm SHA256)
    $report = [ordered]@{
        initial=$App.Version; source=$App.Uri; sha256=$App.Sha256
        target=$target; targetSource=$uri; targetSha256=$sha; documents=$documents.Count
        sessions=@(); upgrade='pending'
    }
    foreach ($round in 1..4) {
        $stem = if ($notes) { "Survey-$($round*23)" } else { "Site-$round" }
        $arg = if ($notes) { "obsidian://open?vault=Fieldwork&file=$stem" } else { "$workspace\$stem.drawio" }
        $App.LaunchArgs = @($arg)
        if ($round -eq 4) { break } # Standard run.ps1 session opens the fourth document.

        $version = (Get-Item -LiteralPath $Exe).VersionInfo.ProductVersion
        $process = Start-Program $Exe $App.LaunchArgs
        $titles = @()
        $duration = if ($round -eq 1) { 35 } else { 12 }
        foreach ($s in 1..$duration) {
            Start-Sleep -Seconds 1
            $process.Refresh()
            if ($process.HasExited) { throw "Early exit during $stem" }
            if ($process.MainWindowTitle -and $process.MainWindowTitle -notin $titles) {
                $titles += $process.MainWindowTitle
            }
        }
        $packages = @(
            if (Test-Path -LiteralPath $App.Data[1]) {
                Get-ChildItem -LiteralPath $App.Data[1] -Filter '*.exe' -File -Recurse | ForEach-Object {
                    $digest = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash
                    [pscustomobject]@{path=$_.FullName; bytes=$_.Length; sha256=$digest; target=($digest -eq $sha)}
                }
            }
        )
        if (!$process.CloseMainWindow() -or !$process.WaitForExit(20000) -or $process.ExitCode -ne 0) {
            throw "Could not close $stem normally."
        }
        $opened = [bool]($titles -match [regex]::Escape($stem))
        if ($notes -and (Test-Path -LiteralPath "$workspace\.obsidian\workspace.json")) {
            $opened = $opened -or (Select-String -LiteralPath "$workspace\.obsidian\workspace.json" -SimpleMatch "$stem.md" -Quiet)
        }
        $report.sessions += [ordered]@{document=$stem; version=$version; seconds=$duration; titles=$titles;
            opened=$opened; exit=$process.ExitCode; updaterFiles=$packages}
        Write-Result 'electron' $report
        Write-Host ('ELECTRON ' + ($report.sessions[-1] | ConvertTo-Json -Compress -Depth 5))
        if (!$opened) { throw "Cannot confirm opening $stem." }
        Start-Sleep -Seconds 3
        if ($round -ne 1) { continue }

        # draw.io can apply a background update on exit. Obsidian can update
        # its app bundle independently of the registered desktop installer.
        $settle = if ($packages.target -contains $true) { 60 } else { 8 }
        for ($n=0; $n -lt $settle; $n++) {
            $registration = @(Get-Registration)
            if ($registration.Count -eq 1 -and $registration[0].version -eq $target -and (Test-Path -LiteralPath $Exe)) { break }
            Start-Sleep -Seconds 1
        }
        if ($registration.Count -ne 1) { throw 'Missing or ambiguous registration during upgrade.' }
        if ($registration[0].version -eq $target) {
            $report.upgrade = 'automatic'
        } elseif ($registration[0].version -eq $App.Version) {
            $upgrade = Join-Path $Scratch 'upgrade.exe'
            Invoke-WebRequest -Uri $uri -OutFile $upgrade -MaximumRetryCount 2 -ConnectionTimeoutSeconds 25 -OperationTimeoutSeconds 90
            if ((Get-FileHash -LiteralPath $upgrade -Algorithm SHA256).Hash -ne $sha) { throw 'Rejected upgrade digest.' }
            Invoke-Installer $upgrade $App.InstallArgs
            $report.upgrade = 'verified installer'
        } else { throw "Unexpected upgrade to $($registration[0].version)" }
        Start-Sleep -Seconds 4
        $registration = @(Get-Registration)
        if ($registration.Count -ne 1 -or $registration[0].version -ne $target -or !(Test-Path -LiteralPath $Exe)) {
            throw 'Upgrade was not verified.'
        }
        $App.Version = $target
        $App.Uri = $uri
        $App.Sha256 = $sha
        Write-Result 'electron' $report
    }
    # A program may rewrite line endings when opening an existing note. Capture the
    # uninstall baseline after the last session, and separately report use-time changes.
    Write-Result 'electron-documents' $documents
}
