# Digest from the machine x64 WinGet manifest. Leave the browser profile intact on uninstall.
$spec=@{
    name='Brave';version='159.1.101.68';process='brave';displayPattern='^Brave(?: Browser)?$'
    url='https://github.com/brave/brave-browser/releases/download/v1.101.68/BraveBrowserStandaloneSetup.exe'
    hash='9FE16C1B7B2B79555CF063BB63E21279860E68BB1325A0BE560B36D38C983549'
    setupArgs=@('/silent','/install')
    removeArgs=@('--uninstall','--system-level','--force-uninstall','--verbose-logging')
    uninstaller='setup.exe';locations=@("$env:ProgramFiles\BraveSoftware\Brave-Browser\Application")
    roots=@("$env:LOCALAPPDATA\BraveSoftware\Brave-Browser\User Data\Default","$env:LOCALAPPDATA\BraveSoftware\Brave-Browser","$env:APPDATA\BraveSoftware\Brave-Browser")
    registry=@(
        foreach ($h in 'HKEY_CURRENT_USER','HKEY_LOCAL_MACHINE') {
            "$h\Software\BraveSoftware\Brave-Browser"
            "$h\Software\Classes\BraveHTML"
            "$h\Software\Classes\BravePDF"
            "$h\Software\Classes\Applications\brave.exe"
            "$h\Software\Classes\BraveBHTML"
            "$h\Software\Clients\StartMenuInternet\Brave"
            "$h\Software\WOW6432Node\BraveSoftware\Brave-Browser"
        }
    )
}
function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') {throw 'Requires hosted trials'}
    $tmp=Join-Path $env:RUNNER_TEMP 'loopback'
    [void][IO.Directory]::CreateDirectory($tmp)
    $start=[Diagnostics.ProcessStartInfo]::new((Get-Command python -CommandType Application | Select-Object -First 1).Source)
    $start.UseShellExecute=$false
    $start.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $start.ArgumentList.Add("$PSScriptRoot\local-site.py")
    $start.ArgumentList.Add($tmp)
    $server=[Diagnostics.Process]::Start($start)
    function Get-BrowserProcesses { Get-Process -Name brave -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } }
    $closeInfo=@{remainingProcesses=0;sessionsWithBackgroundProcesses=0}
    function Close-Browser {
        foreach ($p in Get-BrowserProcesses) { if (!$p.HasExited -and $p.MainWindowHandle) { [void]$p.CloseMainWindow() } }
        for ($i=0; $i -lt 24 -and @(Get-BrowserProcesses).Count; $i++) {
            Start-Sleep -Milliseconds 500
            if ($i -in 6,12) {
                foreach ($p in Get-BrowserProcesses) { if (!$p.HasExited -and $p.MainWindowHandle) { [void]$p.CloseMainWindow() } }
            }
        }
        if (@(Get-BrowserProcesses).Count) {
            $closeInfo.sessionsWithBackgroundProcesses++
            foreach ($p in Get-BrowserProcesses) {
                if (!$p.HasExited -and $p.Path -eq $exe -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted') {
                    try { $p.Kill(); $closeInfo.remainingProcesses++ } catch { if (!$p.HasExited) {throw} }
                }
            }
            Start-Sleep -Seconds 3
        }
        if (@(Get-BrowserProcesses).Count) { throw 'Browser process remained on disposable VM' }
    }
    try {
        for($t=0;$t -lt 40 -and !(Test-Path "$tmp\port");$t++){ Start-Sleep -Milliseconds 250 }
        $port=[int](Get-Content -Raw "$tmp\port")
        Close-Browser
        $reads=@(foreach ($n in 1..5) {
            $start=[Diagnostics.ProcessStartInfo]::new($exe)
            $start.UseShellExecute=$false
            $start.WorkingDirectory=$installDir
            foreach ($arg in '--no-first-run','--no-default-browser-check','--disable-background-mode',"http://127.0.0.1:$port/s/$n"){ $start.ArgumentList.Add($arg) }
            [void][Diagnostics.Process]::Start($start)
            $done="$tmp\done-$n"
            for($t=0;$t -lt 90 -and !(Test-Path $done);$t++){ Start-Sleep -Milliseconds 500 }
            if(!(Test-Path $done)){throw "No verified browser completion for $n"}
            Start-Sleep -Seconds 3
            $windows=@(Get-BrowserProcesses | Where-Object MainWindowHandle | Select-Object -ExpandProperty MainWindowTitle)
            Close-Browser
            $cache=@(Get-ChildItem -LiteralPath "$($spec.roots[0])\Cache\Cache_Data" -File -Recurse -Force)
            $total=[long]($cache|Measure-Object Length -Sum).Sum
            Write-Host "Browser session $n with 24 clips; disk cache $total bytes"
            [ordered]@{round=$n;windows=$windows;clips=24;bytes=[int](Get-Content -Raw $done);cacheFiles=$cache.Count;cacheBytes=$total}
        })
        [ordered]@{rounds=$reads.Count;sessions=$reads;close=$closeInfo}
    } finally { if(!$server.HasExited){$server.Kill();$server.WaitForExit()} }
}
