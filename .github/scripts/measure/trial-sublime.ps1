# The x64 Inno Setup installer is pinned to the Microsoft WinGet 4.0.0.421500 manifest.
$spec = @{
    name = 'Sublime Text'
    process = 'sublime_text'
    displayPattern = '^Sublime Text(?: |$)'
    version = '4.0.0.421500'
    url = 'https://download.sublimetext.com/sublime_text_build_4215_x64_setup.exe'
    hash = 'BAFEA3FFC2D151FBBF7269868D7EAAA20D7B884254AD5512C1548B6BEBFA7CDE'
    setupArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-')
    removeArgs = @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART')
    uninstaller = 'unins000.exe'
    locations = @("$env:ProgramFiles\Sublime Text")
    roots = @("$env:APPDATA\Sublime Text", "$env:LOCALAPPDATA\Sublime Text")
    registry = @(
        foreach ($hive in 'HKEY_CURRENT_USER','HKEY_LOCAL_MACHINE') {
            "$hive\Software\Sublime Text"
            "$hive\Software\Sublime HQ\Sublime Text"
            "$hive\Software\Classes\Applications\sublime_text.exe"
            "$hive\Software\Classes\SublimeText"
            "$hive\Software\Classes\SublimeTextProject"
            "$hive\Software\Classes\SublimeTextWorkspace"
            "$hive\Software\Classes\*\shell\Open with Sublime Text"
            "$hive\Software\Classes\Directory\shell\Open with Sublime Text"
        }
    )
}

function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $data = [ordered]@{
        'reading-list.txt' = @(1..140 | ForEach-Object { "Chapter $_ - revise notes and check diagrams" })
        'outline.md' = @(1..60 | ForEach-Object { "## Section $_"; "- Discuss example $_"; "- Collect feedback"; '' })
        'attendance.csv' = @('date,visitors'; 1..180 | ForEach-Object { "$([datetime]::new(2025,1,1).AddDays($_).ToString('yyyy-MM-dd')),$(12+($_*27)%65)" })
        'themes.json' = @('['; (1..45 | ForEach-Object { '{"title":"Theme ' + $_ + '","enabled":true}' }) -join ','; ']')
        'agenda.html' = @('<!doctype html><title>Agenda</title><ol>'; 1..64 | ForEach-Object { "<li>Session $_</li>" }; '</ol>')
    }
    foreach ($entry in $data.GetEnumerator()) {
        [IO.File]::WriteAllLines((Join-Path $documents $entry.Key), [string[]]$entry.Value)
    }
    $sessionFile = "$env:APPDATA\Sublime Text\Local\Session.sublime_session"
    $marker = 'BCU-SUBLIME-UNSAVED-' + [guid]::NewGuid().ToString('N')
    $insertStatus = 'not attempted'
    $reads = @(
        foreach ($name in @($data.Keys) + 'outline.md') {
            $path = Join-Path $documents $name
            $before = (Get-FileHash -LiteralPath $path).Hash
            $start = [Diagnostics.ProcessStartInfo]::new($exe)
            $start.WorkingDirectory = $installDir
            $start.UseShellExecute = $false
            $start.ArgumentList.Add($path)
            [void][Diagnostics.Process]::Start($start)
            $window = $null
            foreach ($tick in 1..80) {
                Start-Sleep -Milliseconds 250
                $window = Get-Process -Name sublime_text -ErrorAction SilentlyContinue |
                    Where-Object { $_.Path -eq $exe -and $_.MainWindowTitle.Contains($name) } |
                    Select-Object -First 1
                if ($window) { break }
            }
            if (!$window) { throw "Editor did not show $name" }
            $title = $window.MainWindowTitle
            Start-Sleep -Seconds 4
            if ($name -eq 'agenda.html') {
                # Use only the editor's own command interface. Never write a session file.
                # The last round reopens the editor to verify persistence across restarts.
                try {
                    $cli = [Diagnostics.ProcessStartInfo]::new((Join-Path $installDir 'subl.exe'))
                    $cli.WorkingDirectory = $installDir
                    $cli.UseShellExecute = $false
                    $cli.ArgumentList.Add('--command')
                    $cli.ArgumentList.Add('insert {"characters":"' + $marker + '"}')
                    $request = [Diagnostics.Process]::Start($cli)
                    $insertStatus = if ($request.WaitForExit(5000)) { "exit $($request.ExitCode)" } else { 'no acknowledgement' }
                    Start-Sleep -Seconds 3
                } catch { $insertStatus = 'command unavailable' }
            }
            if (!$window.CloseMainWindow() -or !$window.WaitForExit(15000)) {
                throw "Editor did not close normally after $name"
            }
            if ((Get-FileHash -LiteralPath $path).Hash -ne $before) { throw "Editor wrote to $name" }
            $state = if (Test-Path -LiteralPath $sessionFile) { [IO.File]::ReadAllText($sessionFile) } else { '' }
            Write-Host "Confirmed $title; marker in session $($state.Contains($marker))"
            [ordered]@{ file=$name; window=$title; inSession=$state.Contains($name); editInSession=$state.Contains($marker) }
        }
    )
    $unsaved = $reads[-2].editInSession -and $reads[-1].editInSession
    if ($unsaved -and [IO.File]::ReadAllText((Join-Path $documents 'agenda.html')).Contains($marker)) {
        throw 'Unsaved marker appears on disk in the user document'
    }
    $sessionSha = if ($unsaved) { (Get-FileHash -LiteralPath $sessionFile).Hash }
    [ordered]@{
        rounds=$reads.Count; documents=$data.Count; seconds=[int]$timer.Elapsed.TotalSeconds
        visible=$true; close='normal'; forcedCount=0; sessions=$reads
        insertStatus=$insertStatus; unsavedVerified=$unsaved; sessionPath=$sessionFile; sessionSha256=$sessionSha
    }
}
