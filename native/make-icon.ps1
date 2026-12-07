# make-icon.ps1 - Generates a clean blue/purple CloudPC .ico file using built-in System.Drawing
Add-Type -AssemblyName System.Drawing

$size = 64
$bmp = New-Object System.Drawing.Bitmap($size, $size)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

# Rounded dark-blue gradient background
$rect = New-Object System.Drawing.Rectangle(2, 2, 60, 60)
$brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    (New-Object System.Drawing.Point(0, 0)),
    (New-Object System.Drawing.Point(64, 64)),
    [System.Drawing.Color]::FromArgb(255, 79, 140, 255),
    [System.Drawing.Color]::FromArgb(255, 124, 58, 237)
)
$path = New-Object System.Drawing.Drawing2D.GraphicsPath
$r = 16
$path.AddArc(2, 2, $r, $r, 180, 90)
$path.AddArc(62 - $r, 2, $r, $r, 270, 90)
$path.AddArc(62 - $r, 62 - $r, $r, $r, 0, 90)
$path.AddArc(2, 62 - $r, $r, $r, 90, 90)
$path.CloseFigure()
$g.FillPath($brush, $path)

# Draw crisp white cloud silhouette
$white = [System.Drawing.Brushes]::White
$g.FillEllipse($white, 15, 29, 16, 15)
$g.FillEllipse($white, 23, 21, 20, 20)
$g.FillEllipse($white, 34, 28, 15, 16)
$g.FillRectangle($white, 22, 34, 20, 10)

$g.Dispose()

# Save as valid ICO wrapping PNG
$ms = New-Object System.IO.MemoryStream
$bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
$pngBytes = $ms.ToArray()
$bmp.Dispose()

$icoPath = Join-Path $PSScriptRoot 'cloudpc.ico'
$fs = [System.IO.File]::Create($icoPath)
$bw = New-Object System.IO.BinaryWriter($fs)
# ICONDIR header
$bw.Write([uint16]0)
$bw.Write([uint16]1)
$bw.Write([uint16]1)
# ICONDIRENTRY
$bw.Write([byte]64)
$bw.Write([byte]64)
$bw.Write([byte]0)
$bw.Write([byte]0)
$bw.Write([uint16]1)
$bw.Write([uint16]32)
$bw.Write([uint32]$pngBytes.Length)
$bw.Write([uint32]22)
$bw.Write($pngBytes)
$bw.Close()
$fs.Close()
Write-Output "Generated icon: $icoPath"
