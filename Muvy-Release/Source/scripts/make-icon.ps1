Add-Type -AssemblyName System.Drawing
$source = (Get-Content -Raw (Join-Path $PSScriptRoot 'icon-source.txt')).Trim()
$target = Join-Path $PSScriptRoot '..\src\Muvy.App\Assets\Muvy.ico'
$target = [System.IO.Path]::GetFullPath($target)
$dir = Split-Path $target
if (!(Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }

$src = [System.Drawing.Image]::FromFile($source)
# Crop just inside the artwork's white page edge so no white fringe survives.
$inset = [int][Math]::Round($src.Width * 0.03)
$srcRect = New-Object System.Drawing.Rectangle($inset, $inset, $src.Width - (2 * $inset), $src.Height - (2 * $inset))
$sizes = @(16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
$pngs = New-Object System.Collections.ArrayList

# The source artwork has a rounded tile on a white page. Clip every size to the same
# rounded shape so the icon has transparent corners and no white fringe.
function New-RoundedPath([int]$size) {
    $radius = [Math]::Max(1, [int][Math]::Round($size * 0.18))
    $diameter = $radius * 2
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $diameter, $diameter, 180, 90)
    $path.AddArc($size - $diameter, 0, $diameter, $diameter, 270, 90)
    $path.AddArc($size - $diameter, $size - $diameter, $diameter, $diameter, 0, 90)
    $path.AddArc(0, $size - $diameter, $diameter, $diameter, 90, 90)
    $path.CloseFigure()
    return $path
}

foreach ($s in $sizes) {
    # Format32bppPArgb is required: the default Bitmap format has no alpha, so
    # "transparent" corners were saved as opaque white and showed as a white border.
    $bmp = New-Object System.Drawing.Bitmap($s, $s, [System.Drawing.Imaging.PixelFormat]::Format32bppPArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $clip = New-RoundedPath $s
    $g.SetClip($clip)
    $dstRect = New-Object System.Drawing.Rectangle(0, 0, $s, $s)
    $g.DrawImage($src, $dstRect, $srcRect, [System.Drawing.GraphicsUnit]::Pixel)
    $g.ResetClip()
    $clip.Dispose()
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    [void]$pngs.Add($ms.ToArray())
    $bmp.Dispose()
}
$src.Dispose()

$fs = [System.IO.File]::Create($target)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)
$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $pngs[$i]
    $bw.Write([byte]$(if ($s -ge 256) { 0 } else { $s }))
    $bw.Write([byte]$(if ($s -ge 256) { 0 } else { $s }))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $pngs) { $bw.Write($data) }
$bw.Close()
$fs.Close()
Write-Output "Wrote $target"
