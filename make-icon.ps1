# Builds app.ico (used as the RimeTools exe icon) from rimetools_ico.png.
# Run once from the project folder:  powershell -ExecutionPolicy Bypass -File .\make-icon.ps1
# Re-run it whenever you change rimetools_ico.png.

Add-Type -AssemblyName System.Drawing

$src = Join-Path $PSScriptRoot 'rimetools_ico.png'
$out = Join-Path $PSScriptRoot 'app.ico'
if (-not (Test-Path $src)) { throw "Cannot find $src" }

$img = [System.Drawing.Image]::FromFile($src)

# The artwork is a rounded square on a black background: crop to the square itself.
$crop = [System.Drawing.Rectangle]::new(50, 46, 1153, 1153)

$sizes = 256, 128, 64, 48, 32, 16
$frames = @()

foreach ($s in $sizes) {
    # 1. scale the cropped artwork to this size
    $tmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($tmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.CompositingQuality = 'HighQuality'
    $g.DrawImage($img, [System.Drawing.Rectangle]::new(0, 0, $s, $s), $crop.X, $crop.Y, $crop.Width, $crop.Height, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()

    # 2. paint it through a rounded-square mask so the black corners become transparent (smooth edges)
    $bmp = New-Object System.Drawing.Bitmap $s, $s, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $r = [single]($s * 0.22)
    $d = [single]($r * 2)
    $w = [single]$s
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc([single]0, [single]0, $d, $d, 180, 90)
    $path.AddArc([single]($w - $d), [single]0, $d, $d, 270, 90)
    $path.AddArc([single]($w - $d), [single]($w - $d), $d, $d, 0, 90)
    $path.AddArc([single]0, [single]($w - $d), $d, $d, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.TextureBrush $tmp
    $g.FillPath($brush, $path)
    $brush.Dispose(); $path.Dispose(); $g.Dispose(); $tmp.Dispose()

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    $frames += , @($s, $ms.ToArray())
    $ms.Dispose()
}
$img.Dispose()

# Write the .ico container (PNG-compressed frames, supported by Windows Vista and later).
$fs = [System.IO.File]::Create($out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $size = $f[0]
    $data = $f[1]
    $dim = if ($size -ge 256) { 0 } else { $size }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write([byte[]]$f[1]) }
$bw.Close()
$fs.Close()

Write-Host "Created $out"
