param([Parameter(Mandatory)][string]$Source)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$original = [Drawing.Image]::FromFile((Resolve-Path -LiteralPath $Source).Path)
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$frames = [System.Collections.Generic.List[byte[]]]::new()
try {
    foreach ($size in $sizes) {
        $canvas = [Drawing.Bitmap]::new($size, $size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $drawing = [Drawing.Graphics]::FromImage($canvas)
        $stream = [IO.MemoryStream]::new()
        try {
            $drawing.Clear([Drawing.Color]::Transparent)
            $drawing.CompositingMode = [Drawing.Drawing2D.CompositingMode]::SourceCopy
            $drawing.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
            $scale = $size / [Math]::Max($original.Width, $original.Height)
            $width = [int]($original.Width * $scale)
            $height = [int]($original.Height * $scale)
            $drawing.DrawImage($original, [Drawing.Rectangle]::new(
                [int](($size - $width) / 2), [int](($size - $height) / 2), $width, $height))
            $canvas.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            $frames.Add($stream.ToArray())
        } finally { $stream.Dispose(); $drawing.Dispose(); $canvas.Dispose() }
    }
} finally { $original.Dispose() }

$destination = Join-Path $PSScriptRoot 'SpeechRestruct.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create($destination))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$sizes.Length)
    $offset = 6 + 16 * $sizes.Length
    for ($index = 0; $index -lt $sizes.Length; $index++) {
        $dimension = [byte]($sizes[$index] % 256)
        $writer.Write($dimension)
        $writer.Write($dimension)
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$frames[$index].Length)
        $writer.Write([uint32]$offset)
        $offset += $frames[$index].Length
    }
    foreach ($frame in $frames) { $writer.Write($frame) }
} finally { $writer.Dispose() }
Get-Item -LiteralPath $destination
