$message = 'BCU application test - a sample document opened before uninstall.'
[IO.File]::WriteAllText("$Scratch\demo.txt", $message)
$ascii = [Text.Encoding]::ASCII
$content = "BT /F1 14 Tf 54 720 Td ($message) Tj ET"
$objects = @(
    '<< /Type /Catalog /Pages 2 0 R >>'
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>'
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>'
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>'
    "<< /Length $($content.Length) >>`nstream`n$content`nendstream"
)
$pdf = "%PDF-1.4`n"
$xref = "xref`n0 6`n0000000000 65535 f`r`n"
for ($i = 0; $i -lt $objects.Count; $i++) {
    $xref += "{0:D10} 00000 n`r`n" -f $pdf.Length
    $pdf += "$($i + 1) 0 obj`n$($objects[$i])`nendobj`n"
}
$pdf += "${xref}trailer`n<< /Size 6 /Root 1 0 R >>`nstartxref`n$($pdf.Length)`n%%EOF`n"
[IO.File]::WriteAllText("$Scratch\demo.pdf", $pdf, $ascii)
$wave = [IO.BinaryWriter]::new([IO.File]::Create("$Scratch\demo.wav"))
try {
    $wave.Write($ascii.GetBytes('RIFF'))
    $wave.Write(441036)
    $wave.Write($ascii.GetBytes('WAVEfmt '))
    $wave.Write(16)
    $wave.Write([int16]1)
    $wave.Write([int16]1)
    $wave.Write(44100)
    $wave.Write(88200)
    $wave.Write([int16]2)
    $wave.Write([int16]16)
    $wave.Write($ascii.GetBytes('data'))
    $wave.Write(441000)
    for ($i = 0; $i -lt 220500; $i++) { $wave.Write([int16](4096 * [Math]::Sin(2 * [Math]::PI * 440 * $i / 44100))) }
}
finally { $wave.Dispose() }
