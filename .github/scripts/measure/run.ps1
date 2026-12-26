param([ValidateSet('Start','Remove','Direct','Final')][string]$Stage = 'Start')
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    !$IsWindows -or !$env:RUNNER_TEMP) { throw 'Run on a disposable GitHub-hosted Windows VM.' }
$Scratch = Join-Path $env:RUNNER_TEMP 'bcu-usage'
$Out = Join-Path $env:GITHUB_WORKSPACE 'measurements'
$Profiles = @{}
. "$PSScriptRoot\profiles.ps1"
. "$PSScriptRoot\browser-usage.ps1"
. "$PSScriptRoot\code-usage.ps1"
. "$PSScriptRoot\electron-usage.ps1"
. "$PSScriptRoot\evidence.ps1"
$ForcedRun = $env:BCU_APP_ID -eq 'audacity-forced'
$CustomRun = $env:BCU_APP_ID -in 'sharex-custom','notepadplusplus-custom','audacity-custom'
$ProfileId = if ($ForcedRun) { 'audacity' } elseif ($CustomRun) { $env:BCU_APP_ID -replace '-custom$','' } else { $env:BCU_APP_ID }
$Repeated=$ProfileId -in 'obsidian','drawio','vscode','firefoxdev'
$App = $Profiles[$ProfileId]
if (!$App) { throw 'Unknown app profile' }

