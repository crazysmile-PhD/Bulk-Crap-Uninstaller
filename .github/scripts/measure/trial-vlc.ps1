# SHA-256 from VideoLAN's win64 .exe.sha256 and the matching VideoLAN.VLC WinGet manifest.
$spec = @{
    name='VLC media player'; version='3.0.24'; process='vlc'; displayPattern='^VLC media player(?: |$)'
    url='https://download.videolan.org/pub/videolan/vlc/3.0.24/win64/vlc-3.0.24-win64.exe'
    hash='d711e1e1fe52052748c39080c7dce63f6b7e4c315efedf1774a3f1957b782ff3'
    setupArgs=@('/S'); removeArgs=@('/S'); uninstaller='uninstall.exe'
    locations=@("$env:ProgramFiles\VideoLAN\VLC")
    roots=@("$env:APPDATA\vlc","$env:LOCALAPPDATA\vlc","$env:LOCALAPPDATA\VideoLAN\VLC")
    registry=@('HKEY_CURRENT_USER\Software\VideoLAN\VLC','HKEY_LOCAL_MACHINE\Software\VideoLAN\VLC',
        'HKEY_LOCAL_MACHINE\Software\Clients\Media\VLC','HKEY_LOCAL_MACHINE\Software\Classes\Applications\vlc.exe',
        'HKEY_LOCAL_MACHINE\Software\Classes\VLC.MediaFile','HKEY_CURRENT_USER\Software\Classes\Applications\vlc.exe',
        'HKEY_LOCAL_MACHINE\Software\WOW6432Node\VideoLAN\VLC','HKEY_LOCAL_MACHINE\Software\Classes\VLC.wav',
        'HKEY_LOCAL_MACHINE\Software\Classes\VLC.DVDMovie','HKEY_LOCAL_MACHINE\Software\Classes\VLC.CDAudio',
        'HKEY_LOCAL_MACHINE\Software\Classes\VLC.VCDMovie','HKEY_LOCAL_MACHINE\Software\Classes\VLC.SVCDMovie',
        'HKEY_LOCAL_MACHINE\Software\Classes\VLC.OPENFolder','HKEY_LOCAL_MACHINE\Software\Classes\VLC.Bluray')
}

function New-TrialRecording([string]$Path,[int]$Frequency,[int]$Duration) {
    $rate = 48000
    $oneSecond = [int16[]]::new($rate)
    for ($n=0; $n -lt $rate; $n++) {
        $oneSecond[$n] = [int16](8000 * [Math]::Sin(2 * [Math]::PI * $Frequency * $n / $rate))
    }
    $pcm = [byte[]]::new(2 * $rate)
    [Buffer]::BlockCopy($oneSecond,0,$pcm,0,$pcm.Length)
    $size = $pcm.Length * $Duration
    $writer = [IO.BinaryWriter]::new([IO.File]::Open($Path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write))
    try {
        $writer.Write([Text.Encoding]::ASCII.GetBytes('RIFF'))
        $writer.Write([int](36 + $size))
        $writer.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $writer.Write([int]16)
        $writer.Write([int16]1)
        $writer.Write([int16]1)
        $writer.Write([int]$rate)
        $writer.Write([int](2 * $rate))
        $writer.Write([int16]2)
        $writer.Write([int16]16)
        $writer.Write([Text.Encoding]::ASCII.GetBytes('data'))
        $writer.Write([int]$size)
        for ($s=0; $s -lt $Duration; $s++) { $writer.Write($pcm) }
    } finally { $writer.Dispose() }
}

function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
        !$env:RUNNER_TEMP -or $env:RUNNER_ARCH -ne 'X64' -or $exe -ne "$env:ProgramFiles\VideoLAN\VLC\vlc.exe") {
        throw 'Use the disposable Windows x64 runner with the verified VLC installation.'
    }
    $duration = 7
    $plays = @(
        foreach ($round in 1..5) {
            $track = Join-Path $documents "recording-$round.wav"
            New-TrialRecording $track (220 + 55 * $round) $duration
            # The hosted VM has no physical speakers. VLC sends its decoded
            # samples to a WAV device in RUNNER_TEMP outside the measured roots.
            $sink = Join-Path $env:RUNNER_TEMP "rendered-$round.wav"
            $log = Join-Path $env:RUNNER_TEMP "playback-$round.log"
            if (Test-Path -LiteralPath $sink) { throw 'Duplicate trial output' }
            $start = [Diagnostics.ProcessStartInfo]::new($exe)
            $start.WorkingDirectory = $installDir
            $start.UseShellExecute = $false
            $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
            foreach ($arg in '--intf=qt','--no-qt-privacy-ask','--no-qt-updates-notif','--no-metadata-network-access',
                    '--no-one-instance','--play-and-exit','--aout=afile','--audiofile-wav','--audiofile-format=s16',
                    "--audiofile-file=$sink",'--file-logging',"--logfile=$log",'--verbose=2',$track) {
                $start.ArgumentList.Add($arg)
            }
            $p = [Diagnostics.Process]::Start($start)
            if (!$p.WaitForExit(45000) -or $p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $sink)) {
                if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Tail 25 | Write-Host }
                throw "VLC did not finish recording $round normally"
            }
            $wave = [IO.File]::ReadAllBytes($sink)
            if ($wave.Length -lt 4096 -or [Text.Encoding]::ASCII.GetString($wave,8,4) -ne 'WAVE') {
                throw 'No decoded audio'
            }
            $seconds = ($wave.Length - 44) / [BitConverter]::ToUInt32($wave,28)
            if ($seconds -lt ($duration - 0.5) -or !($wave[128..4095] -gt 0)) {
                throw 'Playback output was truncated or silent'
            }
            Write-Host "VLC session $round rendered $seconds seconds of audio and exited."
            [ordered]@{track=[IO.Path]::GetFileName($track); renderedSeconds=$seconds; decodedBytes=$wave.Length
                renderedSha256=(Get-FileHash -LiteralPath $sink).Hash; exitCode=$p.ExitCode}
        }
    )
    if (@($plays.renderedSha256 | Sort-Object -Unique).Count -ne 5) { throw 'Identical audio outputs' }
    [ordered]@{rounds=$plays.Count; mode='Qt playback to file audio output'; sessions=$plays; close='normal'}
}
