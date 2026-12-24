param([Parameter(Mandatory)][string] $Published, [ref] $Inventory)
$ErrorActionPreference = 'Stop'

# Never write the runner's inventory, command lines or diagnostics to a log or artifact.
# A private copy also keeps lock files and local notes out of the release directory.
$root = [IO.Directory]::CreateTempSubdirectory('bcu-list-').FullName
try {
    Copy-Item -Path (Join-Path $Published '*') -Destination $root -Recurse
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $root 'BCU-console.exe'))
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    foreach ($arg in 'list', '/U', '/V', '/F=json') { $start.ArgumentList.Add($arg) }

    $watch = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $process.WaitForExit()
        $json = $stdout.GetAwaiter().GetResult()
        $diagnostics = $stderr.GetAwaiter().GetResult()
        $watch.Stop()
        if ($process.ExitCode -ne 0) { throw "Inventory exited with code $($process.ExitCode)." }
    } finally { $process.Dispose() }

    foreach ($line in $diagnostics -split '\r?\n') {
        if ($line -cmatch '^BCU (stage \d+ of \d+ at \d+\.\d ms|rule [A-Za-z0-9]+ \d+ calls \d+\.\d worker-ms)$') {
            Write-Host $line
        }
    }
    # Only the console's own control messages belong on stderr. Count discovery errors by type.
    $issues = [regex]::Matches($diagnostics, '(?m)^[\w.]+Exception(?=[:\r\n ])')
    if ($issues.Count) {
        $types = ($issues.Value | Sort-Object -Unique) -join ', '
        throw "Inventory reported $($issues.Count) provider errors ($types)."
    }
    try { $apps = ConvertFrom-Json -InputObject $json -NoEnumerate -AsHashtable }
    catch { throw 'The published inventory did not produce a JSON document.' }
    if ($apps -isnot [array] -or $apps.Count -lt 1) { throw 'Empty or invalid application inventory.' }
    $registered = 0
    foreach ($app in $apps) {
        if (!$app.ContainsKey('DisplayName') -or !$app.ContainsKey('UninstallerKind') -or !$app.ContainsKey('IsRegistered')) {
            throw 'An application record is missing a required field.'
        }
        if ($app.IsRegistered) { $registered++ }
    }
    if ($registered -lt 1) { throw 'The published inventory did not include any registered applications.' }
    if ($PSBoundParameters.ContainsKey('Inventory')) { $Inventory.Value = $apps }
    Write-Host "Published inventory: $($apps.Count) records, $registered registered, $($watch.ElapsedMilliseconds)ms from launch through JSON output."
} finally {
    [IO.Directory]::Delete($root, $true)
}
