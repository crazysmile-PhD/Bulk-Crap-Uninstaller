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

function Get-EvidenceGroup($Path, $Roots, $Groups) {
    $name = '(shortcuts)'
    foreach ($root in $Roots) {
        if (!$Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { continue }
        $parts = $Path.Substring($root.Length).Split('\')
        $name = [IO.Path]::GetRelativePath($env:USERPROFILE, $root.TrimEnd('\'))
        if ($name.StartsWith('..\')) { $name = [IO.Path]::GetRelativePath([IO.Path]::GetPathRoot($root), $root.TrimEnd('\')) }
        for ($i=0; $i -lt [math]::Min(3, $parts.Length - 1); $i++) { $name += '\' + $parts[$i] }
        break
    }
    if (!$Groups.ContainsKey($name)) {
        $Groups[$name] = [pscustomobject]@{
            path=$name; beforeFiles=0; beforeBytes=0L; removedFiles=0; removedBytes=0L
            remainingFiles=0; remainingBytes=0L; unchangedFiles=0; changedFiles=0; addedFiles=0
        }
    }
    $Groups[$name]
}

function Compare-FileEvidence($InstalledDefaults) {
    $before = Get-Content -Raw -LiteralPath "$Out\publisher-files.json" | ConvertFrom-Json -NoEnumerate
    $after = Get-Content -Raw -LiteralPath "$Out\final-files.json" | ConvertFrom-Json -NoEnumerate
    $remaining = @{}
    foreach ($file in $after) { $remaining.Add($file.path, $file) }
    if ($Repeated) { Write-ProfileEvidence $before $remaining }
    $missing = [Collections.Generic.List[object]]::new()
    $changed = [Collections.Generic.List[string]]::new()
    $leftovers = [Collections.Generic.List[object]]::new()
    $pairs = [Collections.Generic.List[object]]::new()
    $plan = Get-Content -Raw -LiteralPath "$Out\allow.json" | ConvertFrom-Json
    $roots = @($plan.folders | ForEach-Object { $_.TrimEnd('\') + '\' } | Sort-Object Length -Descending)
    $groups = @{}
    $groupFiles = @{}
    $protected = @(
        foreach ($file in $before) {
            $current = $remaining[$file.path]
            $group = Get-EvidenceGroup $file.path $roots $groups
            $group.beforeFiles++
            $group.beforeBytes += $file.bytes
            if (!$current) {
                $missing.Add($file)
                $group.removedFiles++
                $group.removedBytes += $file.bytes
            } else {
                $group.remainingFiles++
                $group.remainingBytes += $current.bytes
                if ($file.sha256 -ne $current.sha256) {
                    $changed.Add($file.path)
                    $group.changedFiles++
                } else { $group.unchangedFiles++ }
            }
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
            $entry = [pscustomobject]@{
                path=$relative; bytes=$file.bytes; removed=(!$current); matches=$matches
                unchanged=($file.sha256 -eq $current.sha256)
            }
            $leftovers.Add($entry)
            if (!$groupFiles.ContainsKey($group.path)) { $groupFiles[$group.path] = [Collections.Generic.List[object]]::new() }
            $groupFiles[$group.path].Add($entry)
            if ($file.protected) {
                [pscustomobject]@{
                    path=$file.path; kind=$file.protected; bytes=$file.bytes
                    before=$file.sha256; after=$current.sha256; unchanged=$file.sha256 -eq $current.sha256
                }
            }
        }
    )
    foreach ($file in $remaining.Values) {
        $group = Get-EvidenceGroup $file.path $roots $groups
        $group.addedFiles++
        $group.remainingFiles++
        $group.remainingBytes += $file.bytes
    }
    $orderedGroups = @($groups.Values | Sort-Object beforeBytes -Descending)
    $largest = @(
        foreach ($group in $orderedGroups) {
            [pscustomobject]@{
                path=$group.path
                files=@($groupFiles[$group.path] | Sort-Object bytes -Descending | Select-Object -First 8)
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
        groups = $orderedGroups
    }
    Write-Result 'protected' $protected
    Write-Result 'checks' $checks
    Write-Result 'top-files' $largest
    $probe = Get-Content -Raw -LiteralPath "$Out\probe-summary.json" | ConvertFrom-Json
    $publisher = Get-Content -Raw -LiteralPath "$Out\publisher.json" | ConvertFrom-Json
    $final = Get-Content -Raw -LiteralPath "$Out\final.json" | ConvertFrom-Json
    $totals = [ordered]@{
        beforeFiles=$before.Count; beforeBytes=$publisher.bytes; beforeDirs=$publisher.dirs; beforeRegistry=$publisher.registry
        afterFiles=$after.Count; afterBytes=$final.bytes; afterDirs=$final.dirs; afterRegistry=$final.registry
        removedFiles=$checks.removedFiles; removedBytes=$checks.removedBytes; unchangedFiles=$checks.unchangedFiles
        changedFiles=$changed.Count; addedFiles=$remaining.Count
        automatic=$probe.deep.automatic; selected=$probe.deep.selected; removed=$probe.deep.removed
        warnings=$probe.startupWarningCount + $probe.targeted.warningCount + $probe.deep.warningCount + $probe.final.warningCount
        errors=$probe.targeted.errors + $probe.deep.errors + $probe.final.errors
        protectedFiles=$protected.Count; protectedUnchanged=$checks.protectedUnchanged
        markers=$checks.custom.Count; markersUnchanged=@($checks.custom | Where-Object unchanged).Count
    }
    Write-Result 'totals' $totals
    Write-Host ('RESULT totals ' + ($totals | ConvertTo-Json -Compress))
    $summary = [ordered]@{
        groupCount=$orderedGroups.Count
        groups=@($orderedGroups | Select-Object -First 8)
        custom=@($checks.custom | Select-Object -First 4)
        removedFiles=$checks.removedFiles; removedBytes=$checks.removedBytes
        protectedFiles=$checks.protectedFiles; protectedUnchanged=$checks.protectedUnchanged
    }
    Write-Host ('RESULT checks ' + ($summary | ConvertTo-Json -Compress -Depth 6))
    if ($checks.protectedFiles -ne $checks.protectedUnchanged -or $checks.changed.Count -or $checks.added.Count) {
        throw 'A protected file disappeared, or retained content changed.'
    }
}