function Write-Result($Name,$Value) {
    ConvertTo-Json -InputObject $Value -Depth 12 | Set-Content -LiteralPath "$Out\$Name.json" -Encoding utf8
}
function Get-Registration {
    foreach ($parent in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node','HKCU:\Software\WOW6432Node') {
        $base = "$parent\Microsoft\Windows\CurrentVersion\Uninstall"
        if (Test-Path -LiteralPath $base) {
            foreach ($key in Get-ChildItem -LiteralPath $base) {
                if ($key.GetValue("DisplayName") -match $App.Match) {
                    [pscustomobject]@{
                        key=$key.Name; name=$key.GetValue('DisplayName'); version=$key.GetValue('DisplayVersion')
                        uninstall=$key.GetValue('UninstallString'); location=$key.GetValue('InstallLocation')
                    }
                }
            }
        }
    }
}
function Get-Shortcuts {
    foreach ($where in 'Programs','CommonPrograms','CommonDesktopDirectory','DesktopDirectory') {
        $base = [Environment]::GetFolderPath($where)
        if ($base -and (Test-Path -LiteralPath $base)) {
            Get-ChildItem -LiteralPath $base -Recurse -Filter '*.lnk' -File -Force | ForEach-Object FullName
        }
    }
}
function Measure-Leftovers([string]$Name) {
    $plan = Get-Content -Raw -LiteralPath "$Out\allow.json" | ConvertFrom-Json
    $capture = $Name -in 'publisher','final'
    $inventory = [Collections.Generic.List[object]]::new()
    $entries = @(
        foreach ($path in @($plan.folders) + @($plan.files)) {
            if (!(Test-Path -LiteralPath $path)) { continue }
            $root = Get-Item -LiteralPath $path -Force
            if ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $path" }
            $nodes = if ($root.PSIsContainer) { Get-ChildItem -LiteralPath $path -Recurse -Force } else { $root }
            $files = @($nodes | Where-Object { !$_.PSIsContainer })
            $total = [long]0
            foreach ($entry in $files) {
                $total += $entry.Length
                if ($capture) { $inventory.Add((Get-FileEvidence $entry)) }
            }
            $row = [ordered]@{path=$path; files=$files.Count; bytes=$total; dirs=[int]$root.PSIsContainer+@($nodes | Where-Object PSIsContainer).Count}
            if ($Name -eq 'publisher') {
                $row.largest = @($files | Sort-Object Length -Descending | Select-Object -First 8 | ForEach-Object {
                    $detail = [ordered]@{name=[IO.Path]::GetRelativePath($root.FullName,$_.FullName); bytes=$_.Length}
                    if ($_.Length -gt 100MB) {
                        $fullName = $_.FullName
                        $detail.sha256 = $inventory.Find({ param($item) $item.path -eq $fullName }).sha256
                        $detail.sameAsSetup = $detail.sha256 -eq $App.Sha256
                    }
                    if ($_.Length -lt 4MB -and $_.Extension -in '.txt','.xml','.ini','.cfg','.json') {
                        $detail.referencesSample = [bool](Select-String -LiteralPath $_.FullName -SimpleMatch -Pattern 'demo.wav','demo.pdf','demo.txt' -Quiet)
                    }
                    [pscustomobject]$detail
                })
            }
            [pscustomobject]$row
        }
    )
    $keys = @(
        foreach ($key in $plan.keys) {
            $path="Registry::$key"
            if (!(Test-Path -LiteralPath $path)) { continue }
            $all = @((Get-Item -LiteralPath $path)) + @(Get-ChildItem -Recurse -LiteralPath $path)
            [pscustomobject]@{key=$key; count=$all.Count; values=($all | Measure-Object ValueCount -Sum).Sum}
        }
    )
    $state = [ordered]@{
        phase=$Name; paths=$entries; keys=$keys
        bytes=[long]($entries | Measure-Object bytes -Sum).Sum
        files=[int]($entries | Measure-Object files -Sum).Sum
        dirs=[int]($entries | Measure-Object dirs -Sum).Sum
        registry=[int]($keys | Measure-Object count -Sum).Sum
        values=[int]($keys | Measure-Object values -Sum).Sum
    }
    if ($capture) {
        if ($CustomRun -or $Repeated) {
            $markers = Get-Content -Raw -LiteralPath "$Out\markers.json" | ConvertFrom-Json
            foreach ($marker in $markers) {
                $entry = $inventory.Find({ param($item) $item.path -eq $marker.path })
                if ($entry) { $entry.protected = 'custom' }
                if ($Name -eq 'publisher' -and $entry.sha256 -ne $marker.sha256) {
                    throw "Custom file changed or missing after publisher uninstall: $($marker.path)"
                }
            }
        }
        Write-Result "$Name-files" $inventory.ToArray()
    }
    Write-Result $Name $state
    Write-Host ("RESULT $Name " + ($state | ConvertTo-Json -Compress -Depth 6))
}
function Start-Program([string]$Exe,[string[]]$Arguments) {
    $info=[Diagnostics.ProcessStartInfo]::new($Exe)
    $info.UseShellExecute=$false
    $info.WorkingDirectory = Split-Path -Parent $Exe
    foreach ($arg in $Arguments) { $info.ArgumentList.Add($arg) }
    [Diagnostics.Process]::Start($info)
}
function Invoke-Installer([string]$Exe,[string[]]$Arguments) {
    $process=Start-Program $Exe $Arguments
    if (!$process.WaitForExit(150000)) { throw "Installer timeout for $Exe" }
    Write-Host "$Exe exit code $($process.ExitCode)"
    if ($process.ExitCode -notin 0,3010) { throw "Installer exited with $($process.ExitCode)" }
}

if ($Stage -eq 'Remove') {
    $state = Get-Content -Raw -LiteralPath "$Out\session.json" | ConvertFrom-Json
    $App.Sha256 = $state.hash
    $reg = @(Get-Registration)
    if ($reg.Count -ne 1 -or $reg[0].key -ne $state.registration.key -or
        $reg[0].uninstall -ne $state.registration.uninstall) { throw 'Registration changed' }
    if ($reg[0].uninstall -notmatch '^\s*"?(.+?\.exe)"?(?:\s|$)') { throw 'Unknown uninstall command' }
    $exe = [IO.Path]::GetFullPath($Matches[1])
    $prefix = [IO.Path]::TrimEndingDirectorySeparator($state.installDir) + '\'
    if (!$exe.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $exe -PathType Leaf)) {
        throw "Unverified publisher uninstaller $exe"
    }
    if ($env:BCU_USE_DIALOG -eq '1') {
        . "$PSScriptRoot\dialog.ps1"
        Invoke-RegisteredDialog $exe $state.registration.uninstall
    } else {
        Invoke-Installer $exe $App.UninstallArgs
    }
    for ($i=0; $i -lt 45; $i++) {
        if (!(Test-Path -LiteralPath "Registry::$($reg[0].key)") -and !(Test-Path -LiteralPath $state.exe)) { break }
        Start-Sleep -Seconds 1
    }
    Start-Sleep -Seconds 5
    if (@(Get-Registration).Count -or (Test-Path -LiteralPath $state.exe)) { throw 'Uninstall incomplete' }
    Measure-Leftovers 'publisher'
    exit 0
}
if ($Stage -in 'Direct','Final') {
    Measure-Leftovers $Stage
    exit 0
}

