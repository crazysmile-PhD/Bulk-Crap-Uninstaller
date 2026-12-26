# Verify disposable profile samples without exporting file contents.
param([Parameter(Mandatory)][ValidateSet('Seed','Vendor','Original','New')][string]$Stage)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
    !$env:RUNNER_TEMP -or !$env:GITHUB_WORKSPACE -or $env:RUNNER_ARCH -ne 'X64') {
    throw 'Use a disposable GitHub-hosted Windows x64 runner.'
}
$out = Join-Path $env:GITHUB_WORKSPACE measurements
$app = Get-Content -LiteralPath "$out\app.json" -Raw | ConvertFrom-Json
$base = $app.roots[0]
if ($env:BCU_APP_ID -notin 'joplin','ferdium','marktext','insomnia','winmerge' -or
    $base -ne (Join-Path $env:APPDATA $env:BCU_APP_ID)) { throw 'Unexpected application profile' }

function Get-Measurement([string]$Path) {
    $file = Get-Item -LiteralPath $Path -Force
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $Path" }
    # Allow existing handles while reading. A second digest must agree for every
    # file which was busy, and inventories must still match across all stages.
    try { $digest=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256 -ErrorAction Stop).Hash }
    catch [IO.IOException] {
        $digests = foreach ($i in 1..2) {
            Start-Sleep -Milliseconds 400
            $stream = [IO.File]::Open($file.FullName,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
            try { [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)) }
            finally { $stream.Dispose() }
        }
        if ($digests[0] -ne $digests[1]) { throw 'File changed during measurement' }
        $digest=$digests[0]
    }
    [pscustomobject]@{ path=$file.FullName; bytes=$file.Length; sha256=$digest }
}
function Assert-PlainPath([string]$Path) {
    while ($Path) {
        if ((Test-Path -LiteralPath $Path) -and
            ((Get-Item -LiteralPath $Path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected link $Path"
        }
        $Path = [IO.Path]::GetDirectoryName($Path)
    }
}
if ($Stage -eq 'Seed') {
    $samples = [ordered]@{
        'field-notes.md' = '# A hand-written note saved in the application folder.'
        'Backups\unsaved-draft.txt' = 'Text from a simulated unfinished document.'
        'Code Cache\js\0123456789abcdef_0' = 'This has a Chromium cache filename but contains a personal note. It should survive cleanup.'
    }
    $markers = @(
        foreach ($sample in $samples.GetEnumerator()) {
            $path = Join-Path $base $sample.Key
            Assert-PlainPath $path
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))
            $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes($sample.Value)
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
            Get-Measurement $path
        }
    )
    ConvertTo-Json -InputObject $markers -Depth 4 | Set-Content -Encoding UTF8 -LiteralPath "$out\markers.json"
    Write-Host "Added $($markers.Count) private profile samples."
    return
}

$known = @{}
$files = @(
    foreach ($root in $app.roots) {
        if (![IO.Path]::IsPathFullyQualified($root)) { throw 'Missing absolute measurement root' }
        $directory = [IO.Path]::GetFullPath($root)
        if (!$directory.StartsWith("$env:USERPROFILE\",[StringComparison]::OrdinalIgnoreCase) -and
            !$directory.StartsWith("$env:ProgramFiles\",[StringComparison]::OrdinalIgnoreCase)) {
            throw "Out-of-bounds root $directory"
        }
        if (!(Test-Path -LiteralPath $directory -PathType Container)) { continue }
        Assert-PlainPath $directory
        foreach ($entry in Get-ChildItem -LiteralPath $directory -Force -Recurse) {
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $($entry.FullName)" }
            if ($entry.PSIsContainer -or $known.ContainsKey($entry.FullName)) { continue }
            $row = Get-Measurement $entry.FullName
            $known[$row.path] = $row
            $row
        }
    }
)
$target = Join-Path $out ($Stage.ToLowerInvariant() + '-files.json')
ConvertTo-Json -InputObject $files -Depth 4 | Set-Content -Encoding UTF8 -LiteralPath $target
$markers = Get-Content -LiteralPath "$out\markers.json" -Raw | ConvertFrom-Json -NoEnumerate
if ($markers.Count -ne 3) { throw 'Missing private samples.' }
foreach ($marker in $markers) {
    if (!$known.ContainsKey($marker.path) -or $known[$marker.path].sha256 -ne $marker.sha256) {
        throw "$Stage changed or removed a private profile sample $($marker.path)"
    }
}
Write-Host "$Stage inventory: $($files.Count) files, $($markers.Count) samples unchanged."
