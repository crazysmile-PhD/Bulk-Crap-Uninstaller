# Digest from the published x64 user installer release asset.
$spec=@{
    name='VSCodium';version='1.143.17232';process='VSCodium';displayPattern='^VSCodium(?: |$)'
    url='https://github.com/VSCodium/vscodium/releases/download/1.143.17232/VSCodiumUserSetup-x64-1.143.17232.exe'
    hash='969c878c06f823e1e48fbc4c8bc5f8b4e25a303c24bc28d1623a492560b5607e'
    setupArgs=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-','/MERGETASKS=!runcode')
    removeArgs=@('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
    uninstaller='unins000.exe';locations=@("$env:LOCALAPPDATA\Programs\VSCodium")
    roots=@("$env:APPDATA\VSCodium","$env:LOCALAPPDATA\VSCodium","$env:USERPROFILE\.vscode-oss","$env:USERPROFILE\.vscodium")
    registry=@('HKEY_CURRENT_USER\Software\Classes\Applications\VSCodium.exe','HKEY_CURRENT_USER\Software\Classes\VSCodiumSourceFile',
        'HKEY_CURRENT_USER\Software\Classes\VSCodium','HKEY_CURRENT_USER\Software\Classes\codium')
}
function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    $projects=@('storefront','charts','tax','inventory','catalog')
    $reads=@(foreach ($project in $projects) {
        $dir=Join-Path $documents $project
        [void][IO.Directory]::CreateDirectory($dir)
        $file=Join-Path $dir "$project.js"
        [IO.File]::WriteAllText($file,"export const $project = (qty, price) => qty * price;")
        [IO.File]::WriteAllText("$dir\README.md","# $project documentation")
        [IO.File]::WriteAllText("$dir\package.json",(@{name=$project;version='1.0.0'}|ConvertTo-Json))
        $start=[Diagnostics.ProcessStartInfo]::new($exe)
        $start.UseShellExecute=$false
        $start.WorkingDirectory=$installDir
        foreach ($arg in '--new-window','--skip-welcome','--skip-release-notes','--disable-updates',$dir,$file) {
            $start.ArgumentList.Add($arg)
        }
        $p=[Diagnostics.Process]::Start($start)
        foreach ($tick in 1..50) {
            Start-Sleep -Milliseconds 500
            $p.Refresh()
            if ($p.HasExited) { throw 'Editor quit early' }
            if ($p.MainWindowTitle -like "*$project.js*") {break}
        }
        Start-Sleep -Seconds 5
        $p.Refresh()
        $title=$p.MainWindowTitle
        Write-Host "Project window: $title"
        if (!$title.Contains($project)) {throw "Unverified editor session: $title"}
        if (!$p.CloseMainWindow() -or !$p.WaitForExit(25000) -or $p.ExitCode) {throw "Editor failed to close"}
        Start-Sleep -Seconds 2
        [ordered]@{project=$project;window=$title;exitCode=$p.ExitCode}
    })
    [ordered]@{rounds=$reads.Count; sessions=$reads; close='normal'}
}