New-Item -ItemType Directory -Path $Out,$Scratch | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\run.ps1","$PSScriptRoot\profiles.ps1" -Destination $Out
Copy-Item -LiteralPath "$PSScriptRoot\evidence.ps1" -Destination $Out
Copy-Item -LiteralPath "$PSScriptRoot\browser-usage.ps1","$PSScriptRoot\code-usage.ps1","$PSScriptRoot\electron-usage.ps1" -Destination $Out
Copy-Item -LiteralPath "$PSScriptRoot\dialog.ps1","$PSScriptRoot\UninstallDialog.cs" -Destination $Out
. "$PSScriptRoot\inputs.ps1"
$pre = @(Get-Registration)
$links = @(Get-Shortcuts)
$keys = @($App.Keys | ForEach-Object { $_ -replace '^HKCU:', 'HKEY_CURRENT_USER' -replace '^HKLM:', 'HKEY_LOCAL_MACHINE' })
$watched = @($App.DefaultDir) + @($App.Data)
$present = @($watched + $App.Keys | Where-Object { Test-Path -LiteralPath $_ })
if ($pre.Count -or $present.Count) { throw "Pre-existing program or data in this image: $present" }
$pkg = Join-Path $Scratch 'setup.exe'
Write-Host "Measuring $($App.Name) $($App.Version) on $([Environment]::OSVersion)"
$sources = @($App.Uri)
if ($env:BCU_APP_ID -eq 'vlc') {
    $sources += $App.Uri.Replace('download.videolan.org/pub/videolan/', 'get.videolan.org/')
    $sources += $App.Uri.Replace('download.videolan.org/pub/videolan/', 'download.videolan.org/')
}
if ($env:BCU_APP_ID -eq 'keepass') {
    $sources = @('phoenixnap','netix','twds','pilotfiber' | ForEach-Object { "$($App.Uri)?use_mirror=$_" })
    $sources += $App.Uri.Replace('downloads.sourceforge.net','twds.dl.sourceforge.net')
}
$verified = $false
foreach ($source in $sources) {
    try {
        Invoke-WebRequest -Uri $source -OutFile $pkg -ConnectionTimeoutSeconds 25 -OperationTimeoutSeconds 75 -MaximumRetryCount 2 -RetryIntervalSec 5
        $hash = (Get-FileHash -LiteralPath $pkg -Algorithm SHA256).Hash
        if ($hash -ne $App.Sha256) { throw "Installer hash mismatch $hash" }
        $verified = $true
        $App.Uri = $source
        break
    } catch {
        Write-Warning "Rejected download from $source. $($_.Exception.Message)"
    }
}
if (!$verified) { throw "No verified installer for $($App.Name)" }
Write-Host "Verified installer $hash"
Invoke-Installer $pkg $App.InstallArgs
Start-Sleep -Seconds 3
$reg = @(Get-Registration)
if ($reg.Count -ne 1) { throw "Expected one new uninstall entry. Found $($reg.Count)." }
$reg = $reg[0]
Write-Host ($reg | ConvertTo-Json -Compress)
$root = $App.DefaultDir
$exe = Join-Path $root $App.Exe
if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw "Cannot find app at $exe" }
$newLinks = @(Get-Shortcuts | Where-Object { $_ -notin $links })
Write-Result 'allow' ([ordered]@{folders=$watched; keys=$keys; files=$newLinks})
Measure-Leftovers 'installed'
if ($Repeated) {
    switch ($ProfileId) {
        'vscode' { Invoke-CodeUsage $exe }
        'firefoxdev' {
            $timer = [Diagnostics.Stopwatch]::StartNew()
            Invoke-BrowserUsage $exe
            $browserSeconds = [math]::Round($timer.Elapsed.TotalSeconds,1)
        }
        default { Invoke-ElectronUsage $exe }
    }
    $watched = @($App.DefaultDir) + @($App.Data)
    $newLinks = @(Get-Shortcuts | Where-Object { $_ -notin $links })
    Write-Result 'allow' ([ordered]@{folders=$watched; keys=$keys; files=$newLinks})
    $hash=$App.Sha256
    $reg = @(Get-Registration)
    if ($reg.Count -ne 1) { throw 'Ambiguous or missing registration after usage.' }
    $reg=$reg[0]
    Write-Host ('REGISTRATION ' + ($reg | ConvertTo-Json -Compress))
}
$activity = [ordered]@{ label=$App.Name; id=$env:BCU_APP_ID; pin=$App.Version; uri=$App.Uri; hash=$hash;
    registration=$reg; installDir=$root; exe=$exe; version=(Get-Item -LiteralPath $exe).VersionInfo.ProductVersion;
    launchArgs=$App.LaunchArgs; uninstallArgs=$App.UninstallArgs; system=[Environment]::OSVersion.VersionString;
    interactive=[Environment]::UserInteractive; close=''; titles=@(); seconds=0 }
