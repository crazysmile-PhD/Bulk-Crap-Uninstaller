# Synthetic samples created after the program exits, before either uninstaller sees them.
function New-PersonalSamples {
    if (!$IsWindows -or $env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or
        !$CustomRun -or $Stage -ne 'Start') { throw 'A dedicated hosted test VM is required.' }
    switch ($env:BCU_APP_ID) {
        'notepadplusplus-custom' {
            $data = "$env:APPDATA\Notepad++"
            foreach ($name in 'stylers.xml','langs.xml','shortcuts.xml','contextMenu.xml','toolbarButtonsConf_example.xml') {
                $file = Join-Path $data $name
                if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Missing $name" }
                [IO.File]::AppendAllText($file, "<!-- Synthetic personal customization -->")
                $file
            }
            [void][IO.Directory]::CreateDirectory("$data\backup")
            [void][IO.Directory]::CreateDirectory("$data\userDefineLangs")
            $draft = "$data\backup\new 1@20261225_120000"
            $language = "$data\userDefineLangs\Personal.udl.xml"
            [IO.File]::WriteAllText($draft, 'Synthetic unsaved document')
            [IO.File]::WriteAllText($language, '<NotepadPlus><UserLang name="Personal" ext="sample" udlVersion="2.1"><Settings/><KeywordLists/><Styles/></UserLang></NotepadPlus>')
            $draft
            $language
        }
        'audacity-custom' {
            $data = "$env:APPDATA\audacity"
            foreach ($name in 'pluginsettings.cfg','pluginregistry.cfg') {
                $file = Join-Path $data $name
                [IO.File]::AppendAllText($file, [Environment]::NewLine + '[personal]' + [Environment]::NewLine + 'enabled=0')
                $file
            }
            Add-HistorySample "$data\audiocom_sync.db"
        }
        'sharex-custom' {
            $data = "$env:USERPROFILE\Documents\ShareX"
            $settings = "$data\ApplicationConfig.json"
            $backup = "$data\Backup\ApplicationConfig.json"
            $uploaders = "$data\UploadersConfig.json"
            $image = "$data\Screenshots\Personal.png"
            [void][IO.Directory]::CreateDirectory("$data\Backup")
            [void][IO.Directory]::CreateDirectory("$data\Screenshots")
            $prefs = Get-Content -Raw -LiteralPath $settings | ConvertFrom-Json -AsHashtable
            $prefs['ShowTrayIcon'] = !$prefs['ShowTrayIcon']
            ConvertTo-Json -InputObject $prefs -Depth 100 | Set-Content -LiteralPath $settings -Encoding utf8
            Copy-Item -LiteralPath $settings -Destination $backup -Force
            $config = Get-Content -Raw -LiteralPath $uploaders | ConvertFrom-Json -AsHashtable
            $config['CustomUploadersList'] = @(@{
                Name='Synthetic uploader'; RequestURL='https://example.invalid/'
                Headers=@{'X-Test-Marker'='synthetic-nonsecret'}
            })
            ConvertTo-Json -InputObject $config -Depth 100 | Set-Content -LiteralPath $uploaders -Encoding utf8
            # A one-pixel PNG, with no desktop content.
            [IO.File]::WriteAllBytes($image,[Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII='))
            $settings
            $backup
            $uploaders
            $image
            Add-HistorySample "$data\History.db"
            $log = "$data\Logs\ShareX-Log-2024-05.txt"
            [IO.File]::WriteAllText($log, 'Personal note deliberately saved under a plausible log name')
            $log
        }
    }
}

function Add-HistorySample([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { throw 'Expected database missing' }
    python -c "import sqlite3,sys; c=sqlite3.connect(sys.argv[1]); c.execute('CREATE TABLE personal (note TEXT)'); c.execute('INSERT INTO personal VALUES (?)',('synthetic record',)); c.commit(); c.close()" $Path
    if ($LASTEXITCODE -ne 0) { throw 'Synthetic record failed' }
    $Path
}
