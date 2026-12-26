# RARLab.WinRAR x64 7.30.0, English release digest from WinGet.
$spec=@{
    name='WinRAR';version='7.30.0';process='WinRAR';displayPattern='^WinRAR(?: |$)'
    url='https://www.rarlab.com/rar/winrar-x64-730.exe'
    hash='FD96B506F92E06F5875734F7804AC8352058B892E547F6809F5C9946B83730B5'
    setupArgs=@('-s1');removeArgs=@('/S')
    uninstaller='Uninstall.exe';locations=@("$env:ProgramFiles\WinRAR")
    roots=@("$env:APPDATA\WinRAR","$env:LOCALAPPDATA\WinRAR")
    registry=@(
        foreach ($h in 'HKEY_CURRENT_USER','HKEY_LOCAL_MACHINE') {
            "$h\Software\WinRAR"
            "$h\Software\Classes\Applications\WinRAR.exe"
            "$h\Software\Classes\WinRAR"
            "$h\Software\Classes\WinRAR.ZIP"
            "$h\Software\Classes\WinRAR.ZIPLegacy"
            "$h\Software\Classes\WinRAR.RAR"
            "$h\Software\Classes\WinRAR.RAR5"
            "$h\Software\Classes\WinRAR.REV"
            "$h\Software\Classes\WinRAR.SFX"
            "$h\Software\Classes\WinRAR.7Z"
            "$h\Software\Classes\WinRAR.ISO"
            "$h\Software\Classes\*\shellex\ContextMenuHandlers\WinRAR"
            "$h\Software\Classes\Folder\shellex\ContextMenuHandlers\WinRAR"
        }
    )
}
function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:GITHUB_ACTIONS -ne 'true') {throw 'Hosted runner only'}
    function Start-ArchiveJob([string[]]$options) {
        $start=[Diagnostics.ProcessStartInfo]::new($exe)
        $start.WorkingDirectory=$documents
        $start.UseShellExecute=$false
        foreach ($arg in $options){$start.ArgumentList.Add($arg)}
        [Diagnostics.Process]::Start($start)
    }
    $reads=@(foreach ($n in 1..4) {
        $txt="billing-$n.csv"
        $zip="reports-$n.zip"
        $dest=Join-Path $documents "extracted-$n"
        $rows=@('item,price,quantity';foreach($m in 1..500){"sku-$n-$m,$($m*0.12),$($n+1)"})
        [IO.File]::WriteAllLines("$documents\$txt",[string[]]$rows)
        $p=Start-ArchiveJob @('a','-afzip','-ibck','-y',$zip,$txt)
        if(!$p.WaitForExit(20000) -or $p.ExitCode){throw 'Archive failed'}
        $view=Start-ArchiveJob @("$documents\$zip")
        foreach ($tick in 1..40) {
            Start-Sleep -Milliseconds 250
            $view.Refresh()
            if($view.HasExited){throw 'Viewer exited'}
            if($view.MainWindowTitle.Contains($zip)){break}
        }
        $title=$view.MainWindowTitle
        Write-Host "Archive window $title"
        if(!$title.Contains($zip)){throw 'Missing archive in window title'}
        Start-Sleep -Seconds 3
        if(!$view.CloseMainWindow() -or !$view.WaitForExit(15000)){throw 'Viewer did not close'}
        [void][IO.Directory]::CreateDirectory($dest)
        $p=Start-ArchiveJob @('x','-ibck','-y',$zip,"$dest\")
        if(!$p.WaitForExit(20000) -or $p.ExitCode){throw 'Extract failed'}
        $hash=(Get-FileHash -LiteralPath "$documents\$txt").Hash
        if((Get-FileHash -LiteralPath "$dest\$txt").Hash -ne $hash){throw 'Output mismatch'}
        [ordered]@{window=$title; archiveBytes=(Get-Item -LiteralPath "$documents\$zip").Length;verifiedSource=$hash}
    })
    $keys=@(Get-ChildItem 'HKCU:\Software\WinRAR' -Recurse -ErrorAction SilentlyContinue)
    Write-Host "WinRAR per-user subkeys created: $($keys.Count)"
    [ordered]@{rounds=$reads.Count; sessions=$reads; close='normal'; beforeRemovalSubkeys=$keys.Count}
}
