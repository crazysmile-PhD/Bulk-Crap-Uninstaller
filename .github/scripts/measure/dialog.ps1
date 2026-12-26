function Invoke-RegisteredDialog([string]$Exe, [string]$Command) {
    if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Isolated VM required' }
    $argsText = switch ($env:BCU_APP_ID) {
        'obsidian' { '/currentuser' }
        'drawio' { '/allusers' }
        'sumatrapdf' { '-uninstall -all-users' }
        default { '' }
    }
    if ($Command -eq ('"' + $Exe + '"') -or $Command -eq $Exe) { $argsText = '' }
    elseif ($Command -ne ('"' + $Exe + '" ' + $argsText).Trim()) { throw "Unexpected registered uninstall command $Command" }
    Add-Type -Path "$PSScriptRoot\UninstallDialog.cs"
    $info = [Diagnostics.ProcessStartInfo]::new($Exe, $argsText)
    $info.UseShellExecute = $false
    $info.WorkingDirectory = Split-Path -Parent $Exe
    $existing = @(Get-Process | ForEach-Object Id)
    $owner = [Diagnostics.Process]::Start($info)
    $family = [Collections.Generic.HashSet[int]]::new()
    [void]$family.Add($owner.Id)
    $trace = [ordered]@{ command=$Command; actions=@() }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $previous = ''
    $lastClick = ''
    $empty = 0
    while ($timer.Elapsed.TotalSeconds -lt 75) {
        if (!$trace.actions.Count -and $env:BCU_APP_ID -eq 'firefoxdev') {
            Start-Sleep -Milliseconds 100
        } else { Start-Sleep -Milliseconds 700 }
        # NSIS, Inno Setup and Sumatra may copy themselves to TEMP and launch a child.
        $tasks = @(Get-CimInstance Win32_Process -Property ProcessId,ParentProcessId)
        do {
            $size = $family.Count
            foreach ($task in $tasks) {
                if ($family.Contains($task.ParentProcessId)) { [void]$family.Add($task.ProcessId) }
            }
        } while ($size -ne $family.Count)
        if ($env:BCU_APP_ID -eq 'firefoxdev') {
            # The helper can exit before a process snapshot sees the transient parent.
            # On this isolated worker reattach only the newly started, visible uninstall wizard.
            foreach ($task in Get-Process | Where-Object {
                $_.Id -notin $existing -and !$family.Contains($_.Id) -and
                $_.MainWindowTitle -eq 'Firefox Developer Edition Uninstall'
            }) {
                $bin = [UninstallDialog]::FullPath($task.Path)
                $temp = [UninstallDialog]::FullPath("$env:LOCALAPPDATA\Temp")
                $workerTemp = [UninstallDialog]::FullPath([IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath()))
                $allowed = $bin -and $bin -match '\\~nsu\w+\.tmp\\Un_\w+\.exe$' -and
                    [IO.Path]::GetDirectoryName([IO.Path]::GetDirectoryName($bin)) -in @($temp,$workerTemp)
                if (!$bin -or ($bin -ne $Exe -and !$allowed)) {
                    Write-Host "Unmatched wizard path: $bin"
                    continue
                }
                Write-Host "Observed Firefox wizard after parent handoff: $bin"
                [void]$family.Add($task.Id)
            }
        }
        $live = @($tasks | Where-Object { $family.Contains($_.ProcessId) } | ForEach-Object ProcessId)
        if (!$live.Count) {
            if (!$trace.actions.Count -and $env:BCU_APP_ID -eq 'firefoxdev' -and $timer.Elapsed.TotalSeconds -lt 20) {continue}
            if (++$empty -ge 2) { break }
            continue
        }
        $empty = 0
        $views = @([UninstallDialog]::Visible([int[]]$live))
        $traceText = ($views | Where-Object { $_.Text } | ForEach-Object { ($_.Class + '=' + $_.Text) -replace '\s+',' ' }) -join ' | '
        if ($traceText -and $previous -ne $traceText) { Write-Host "WINDOW $traceText"; $previous=$traceText }
        $choices = @($views | Where-Object { $_.Button -and $_.Enabled })
        $positive = @($choices | Where-Object {
            ($_.Text.Replace('&','').Trim() -match '^(Next\s*>?|Uninstall( SumatraPDF)?|Finish|Close|OK)$') -or
            ($_.Text.Replace('&','').Trim() -eq 'Yes' -and $traceText -match 'uninstall|remove|keep your custom settings')
        })
        if ($positive.Count -ne 1) { continue }
        $button = $positive[0]
        $token = "$($button.Handle) $($button.Text) $traceText"
        if ($token -eq $lastClick) { continue }
        if (![UninstallDialog]::Click($button)) { continue }
        $lastClick = $token
        $step = [ordered]@{ selected=$button.Text; default=$button.Default; choices=@($choices | ForEach-Object Text); prompt=$traceText }
        $trace.actions += $step
        Write-Host "CLICK $($button.Text)"
        Write-Result 'dialog' $trace
    }
    if (!$trace.actions.Count -or $empty -lt 2) { throw 'Uninstaller dialog not completed' }
    Write-Host ('DIALOG ' + ($trace | ConvertTo-Json -Compress -Depth 6))
    if (!$owner.HasExited -or $owner.ExitCode -notin 0,3010) { throw 'Interactive uninstall failed' }
}
