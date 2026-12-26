# Digest pinned in microsoft/winget-pkgs, manifests/k/KDE/Krita/5.3.5.0/KDE.Krita.installer.yaml.
$spec = @{
    name = 'Krita'
    version = '5.3.5.0'
    url = 'https://download.kde.org/stable/krita/5.3.5/krita-x64-5.3.5-setup.exe'
    hash = 'c21930c3d409519a873d3de9793068df954c21a4209c3ac42ef7732f82beaf27'
    process = 'bin\krita'
    displayPattern = '^Krita \(x64\)(?: |$)'
    setupArgs = @('/S')
    removeArgs = @('/S')
    uninstaller = 'uninstall.exe'
    locations = @("$env:ProgramFiles\Krita (x64)")
    roots = @("$env:APPDATA\krita", "$env:LOCALAPPDATA\krita", "$env:LOCALAPPDATA\KDE\krita")
    singleFiles = @(
        "$env:LOCALAPPDATA\kritarc", "$env:LOCALAPPDATA\kritadisplayrc",
        "$env:LOCALAPPDATA\kritashortcutsrc", "$env:LOCALAPPDATA\krita.log",
        "$env:LOCALAPPDATA\krita-sysinfo.log", "$env:LOCALAPPDATA\kritaopenglrc"
    )
    registry = @(
        'HKEY_CURRENT_USER\Software\Krita', 'HKEY_LOCAL_MACHINE\Software\Krita',
        'HKEY_LOCAL_MACHINE\Software\Classes\Applications\krita.exe',
        'HKEY_CURRENT_USER\Software\Classes\Applications\krita.exe',
        'HKEY_LOCAL_MACHINE\Software\Classes\Krita.Document',
        'HKEY_LOCAL_MACHINE\Software\Classes\Krita.Image'
    )
}

function Invoke-UsageTrial([string]$exe,[string]$installDir,[string]$documents) {
    if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $env:GITHUB_ACTIONS -ne 'true' -or
        $exe -ne "$env:ProgramFiles\Krita (x64)\bin\krita.exe") { throw 'Unexpected trial environment' }
    Add-Type -AssemblyName System.Drawing

    # Use two independent Krita batch sessions per drawing. A successful exit by
    # itself is insufficient, so inspect the project and decode the final export.
    function Invoke-KritaExport([string]$Source,[string]$Destination) {
        if (Test-Path -LiteralPath $Destination) { throw 'Unexpected pre-existing output' }
        $start = [Diagnostics.ProcessStartInfo]::new($exe)
        $start.WorkingDirectory = [IO.Path]::GetDirectoryName($exe)
        $start.UseShellExecute = $false
        $start.CreateNoWindow = $true
        foreach ($arg in $Source,'--export','--export-filename',$Destination) { $start.ArgumentList.Add($arg) }
        $p = [Diagnostics.Process]::Start($start)
        if (!$p.WaitForExit(90000)) { throw "Krita timed out exporting $Source" }
        if ($p.ExitCode -ne 0 -or !(Test-Path -LiteralPath $Destination -PathType Leaf)) {
            throw "Krita exit $($p.ExitCode) exporting $Source to $Destination"
        }
        Write-Host "Krita PID $($p.Id) exported $Destination"
        $p.Id
    }

    $timer = [Diagnostics.Stopwatch]::StartNew()
    $proof = foreach ($n in 1..3) {
        $width = 960 + 160*$n
        $height = 600 + 100*$n
        $source = Join-Path $documents "illustration-$n.png"
        $project = Join-Path $documents "illustration-$n.kra"
        $render = Join-Path $documents "render-$n.png"
        $image = [Drawing.Bitmap]::new($width,$height)
        $graphics = [Drawing.Graphics]::FromImage($image)
        try {
            $graphics.Clear([Drawing.Color]::MidnightBlue)
            $graphics.FillEllipse([Drawing.Brushes]::Gold,100*$n,80,320,320)
            $graphics.FillRectangle([Drawing.Brushes]::Teal,0,$height-180,$width,180)
            $image.Save($source,[Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $graphics.Dispose()
            $image.Dispose()
        }
        $createPid = Invoke-KritaExport $source $project
        $archive = [IO.Compression.ZipFile]::OpenRead($project)
        try {
            if (!$archive.GetEntry('maindoc.xml') -or !$archive.GetEntry('mergedimage.png')) {
                throw 'Invalid Krita project'
            }
        } finally { $archive.Dispose() }
        $reopenPid = Invoke-KritaExport $project $render
        $outputImage = [Drawing.Bitmap]::new($render)
        try {
            if ($outputImage.Width -ne $width -or $outputImage.Height -ne $height -or
                $outputImage.GetPixel(100*$n+160,240).R -lt 210 -or $outputImage.GetPixel(5,5).R -gt 70) {
                throw 'Krita round-trip failed dimension or pixel checks'
            }
        } finally { $outputImage.Dispose() }
        [pscustomobject]@{
            pixels = "$width x $height"
            createdBy = $createPid
            reopenedBy = $reopenPid
            projectBytes = (Get-Item -LiteralPath $project).Length
            renderedBytes = (Get-Item -LiteralPath $render).Length
            checkedProjectAndPixels = $true
        }
    }
    return [ordered]@{
        rounds = 3
        launches = 6
        seconds = [int]$timer.Elapsed.TotalSeconds
        usage = 'Batch export PNG to KRA, reopen KRA and render PNG'
        results = @($proof)
    }
}
