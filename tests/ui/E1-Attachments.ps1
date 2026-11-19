# グループ E: 添付ファイル(V-060〜V-066)。クリップボードにファイルを載せて「貼り付け」で追加する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$src = Join-Path $script:Scratch "att-src"
function New-TestFiles {
    Remove-Item $src -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory $src | Out-Null
    Set-Content (Join-Path $src "note.txt") "memo" -Encoding UTF8
    [System.IO.File]::WriteAllBytes((Join-Path $src "report.pdf"), [byte[]](37, 80, 68, 70, 45, 49, 46, 55, 10) + ([byte[]](1..200)))
    Set-Content (Join-Path $src "fake.png") "this is not an image" -Encoding UTF8       # 拡張子の偽装
    Set-Content (Join-Path $src "tool.bat") "@echo off`r`necho SHOULD-NOT-RUN > `"$src\ran.txt`"" -Encoding ASCII
    # 本物の PNG(濃い青の四角)
    $bmp = New-Object System.Drawing.Bitmap 200, 120
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(255, 30, 90, 200))
    $g.FillEllipse([System.Drawing.Brushes]::Orange, 60, 20, 80, 80); $g.Dispose()
    $bmp.Save((Join-Path $src "photo.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

function Paste-Files([string[]]$names) {
    $paths = $names | ForEach-Object { Join-Path $src $_ }
    Set-ClipboardFiles $paths
    Start-Sleep -Milliseconds 400
    Invoke-El (Find-El -Name "クリップボードから添付")
    Start-Sleep -Milliseconds 1800
}

function Attachment-Rows {
    $list = Find-El -Name "添付ファイル一覧" -Timeout 2
    if (-not $list) { return @() }
    $out = @()
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -ne "📄" })
        $images = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Image)))
        $out += [pscustomobject]@{ Row = $row; Name = $texts[0]; Texts = $texts; HasImage = ($images.Count -gt 0) }
    }
    return $out
}

try {
    New-TestFiles
    $null = Start-TestApp -Name e -Fresh
    Select-Section "未分類" 0
    Add-Task "A1"
    Select-Task "A1"; Start-Sleep -Milliseconds 900

    # ── 貼り付け(クリップボードのファイル)で 5 件を添付(V-060・V-062・V-063) ──
    Paste-Files "note.txt", "report.pdf", "photo.png", "fake.png", "tool.bat"
    $rows = Attachment-Rows
    $names = ($rows | ForEach-Object { $_.Name }) -join ","
    Check "V-060a" ($rows.Count -eq 5) "クリップボードのファイルを 5 件添付できる: $names"
    $sizes = ($rows | ForEach-Object { $_.Texts[1] }) -join ","
    Check "V-062a" ((($rows | Where-Object { $_.Name -eq "report.pdf" }).Texts[1]) -match "B$") "非画像はファイル名とサイズが表示される: $sizes"
    $photo = $rows | Where-Object { $_.Name -eq "photo.png" }
    $fake = $rows | Where-Object { $_.Name -eq "fake.png" }
    $note = $rows | Where-Object { $_.Name -eq "note.txt" }
    Check "V-061a" ($photo.HasImage -and -not $note.HasImage) "画像(photo.png)だけサムネイルが表示される"
    Check "V-063" (-not $fake.HasImage) "拡張子が .png でも内容が画像でないファイル(fake.png)は通常ファイル扱い"
    Check "V-060b" (@(Row-Texts "A1" | Where-Object { $_ -like "*📎 5*" }).Count -gt 0) "一覧に添付の件数(📎 5)が表示される: $((Row-Texts 'A1') -join '/')"
    $null = Shot "E1-list"

    # 元のファイルは変更されない・アプリのデータフォルダへコピーされている
    $stored = Get-ChildItem (Join-Path $script:Scratch "data-e\attachments") -Recurse -File -ErrorAction SilentlyContinue
    Check "V-060c" (($stored.Count -eq 5) -and (Test-Path (Join-Path $src "note.txt")) -and ((Get-Content (Join-Path $src "note.txt")) -eq "memo")) "データフォルダへ 5 ファイルコピー(元のファイルは残り変更なし): $($stored.Count) 件"

    # ── 画像のプレビュー(クリックで拡大)(V-061) ──
    Click-El $photo.Row; Start-Sleep -Milliseconds 1200
    $title = Find-El -Name "photo.png" -Type $CT::Text -Timeout 2
    $open = Find-El -Name "既定のアプリで開く" -Type $CT::Button -Timeout 2
    Check "V-061b" (($open -ne $null) -and (Visible-Contains "photo.png")) "画像をクリックすると拡大プレビュー(ファイル名・『既定のアプリで開く』)が出る"
    $null = Shot "E1-preview"
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 700

    # ── かんばんのカードに画像サムネイル ──
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1500
    $cardImages = @(Find-All $CT::Image | Where-Object { $_.Current.Name -eq "添付画像" })
    Check "V-061c" ($cardImages.Count -ge 1) "かんばんのカードに最初の画像のサムネイルが表示される"
    $null = Shot "E1-kanban"
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1200
    Select-Task "A1"; Start-Sleep -Milliseconds 900

    # ── 実行形式を開く前の警告(V-064) ──
    $bat = (Attachment-Rows | Where-Object { $_.Name -eq "tool.bat" })
    $menu = $bat.Row.FindFirst($TS::Descendants, (Cond-Name "添付の操作"))
    Invoke-El $menu; Start-Sleep -Milliseconds 600
    Click-MenuItem "開く"
    Start-Sleep -Milliseconds 1000
    Check "V-064a" (Visible-Contains "実行される可能性のある形式") "実行形式(.bat)を開く前に警告が出る"
    Press-Dialog "キャンセル"; Start-Sleep -Milliseconds 1200
    Check "V-064b" (-not (Test-Path (Join-Path $src "ran.txt"))) "キャンセルすると実行されない"

    # ── 非画像をダブルクリックで既定のアプリで開く(V-062) ──
    $before = @(Get-Process notepad -ErrorAction SilentlyContinue | ForEach-Object { $_.Id })
    $note = (Attachment-Rows | Where-Object { $_.Name -eq "note.txt" })
    Click-El $note.Row -Double
    Start-Sleep -Milliseconds 3000
    $after = @(Get-Process notepad -ErrorAction SilentlyContinue | Where-Object { $_.Id -notin $before })
    $opened = $after.Count -gt 0 -or ((Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowTitle -like "*note*" -and $_.ProcessName -notin "ToDo" }).Count -gt 0)
    Check "V-062b" $opened "ダブルクリックで既定のアプリ(メモ帳など)が開く"
    foreach ($p in $after) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue }   # 自分で開いたメモ帳だけ閉じる
    Focus-App
    $null = Shot "E1-final"
}
catch { Check "E1-script-error" $false $_.Exception.Message; $null = Shot "E1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-E1.txt")