if ($env:BCU_USE_DIALOG -eq '1') {
    $activity.uninstallArgs = $reg.uninstall -replace '^\s*"?(.+?\.exe)"?\s*',''
}
if ($ProfileId -eq 'firefoxdev') {
    # Firefox launches a child process. Each measured page already required a verified, clean browser exit.
    $activity.close = 'Window closed'
    $activity.launchArgs = @('5 local audio library pages')
    $activity.seconds = $browserSeconds
} else {
$watch = [Diagnostics.Stopwatch]::StartNew()
$appProcess=Start-Program $exe $App.LaunchArgs
for ($s=0; $s -lt 15; $s++) {
    Start-Sleep -Seconds 1
    $appProcess.Refresh()
    if ($appProcess.HasExited) { break }
    if ($appProcess.MainWindowTitle -and $appProcess.MainWindowTitle -notin $activity.titles) {
        $activity.titles += $appProcess.MainWindowTitle
    }
}
# Reproduce the original Audacity run in a separate VM, leaving its first-run dialog open.
if (!$ForcedRun -and !$appProcess.HasExited -and $ProfileId -in 'sumatrapdf','audacity','sharex') {
    Add-Type -Path "$PSScriptRoot\UninstallDialog.cs"
    $activity.requests = @()
    for ($step=0; $step -lt 10 -and !$appProcess.HasExited; $step++) {
        $appProcess.Refresh()
        if ($appProcess.Path -ne $exe) { break }
        $windows = @([UninstallDialog]::Visible([int[]]@($appProcess.Id)))
        $text = ($windows | Where-Object { $_.Text } | ForEach-Object { $_.Text -replace '\s+',' ' }) -join ' | '
        $context = $text.Substring(0,[math]::Min(280,$text.Length))
        Write-Host "APP $context"
        $window = $windows | Where-Object TopLevel | Select-Object -First 1
        $buttons = @($windows | Where-Object { $_.Button -and $_.Enabled })
        if ($ProfileId -eq 'sharex' -and $step -in 1,4,7) {
            $quit = Start-Program $exe @('-ExitShareX')
            $activity.requests += 'ShareX -ExitShareX'
        } elseif ($window) {
            $choice = $null
            if ($ProfileId -eq 'audacity') {
                # The only project on this machine was created from our generated WAV.
                $labels = if ($text -match 'save (changes|project)|save.*before closing') { '^(No|Don.t Save)$' } else { '^(OK|Close)$' }
                $choice = $buttons | Where-Object { $_.Text.Replace('&','') -match $labels } | Select-Object -First 1
            }
            if ($choice -and [UninstallDialog]::Click($choice)) {
                $activity.requests += "Click $($choice.Text) on $($window.Text)"
            } elseif ([UninstallDialog]::Close($window)) {
                $activity.requests += "Close $($window.Class) $($window.Text)"
            }
        }
        [void]$appProcess.WaitForExit(1800)
    }
}
$activity.seconds = [math]::Round($watch.Elapsed.TotalSeconds,1)
if ($appProcess.HasExited) {
    $activity.close = "Exited $($appProcess.ExitCode)"
} else {
    $requested = $appProcess.CloseMainWindow()
    if ($requested -and $appProcess.WaitForExit(8000)) { $activity.close='Window closed' }
    else { $activity.close='Still running' }
}
Start-Sleep -Seconds 2
foreach ($process in Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue) {
    if ($process.Path -eq $exe -and !$process.HasExited) {
        $activity.close = 'Forced in test VM'
        $process.Kill()
        [void]$process.WaitForExit(5000)
    }
}
Start-Sleep -Seconds 2
}
Write-Result 'session' $activity
Write-Host ("SESSION " + ($activity | ConvertTo-Json -Compress -Depth 4))
if ($ForcedRun -ne ($activity.close -eq 'Forced in test VM')) { throw 'The actual exit mode differed from the requested scenario.' }
if ($CustomRun) {
    . "$PSScriptRoot\personal.ps1"
    $markers = @(New-PersonalSamples | ForEach-Object { Get-FileEvidence (Get-Item -LiteralPath $_) })
    $expected = @{sharex=6; notepadplusplus=7; audacity=3}
    if ($markers.Count -ne $expected[$ProfileId]) { throw 'Missing custom test files.' }
    Write-Result 'markers' $markers
}
if($Repeated) {
    $draftRoot=Join-Path $App.Data[0] 'Backups'
    [void][IO.Directory]::CreateDirectory($draftRoot)
    $draft=Join-Path $draftRoot 'unsaved-draft.txt'
    [IO.File]::WriteAllText($draft,'Synthetic unsaved work')
    $note=Join-Path $App.Data[0] 'personal-notes.md'
    [IO.File]::WriteAllText($note,'A personal note in an application profile')
    $markers = @($draft,$note | ForEach-Object {Get-FileEvidence (Get-Item -LiteralPath $_)})
    Write-Result 'markers' $markers
    $docs = @(Get-ChildItem -LiteralPath $Scratch -Recurse -File | Where-Object { $_.Extension -in '.md','.drawio','.js','.yaml','.ps1' } | Get-FileHash)
    if (Test-Path "$Out\electron-documents.json") {
        $originals=@(Get-Content "$Out\electron-documents.json" -Raw | ConvertFrom-Json)
        $docs=@(foreach ($original in $originals) {Get-FileHash -LiteralPath $original.Path})
        $changedDuringUse=@($docs | Where-Object {$_.Hash -notin $originals.Hash}).Count
        Write-Host "Document count $($docs.Count), $changedDuringUse modified by the application before uninstall"
    }
    Write-Result 'before-uninstall-documents' $docs
}
$installedDefaults = Get-InstalledDefaults $root
Measure-Leftovers 'used'
dotnet "$env:GITHUB_WORKSPACE\source\TestProbe\bin\TestProbe.dll" real-app-probe $reg.key "$Out\run.ps1"
$probeExit = $LASTEXITCODE
if (Test-Path -LiteralPath "$Out\probe-summary.json") { Write-Host ('PROBE ' + (Get-Content "$Out\probe-summary.json" -Raw)) }
if ($probeExit -ne 0) { throw "Comparison failed, exit $probeExit" }
Measure-Leftovers 'final'
Compare-FileEvidence $installedDefaults
if($Repeated) {
    foreach($document in $docs){ if((Get-FileHash -LiteralPath $document.Path).Hash -ne $document.Hash){throw 'A workspace document changed.'} }
    Write-Host ('RESULT workspace ' + (@{preserved=$docs.Count;modifiedBeforeUninstall=[int]$changedDuringUse} | ConvertTo-Json -Compress))
}
