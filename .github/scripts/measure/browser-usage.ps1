$Profiles['firefoxdev'] = @{
    Name='Firefox Developer Edition'
    Version='163.0b7'
    Uri='https://archive.mozilla.org/pub/devedition/releases/163.0b7/win64/en-US/Firefox%20Setup%20163.0b7.exe'
    Sha256='1E76C416C754391DF6FD370A6FBEEDD57BA3827C96794A45EE22CE563219318F'
    Match='^(?:Mozilla )?Firefox Developer Edition(?:\s|\(|$)'
    DefaultDir="$env:ProgramFiles\Firefox Developer Edition"
    InstallArgs=@('/S','/MaintenanceService=false','/DesktopShortcut=false','/TaskbarShortcut=false')
    Exe='firefox.exe'
    LaunchArgs=@('-no-remote','-new-instance','-url','about:blank')
    Data=@()
    Keys=@()
}

function Invoke-BrowserUsage([string]$Exe) {
    $python=(Get-Command python -CommandType Application | Select-Object -First 1).Source
    $server=Start-Program $python @("$PSScriptRoot\local-site.py",$Scratch)
    $runs=@()
    try {
        for($n=0;$n -lt 30 -and !(Test-Path "$Scratch\port");$n++){Start-Sleep -Milliseconds 250}
        $port=[int](Get-Content -Raw "$Scratch\port")
        foreach($i in 1..5) {
            $p=Start-Program $Exe @('-no-remote','-new-instance','-url',"http://127.0.0.1:$port/s/$i")
            $done="$Scratch\done-$i"
            for($n=0;$n -lt 90 -and !(Test-Path $done);$n++){Start-Sleep -Milliseconds 500}
            if(!(Test-Path $done)){throw "No verified page completion for $i"}
            Start-Sleep -Seconds 2
            $live=@(Get-Process -Name firefox | Where-Object {$_.Path -eq $Exe -and $_.MainWindowHandle})
            foreach($f in $live){[void]$f.CloseMainWindow()}
            for($n=0;$n -lt 30 -and @(Get-Process -Name firefox -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $Exe}).Count;$n++){Start-Sleep -Milliseconds 500}
            if(@(Get-Process -Name firefox -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $Exe}).Count){throw 'Browser failed to close'}
            $prof=@(Get-ChildItem "$env:APPDATA\Mozilla\Firefox\Profiles" -Directory | Where-Object {
                $cfg=Join-Path $_.FullName 'compatibility.ini'
                (Test-Path $cfg) -and ((Get-Content $cfg) -contains "LastPlatformDir=$($App.DefaultDir)")
            })
            if($prof.Count -ne 1){throw 'Expected single Developer profile'}
            $cache=Join-Path "$env:LOCALAPPDATA\Mozilla\Firefox\Profiles" $prof[0].Name
            $entries=@(Get-ChildItem -LiteralPath "$cache\cache2\entries" -File)
            $runs+=@{session=$i;loaded=[int](Get-Content -Raw $done);cacheEntries=$entries.Count;cacheBytes=($entries|Measure-Object Length -Sum).Sum}
            Write-Host ('BROWSER '+($runs[-1]|ConvertTo-Json -Compress))
            $App.Data=@($cache,$prof[0].FullName)
        }
        Write-Result 'browser-usage' $runs
        $sample=$entries|Where-Object Length -gt 440000 | Select-Object -First 1
        if ($sample){
            $bin=[IO.File]::ReadAllBytes($sample.FullName)
            $off=[System.Net.IPAddress]::NetworkToHostOrder([BitConverter]::ToInt32($bin,$bin.Length-4))
            Write-Host "BROWSER format file=$($sample.Name) bytes=$($bin.Length) offset=$off trailer=$([Convert]::ToHexString($bin[($bin.Length-12)..($bin.Length-1)]))"
            if($off -gt 0 -and $off+55 -lt $bin.Length){Write-Host "BROWSER metadata=$([Convert]::ToHexString($bin[$off..($off+55)]))"}
        }
    } finally { if(!$server.HasExited){$server.Kill();$server.WaitForExit()} }
}
