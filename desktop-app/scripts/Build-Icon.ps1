[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$hccRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$logoPath = Join-Path $hccRoot '..\frontend\public\LOGO_HCC.jpg'
$assetDirectory = Join-Path $hccRoot 'Assets'
[IO.Directory]::CreateDirectory($assetDirectory) | Out-Null
Copy-Item -LiteralPath $logoPath -Destination (Join-Path $assetDirectory 'LOGO_HCC.jpg')
$logo = [Drawing.Image]::FromFile($logoPath)
$sizes = @(16, 24, 32, 48, 64, 128, 256)
$images = [Collections.Generic.List[byte[]]]::new()
try {
    foreach ($size in $sizes) {
        $bitmap = [Drawing.Bitmap]::new($size, $size)
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        $buffer = [IO.MemoryStream]::new()
        try {
            $graphics.Clear([Drawing.Color]::White)
            $graphics.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $ratio = [Math]::Min($size / $logo.Width, $size / $logo.Height)
            $width = [int][Math]::Round($logo.Width * $ratio)
            $height = [int][Math]::Round($logo.Height * $ratio)
            $graphics.DrawImage($logo, [int](($size-$width)/2), [int](($size-$height)/2), $width, $height)
            $bitmap.Save($buffer, [Drawing.Imaging.ImageFormat]::Png)
            $images.Add($buffer.ToArray())
        } finally { $buffer.Dispose(); $graphics.Dispose(); $bitmap.Dispose() }
    }
} finally { $logo.Dispose() }
$file = [IO.File]::Create((Join-Path $assetDirectory 'Hcc.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i=0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0)
        $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($bytes in $images) { $writer.Write($bytes) }
} finally { $writer.Dispose(); $file.Dispose() }
Write-Output 'Icon created from original HCC logo (7 sizes).'
