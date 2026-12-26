# SumatraPDF x64. Digest from the Microsoft WinGet 3.6.1 installer manifest.
# Machine scope keeps the removable application separate from the local profile.
$spec = @{
    name = 'SumatraPDF'
    process = 'SumatraPDF'
    displayPattern = '^SumatraPDF(?: |$)'
    version = '3.6.1'
    url = 'https://www.sumatrapdfreader.org/dl/rel/3.6.1/SumatraPDF-3.6.1-64-install.exe'
    hash = '1EEE71CCCD2EA6E94D5BCEA54EE2F759844DA3E1A0EE2F6045035B1D17B94381'
    setupArgs = @('-install','-all-users','-silent')
    removeArgs = @('-uninstall','-all-users','-silent')
    uninstaller = 'SumatraPDF.exe'
    locations = @("$env:ProgramFiles\SumatraPDF")
    roots = @("$env:LOCALAPPDATA\SumatraPDF", "$env:APPDATA\SumatraPDF")
    registry = @(
        foreach ($hive in 'HKEY_CURRENT_USER','HKEY_LOCAL_MACHINE') {
            "$hive\Software\SumatraPDF"
            "$hive\Software\Classes\Applications\SumatraPDF.exe"
            foreach ($ext in 'pdf','xps','oxps','cbz','cbr','cb7','cbt','djvu','chm','mobi','epub','azw','azw3','azw4',
                    'fb2','fb2z','prc','tif','tiff','jp2','png','jpg','jpeg','tga','gif','avif','heic','heif','jfif','webp') {
                "$hive\Software\Classes\SumatraPDF.$ext"
            }
        }
    )
}

# Build small, distinct four-page reports with a real page tree and xref.
function New-ReadingDocument([int]$Number, [string]$Path) {
    $objects = @(
        '<< /Type /Catalog /Pages 2 0 R >>'
        '<< /Type /Pages /Count 4 /Kids [4 0 R 6 0 R 8 0 R 10 0 R] >>'
        '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>'
        foreach ($page in 1..4) {
            $contentId = 3 + 2 * $page
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> >> /Contents $contentId 0 R >>"
            $lines = @(
                "BT /F1 22 Tf 54 720 Td (Workshop $Number - Attendance report) Tj"
                "/F1 14 Tf 0 -32 Td (Page $page of 4) Tj"
                foreach ($row in 1..18) {
                    $day = ($page - 1) * 18 + $row
                    $people = 8 + (($Number * 21 + $day * 13) % 31)
                    "0 -30 Td (Day $day - $people visitors) Tj"
                }
                'ET'
            )
            $stream = [string]::Join([char]10, [string[]]$lines)
            ('<< /Length {0} >>' -f $stream.Length) + [char]10 + 'stream' + [char]10 + $stream + [char]10 + 'endstream'
        }
    )
    $pdf = [Text.StringBuilder]::new()
    [void]$pdf.AppendLine('%PDF-1.4')
    $offsets = foreach ($idx in 1..$objects.Count) {
        $pdf.Length
        [void]$pdf.AppendLine("$idx 0 obj").AppendLine($objects[$idx-1]).AppendLine('endobj')
    }
    $start = $pdf.Length
    $count = $objects.Count + 1
    [void]$pdf.AppendLine('xref').AppendLine("0 $count").AppendLine('0000000000 65535 f')
    foreach ($offset in $offsets) {
        [void]$pdf.AppendLine(('{0:D10} 00000 n' -f $offset))
    }
    [void]$pdf.AppendLine('trailer').AppendLine("<< /Size $count /Root 1 0 R >>").AppendLine('startxref').AppendLine("$start").AppendLine('%%EOF')
    [IO.File]::WriteAllText($Path, $pdf.ToString(), [Text.Encoding]::ASCII)
}

function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    Add-Type -Path "$PSScriptRoot\UninstallDialog.cs"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $reports = foreach ($i in 1..6) {
        $path = Join-Path $documents "workshop-$i.pdf"
        New-ReadingDocument $i $path
        $path
    }
    $settings = "$env:LOCALAPPDATA\SumatraPDF\SumatraPDF-settings.txt"
    $round = 0
    $reads = @(
        foreach ($document in 1,2,3,4,5,6,1,3) {
            $file = $reports[$document-1]
            $page = 1 + ($round % 4)
            $round++
            $name = [IO.Path]::GetFileName($file)
            $start = [Diagnostics.ProcessStartInfo]::new($exe)
            $start.UseShellExecute = $false
            $start.WorkingDirectory = $installDir
            foreach ($arg in '-page',"$page",'-zoom','120',$file) { $start.ArgumentList.Add($arg) }
            $p = [Diagnostics.Process]::Start($start)
            # The tabbed viewer can leave MainWindowTitle blank. Verify the
            # real viewer window and the saved reading history independently.
            $view=$null
            foreach ($tick in 1..48) {
                Start-Sleep -Milliseconds 250
                if ($p.HasExited) { throw "Viewer quit before loading $name" }
                $view=[UninstallDialog]::Visible([int[]]@($p.Id)) | Where-Object TopLevel | Select-Object -First 1
                if ($view -and (Test-Path -LiteralPath $settings) -and [IO.File]::ReadAllText($settings).Contains($name)) { break }
            }
            if (!$view) { throw "No reader window for $name" }
            $title = $view.Class+' '+$view.Text
            Start-Sleep -Seconds 3
            if (![UninstallDialog]::Close($view) -or !$p.WaitForExit(12000) -or $p.ExitCode -ne 0) {
                throw "Viewer did not exit normally after reading $name"
            }
            $history = [IO.File]::ReadAllText($settings)
            if (!$history.Contains($name)) { throw "Reading history missing $name" }
            Write-Host "Session $round confirmed $title and reading history"
            [ordered]@{ file=$name; requestedPage=$page; window=$title; history=$true; settingsBytes=(Get-Item -LiteralPath $settings).Length }
        }
    )
    [ordered]@{
        rounds=$reads.Count; documents=$reports.Count; seconds=[int]$timer.Elapsed.TotalSeconds
        visible=$true; close='normal'; forcedCount=0; sessions=$reads
    }
}
