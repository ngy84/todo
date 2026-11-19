<#
.SYNOPSIS
  packaging\icons の PNG から、アプリのアイコン(src\ToDo.App\Assets\todo-icon.ico)を生成する。

.DESCRIPTION
  ICO には 16 / 24 / 32 / 48 / 64 / 128 / 256 px を PNG 形式で格納する。
  32 / 64 / 128 / 256 は用意された PNG をそのまま使い、16 / 24 / 48 は 256px から高品質に縮小して作る。
  アイコンを差し替えたときだけ実行し、生成した .ico をコミットする。
#>
param(
    [string]$IconsDir = (Join-Path $PSScriptRoot "icons"),
    [string]$Output = (Join-Path $PSScriptRoot "..\src\ToDo.App\Assets\todo-icon.ico")
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

function Get-PngBytes([int]$size) {
    $file = Join-Path $IconsDir "todo-icon-$size.png"
    if (Test-Path $file) { return ,([System.IO.File]::ReadAllBytes($file)) }

    # 用意された PNG が無いサイズは 256px から縮小して作る
    $srcImage = [System.Drawing.Image]::FromFile((Join-Path $IconsDir "todo-icon-256.png"))
    try {
        $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.DrawImage($srcImage, 0, 0, $size, $size)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
        return ,($ms.ToArray())
    }
    finally { $srcImage.Dispose() }
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$images = foreach ($s in $sizes) { [pscustomobject]@{ Size = $s; Data = (Get-PngBytes $s) } }

$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0)               # reserved
$w.Write([uint16]1)               # type: icon
$w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $dim = if ($img.Size -ge 256) { 0 } else { $img.Size }   # 256 は 0 で表す
    $w.Write([byte]$dim); $w.Write([byte]$dim)
    $w.Write([byte]0); $w.Write([byte]0)                       # colors, reserved
    $w.Write([uint16]1); $w.Write([uint16]32)                  # planes, bit count
    $w.Write([uint32]$img.Data.Length)
    $w.Write([uint32]$offset)
    $offset += $img.Data.Length
}
foreach ($img in $images) { $w.Write($img.Data) }
$w.Flush()

$dir = Split-Path $Output -Parent
New-Item -ItemType Directory $dir -Force | Out-Null
[System.IO.File]::WriteAllBytes($Output, $out.ToArray())
Write-Host "作成しました: $Output ($($sizes -join ', ') px)"
