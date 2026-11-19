<#
.SYNOPSIS
  ToDo の MSIX パッケージを作成する(自己完結の発行 → レイアウト → MakeAppx)。

.DESCRIPTION
  1. dotnet publish(win-x64、Windows App SDK を同梱)
  2. ロゴ画像を生成(バイナリはコミットしない)
  3. AppxManifest.xml をテンプレートから生成(バージョンは ToDo.App.csproj の Version)
  4. MakeAppx で .msix を作成
  5. -Sign を指定した場合は、自己署名証明書(CN=ToDo Dev)で署名

  署名しないパッケージはインストールできません。ローカルで試す場合は -Sign を付け、出力される .cer を
  「信頼された人」(管理者権限)にインポートしてから .msix をインストールしてください(docs/packaging.md)。

.PARAMETER OutDir
  出力先(既定: artifacts\msix)。

.PARAMETER Sign
  自己署名証明書で署名する。証明書が無ければ現在のユーザーの証明書ストアに作成する。

.PARAMETER Publisher
  パッケージの発行元(証明書の Subject と一致させる)。
#>
param(
    [string]$Configuration = "Release",
    [string]$OutDir = "",
    [switch]$Sign,
    [string]$Publisher = "CN=ToDo Dev"
)

$ErrorActionPreference = "Stop"
$repo = Resolve-Path (Join-Path $PSScriptRoot "..")
if (-not $OutDir) { $OutDir = Join-Path $repo "artifacts\msix" }
$csproj = Join-Path $repo "src\ToDo.App\ToDo.App.csproj"
$layout = Join-Path $OutDir "layout"

# バージョン(vX.Y.Z → X.Y.Z.0)
[xml]$proj = Get-Content $csproj -Encoding UTF8
$version = ($proj.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ } | Select-Object -First 1)
if (-not $version) { throw "ToDo.App.csproj に Version がありません。" }
$msixVersion = "$version.0"
Write-Host "ToDo v$version  ->  MSIX $msixVersion"

# MakeAppx / SignTool(NuGet の Microsoft.Windows.SDK.BuildTools に含まれる)
function Find-Tool([string]$name) {
    $roots = @(
        (Join-Path $env:USERPROFILE ".nuget\packages\microsoft.windows.sdk.buildtools"),
        (Join-Path ${env:ProgramFiles(x86)} "Windows Kits\10\bin")
    ) | Where-Object { Test-Path $_ }
    foreach ($root in $roots) {
        $found = Get-ChildItem $root -Recurse -Filter $name -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match "\\x64\\" } |
            Sort-Object FullName -Descending | Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    throw "$name が見つかりません。先に 'dotnet build src\ToDo.App' で Microsoft.Windows.SDK.BuildTools を復元してください。"
}
$makeappx = Find-Tool "makeappx.exe"

# 1. 発行
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
New-Item -ItemType Directory -Path $layout -Force | Out-Null
dotnet publish $csproj -c $Configuration -p:Platform=x64 -r win-x64 --self-contained true -o $layout
if ($LASTEXITCODE -ne 0) { throw "dotnet publish に失敗しました。" }
Get-ChildItem $layout -Filter *.pdb | Remove-Item -Force

# 2. ロゴ画像(チェックマークの簡易アイコン)
Add-Type -AssemblyName System.Drawing
function New-Logo([string]$path, [int]$width, [int]$height) {
    $bmp = New-Object System.Drawing.Bitmap $width, $height
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::FromArgb(255, 15, 123, 216))
    $size = [Math]::Min($width, $height)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), ([float]($size * 0.09))
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $cx = $width / 2.0; $cy = $height / 2.0
    $points = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ([float]($cx - $size * 0.25)), ([float]($cy + $size * 0.02))),
        (New-Object System.Drawing.PointF ([float]($cx - $size * 0.07)), ([float]($cy + $size * 0.20))),
        (New-Object System.Drawing.PointF ([float]($cx + $size * 0.27)), ([float]($cy - $size * 0.20)))
    )
    $g.DrawLines($pen, $points)
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}
$assets = Join-Path $layout "Assets"
New-Item -ItemType Directory -Path $assets -Force | Out-Null
New-Logo (Join-Path $assets "StoreLogo.png") 50 50
New-Logo (Join-Path $assets "Square44x44Logo.png") 44 44
New-Logo (Join-Path $assets "Square150x150Logo.png") 150 150

# 3. マニフェスト
$toastClsid = "6D1B2A94-5E3C-4F7B-9A21-3C8E0F5B7D14"
$manifest = (Get-Content (Join-Path $PSScriptRoot "AppxManifest.template.xml") -Raw -Encoding UTF8).
    Replace("{{VERSION}}", $msixVersion).
    Replace("{{PUBLISHER}}", $Publisher).
    Replace("{{TOAST_CLSID}}", $toastClsid)
[System.IO.File]::WriteAllText((Join-Path $layout "AppxManifest.xml"), $manifest, (New-Object System.Text.UTF8Encoding $false))

# 4. パッケージ化
$msix = Join-Path $OutDir "ToDo_${msixVersion}_x64.msix"
if (Test-Path $msix) { Remove-Item $msix -Force }
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "MakeAppx に失敗しました。" }
Write-Host "作成しました: $msix"

# 5. 署名(任意)
if ($Sign) {
    $signtool = Find-Tool "signtool.exe"
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object { $_.Subject -eq $Publisher -and $_.NotAfter -gt (Get-Date) } |
        Sort-Object NotAfter -Descending | Select-Object -First 1
    if (-not $cert) {
        Write-Host "自己署名証明書を作成します($Publisher)"
        $cert = New-SelfSignedCertificate -Type Custom -Subject $Publisher -KeyUsage DigitalSignature `
            -FriendlyName "ToDo Dev" -CertStoreLocation "Cert:\CurrentUser\My" `
            -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}") -NotAfter (Get-Date).AddYears(3)
    }
    & $signtool sign /fd SHA256 /sha1 $cert.Thumbprint $msix
    if ($LASTEXITCODE -ne 0) { throw "SignTool に失敗しました。" }
    $cer = Join-Path $OutDir "ToDoDev.cer"
    Export-Certificate -Cert $cert -FilePath $cer | Out-Null
    Write-Host "署名しました。証明書: $cer(「信頼された人」にインポートが必要)"
}
