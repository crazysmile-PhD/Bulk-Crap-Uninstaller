# Read-only evidence from the isolated VM. File contents never enter the report.
function Get-FileEvidence([IO.FileInfo]$File) {
    if ($File.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $($File.FullName)" }
    $item = [ordered]@{
        path = $File.FullName
        type = if ($File.Extension) { $File.Extension.ToLowerInvariant() } else { '(none)' }
        bytes = $File.Length
        sha256 = (Get-FileHash -LiteralPath $File.FullName -Algorithm SHA256).Hash
        protected = switch -Regex ($File.FullName) {
            '\.aup3unsaved(?:-.*)?$' { 'recovery'; break }
            '\\Notepad\+\+\\backup\\' { 'backup'; break }
            '\\Documents\\ShareX\\(Backup|Screenshots)\\' { 'documents'; break }
            '\.(aup3?|aup3-wal|aup3-shm)$' { 'project'; break }
            default { $null }
        }
    }
    if (!$item.sha256) { throw "Failed to hash $($File.FullName)" }
    if ($File.Extension -eq '.exe') {
        $item.sameAsSetup = $item.sha256 -eq $App.Sha256
        $item.versionInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($File.FullName) |
            Select-Object CompanyName, ProductName, ProductVersion, FileVersion, FileDescription, OriginalFilename, InternalName
    }
    [pscustomobject]$item
}

function Get-FileTypes($Files) {
    foreach ($group in $Files | Group-Object type) {
        [pscustomobject]@{
            type=$group.Name; files=$group.Count; bytes=[long]($group.Group | Measure-Object bytes -Sum).Sum
        }
    }
}

function Get-InstalledDefaults([string]$Root) {
    # Keep this index in the parent process. Only matched file pairs are published.
    $index = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -File -Force) {
        if ($file.Extension -notin '.xml','.json','.cfg','.ini','.txt') { continue }
        $hash = (Get-FileEvidence $file).sha256
        if (!$index.ContainsKey($hash)) { $index[$hash] = @() }
        $index[$hash] += $file.FullName
    }
    return $index
}

function Compare-FileEvidence($InstalledDefaults) {
    $before = Get-Content -Raw -LiteralPath "$Out\publisher-files.json" | ConvertFrom-Json -NoEnumerate
    $after = Get-Content -Raw -LiteralPath "$Out\final-files.json" | ConvertFrom-Json -NoEnumerate
    $remaining = @{}
    foreach ($file in $after) { $remaining.Add($file.path, $file) }
    $missing = [Collections.Generic.List[object]]::new()
    $changed = [Collections.Generic.List[string]]::new()
    $leftovers = [Collections.Generic.List[object]]::new()
    $pairs = [Collections.Generic.List[object]]::new()
    $protected = @(
        foreach ($file in $before) {
            $current = $remaining[$file.path]
            if (!$current) { $missing.Add($file) }
            elseif ($file.sha256 -ne $current.sha256) { $changed.Add($file.path) }
            $remaining.Remove($file.path)
            $relative = [IO.Path]::GetRelativePath($env:USERPROFILE, $file.path)
            if ($relative.StartsWith('..\')) { $relative = [IO.Path]::GetRelativePath([IO.Path]::GetPathRoot($file.path), $file.path) }
            $matches = @(
                foreach ($source in $InstalledDefaults[$file.sha256]) {
                    if (!$source -or $source -eq $file.path) { continue }
                    $pairs.Add([pscustomobject]@{installed=$source; leftover=$file.path; sha256=$file.sha256})
                    [IO.Path]::GetRelativePath($App.DefaultDir, $source)
                }
            )
            $leftovers.Add([pscustomobject]@{path=$relative; bytes=$file.bytes; removed=(!$current); matches=$matches})
            if ($file.protected) {
                [pscustomobject]@{
                    path=$file.path; kind=$file.protected; bytes=$file.bytes
                    before=$file.sha256; after=$current.sha256; unchanged=$file.sha256 -eq $current.sha256
                }
            }
        }
    )
    $checks = [ordered]@{
        beforeTypes = @(Get-FileTypes $before)
        afterTypes = @(Get-FileTypes $after)
        removedTypes = @(Get-FileTypes $missing)
        removedFiles = $missing.Count
        removedBytes = [long]($missing | Measure-Object bytes -Sum).Sum
        unchangedFiles = $before.Count - $missing.Count - $changed.Count
        changed = $changed.ToArray()
        added = @($remaining.Keys)
        installers = @($before | Where-Object versionInfo)
        protectedFiles = $protected.Count
        protectedUnchanged = @($protected | Where-Object unchanged).Count
        recovery = @($protected | Where-Object kind -eq 'recovery')
        custom = @($protected | Where-Object kind -eq 'custom')
        leftovers = $leftovers.ToArray()
        identicalDefaults = $pairs.ToArray()
    }
    Write-Result 'protected' $protected
    Write-Result 'checks' $checks
    Write-Host ('RESULT checks ' + ($checks | ConvertTo-Json -Compress -Depth 6))
    if ($checks.protectedFiles -ne $checks.protectedUnchanged -or $checks.changed.Count -or $checks.added.Count) {
        throw 'A protected file disappeared, or retained content changed.'
    }
}
