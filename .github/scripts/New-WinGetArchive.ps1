#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string] $PortableZip)

$ErrorActionPreference = 'Stop'
$source = Get-Item -LiteralPath $PortableZip
if ($source.Name -cnotmatch '^BCUninstaller_\d+\.\d+\.\d+\.\d+_(x64|arm64)_portable\.zip$') {
    throw 'Expected a portable release ZIP for x64 or arm64.'
}

# .NET apphosts resolve their managed DLLs beside the executable. A WinGet
# symlink in Links breaks this lookup, and PATH installs can ignore aliases.
# Ship real command names beside the DLLs without altering either binary.
$names = [ordered]@{
    'BCUninstaller.exe' = 'bcu-crazysmile.exe'
    'BCU-console.exe' = 'bcu-crazysmile-console.exe'
}
$target = $source.FullName -creplace '_portable\.zip$', '_winget.zip'
$temp = "$target.$([guid]::NewGuid()).tmp"
try {
    [IO.File]::Copy($source.FullName, $temp)
    $zip = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Update)
    try {
        foreach ($name in $names.Keys) {
            $entry = $zip.GetEntry($name)
            $dll = [IO.Path]::ChangeExtension($name, 'dll')
            if (!$entry -or !$zip.GetEntry($dll) -or $zip.GetEntry($names[$name])) {
                throw "Unexpected contents for $name in $PortableZip."
            }
            $renamed = $zip.CreateEntry($names[$name])
            $renamed.LastWriteTime = $entry.LastWriteTime
            $inputStream = $entry.Open()
            try {
                $outputStream = $renamed.Open()
                try { $inputStream.CopyTo($outputStream) } finally { $outputStream.Dispose() }
            } finally { $inputStream.Dispose() }
            $entry.Delete()
        }
    } finally { $zip.Dispose() }
    [IO.File]::Move($temp, $target)
    $target
} finally {
    if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) }
}
