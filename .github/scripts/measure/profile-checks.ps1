# These fixtures are added after the last normal exit on the disposable runner.
# Only private files are emitted to markers.json. Configuration is measured separately.
function New-PrivateSample([string]$Path, [string]$Content) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    if (Test-Path -LiteralPath $Path) { throw "Sample path already occupied: $Path" }
    [IO.File]::WriteAllText($Path, $Content)
    $Path
}

# Inspect key names in known fixture files without logging any setting values.
function Write-ProfileSchema([string]$Base) {
    $names = switch ($ProfileId) {
        'obsidian' { 'obsidian.json','Preferences' }
        'drawio' { 'config.json','Preferences' }
        'vscode' {
            'Preferences'
            'CachedProfilesData\__default__profile__\extensions.builtin.cache'
            'CachedProfilesData\__default__profile__\extensions.builtin.en.cache'
            'CachedProfilesData\__default__profile__\extensions.user.en.cache'
        }
    }
    $schema = foreach ($name in $names) {
        $path = Join-Path $Base $name
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { continue }
        $file = Get-Item -LiteralPath $path
        if ($file.Length -gt 8MB -or $file.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
        try {
            $obj = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json -AsHashtable -NoEnumerate -ErrorAction Stop
            if ($obj -is [array]) { $obj = $obj[0] }
            if ($obj -isnot [Collections.IDictionary]) { continue }
            $keys = foreach ($key in $obj.psbase.Keys | Select-Object -First 24) {
                $child = $obj[$key]
                if ($child -is [array]) { $child = $child[0] }
                $subkeys = if ($child -is [Collections.IDictionary]) {
                    $child.psbase.Keys | Select-Object -First 12 | ForEach-Object { $_.Substring(0,[math]::Min(64,$_.Length)) }
                }
                [pscustomobject]@{ key=$key.Substring(0,[math]::Min(64,$key.Length)); children=@($subkeys | Where-Object { $_ }) }
            }
            [pscustomobject]@{ file=$name; keys=@($keys) }
        } catch { Write-Host "No JSON schema for $name" }
    }
    if ($schema) {
        Write-Result 'profile-schema' @($schema)
        Write-Host ('PROFILE SCHEMA ' + (ConvertTo-Json -InputObject @($schema) -Compress -Depth 6))
    }
}

function New-ProfileSamples {
    if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$Repeated) { throw 'Expected disposable runner.' }
    $data = $App.Data[0]
    Write-ProfileSchema $data
    New-PrivateSample "$data\Backups\unsaved-draft.txt" 'Synthetic unsaved work'
    New-PrivateSample "$data\personal-notes.md" 'A personal note in an application profile'
    switch ($ProfileId) {
        'obsidian' {
            New-PrivateSample "$data\snapshots\fieldwork-draft.md" '# Unpublished field notes'
        }
        'drawio' {
            New-PrivateSample "$data\Session Storage\unsaved.drawio" '<mxfile><diagram name="Draft"><mxGraphModel><root><mxCell id="0"/><mxCell id="1" parent="0"/></root></mxGraphModel></diagram></mxfile>'
        }
        'firefoxdev' {
            $roaming = $App.Data[1]
            New-PrivateSample "$roaming\sessionstore-backups\unsent-form.txt" 'Unsubmitted private message'
            New-PrivateSample "$roaming\chrome\userChrome.css" '#urlbar { font-size: 16px; }'
        }
        'vscode' {
            $settings = "$data\User\settings.json"
            if (!(Test-Path -LiteralPath $settings)) {
                [IO.File]::WriteAllText($settings,'{"editor.fontSize":17,"editor.tabSize":3,"workbench.startupEditor":"none"}')
                Write-Host 'Created test editor preferences in User\settings.json'
            }
            New-PrivateSample "$data\User\History\experiment\untitled.js" 'const unfinished = () => 12;'
            $extensions = "$($App.Data[1])\extensions"
            $records = Get-Content -Raw -LiteralPath "$extensions\extensions.json" | ConvertFrom-Json -NoEnumerate
            $first = $records[0]
            Write-Host ('EXTENSION SCHEMA ' + (@{
                id=$first.identifier.id; relativeLocation=$first.relativeLocation
                metadataKeys=@($first.metadata.PSObject.Properties.Name)
            } | ConvertTo-Json -Compress))
            $eslint = @(Get-ChildItem -LiteralPath $extensions -Directory -Filter 'dbaeumer.vscode-eslint-*')
            if ($eslint.Count -ne 1 -or $eslint[0].Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Expected a single installed ESLint extension directory.'
            }
            New-PrivateSample "$($eslint[0].FullName)\personal-notes.md" 'My ESLint rule ideas'
            # Edit a small, non-executable package file only after all launches and upgrades.
            $readme = Get-Item -LiteralPath "$($eslint[0].FullName)\readme.md"
            if ($readme.Length -gt 1MB -or $readme.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'Unexpected ESLint readme.'
            }
            [IO.File]::AppendAllText($readme.FullName, [Environment]::NewLine + 'My handwritten rule notes')
            $readme.FullName
        }
    }
}

function Write-ProfileEvidence($Before, $Remaining) {
    $base = if ($ProfileId -eq 'firefoxdev') { $App.Data[1] } else { $App.Data[0] }
    $names = switch ($ProfileId) {
        'obsidian' { 'obsidian.json','Preferences','obsidian.log' }
        'drawio' { 'config.json','Preferences','Local State' }
        'firefoxdev' { 'prefs.js','places.sqlite','sessionstore.jsonlz4','key4.db','tabnotes.sqlite' }
        'vscode' { 'User\settings.json','Preferences','User\globalStorage\state.vscdb' }
    }
    $paths = @($names | ForEach-Object { Join-Path $base $_ })
    if ($ProfileId -eq 'vscode') {
        $prefix = "$($App.Data[1])\extensions\"
        $paths += $prefix + 'extensions.json'
    }
    $extensions = [ordered]@{ files=0; bytes=0L; removedFiles=0; removedBytes=0L }
    $controls = @(
        foreach ($file in $Before) {
            $current = $Remaining[$file.path]
            if ($file.path -in $paths) {
                [pscustomobject]@{
                    path=$file.path; bytes=$file.bytes; removed=(!$current)
                    unchanged=($current.sha256 -eq $file.sha256)
                }
            } elseif ($ProfileId -eq 'vscode' -and !$file.protected -and
                      $file.path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)) {
                $extensions.files++
                $extensions.bytes += $file.bytes
                if (!$current) { $extensions.removedFiles++; $extensions.removedBytes += $file.bytes }
            }
        }
    )
    $samples = @($Before | Where-Object protected -eq 'custom')
    $privateBytes = [long]($samples | Measure-Object bytes -Sum).Sum
    $report = [ordered]@{ controls=$controls; privateSamples=$samples.Count; privateBytes=$privateBytes }
    if ($ProfileId -eq 'vscode') { $report.extensionFilesExcludingRegistryAndSamples = $extensions }
    Write-Result 'profile-evidence' $report
    Write-Host ('RESULT profile ' + ($report | ConvertTo-Json -Compress -Depth 5))
}
