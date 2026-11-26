# v0.18.12: ガントの残りの画面確認。V-120(期限切れの赤・縦スクロールの連動・ダーク)、V-121(横スクロールでのタイトル追従)、V-129(かんばんのカードの印)。
# 新しいデータ(fresh)で起動して始める。画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
# カレンダーは今月の日付だけを選ぶため、月末(最後の 4 日)と月初(1 〜 2 日)は避けて実施する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Resize([double]$w, [double]$h) {
    $t = (Get-Root).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1300
}
function Find-Named([string]$pattern, $type = $null) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen -and ($type -eq $null -or $_.Current.ControlType -eq $type) })
}
function Bar([string]$title) { return @(Find-Named "$title、*")[0] }
function Wheel([int]$x, [int]$y, [int]$clicks, [switch]$Horizontal) {
    Move-Mouse $x $y; Start-Sleep -Milliseconds 200
    $flag = if ($Horizontal) { 0x1000 } else { 0x0800 }
    for ($i = 0; $i -lt [Math]::Abs($clicks); $i++) { [UiNative]::mouse_event($flag, 0, 0, [int](120 * [Math]::Sign($clicks)), 0); Start-Sleep -Milliseconds 60 }
    Start-Sleep -Milliseconds 800
}
function Open-Settings { Invoke-El (Find-El -Name "設定" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 900 }
function Set-Mode([string]$mode) {
    Open-Settings
    Pick-ComboItem (@(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "テーマ" })[0]) $mode
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 900
}
# 長い一覧では、行が画面の外にあるので、見える位置へ送ってから選ぶ
function Select-TaskScrolling([string]$title) {
    $row = Find-TaskRow $title
    $sp = $null
    if ($row -and $row.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$sp)) { $sp.ScrollIntoView(); Start-Sleep -Milliseconds 500 }
    Select-Task $title
}
function Is-Red($px) { return $px[0] -gt 150 -and $px[1] -lt 110 -and $px[2] -lt 110 }
function Luma($px) { return 0.299 * $px[0] + 0.587 * $px[1] + 0.114 * $px[2] }

try {
    $today = Get-Date
    if ($today.Day + 4 -gt [DateTime]::DaysInMonth($today.Year, $today.Month) -or $today.Day -lt 3) { throw "月末(最後の 4 日)・月初(1 〜 2 日)は日付を選べないため、別の日に実施してください" }
    $d = $today.Day

    $null = Start-TestApp -Name g7 -Fresh
    Focus-App
    Add-Group "G"; Add-Section "G" "S"; Select-Section "S" 0
    foreach ($t in "Late", "Long", "Soon") { Add-Task $t }
    Select-Task "Late"; Pick-Date "期限の日付" ($d - 1); Pick-Date "開始日の日付" ($d - 2)     # 期限切れ
    Select-Task "Long"; Pick-Date "期限の日付" ($d + 4); Pick-Date "開始日の日付" 1             # 長い期間(月初 〜)
    Select-Task "Soon"; Pick-Date "開始日の日付" ($d + 2); Pick-Date "期限の日付" ($d + 4)     # 開始前(▶)
    foreach ($i in 1..24) { Add-Task ("T{0:00}" -f $i) }
    foreach ($i in 24, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10) { Select-TaskScrolling ("T{0:00}" -f $i); Pick-Date "期限の日付" ($d + 1) }

    # ───────── V-129: かんばんのカードの印 ─────────
    Click-El (Find-El -Name "かんばん表示" -Timeout 3); Start-Sleep -Milliseconds 1500
    $mark = @(Find-Named "*から*" $CT::Text)
    Check "V-129g" ($mark.Count -ge 1) "かんばんのカード(開始日が 2 日後の Soon)に「▶ … から」が出る: $(($mark | ForEach-Object { $_.Current.Name }) -join ' | ')"
    $null = Shot "N7-kanban-mark"
    Click-El (Find-El -Name "かんばん表示" -Timeout 3); Start-Sleep -Milliseconds 900

    # ───────── ガント ─────────
    Click-El (Find-El -Name "ガントチャート表示" -Timeout 3); Start-Sleep -Milliseconds 1500
    Click-El (Find-El -Name "日の表示" -Timeout 2); Start-Sleep -Milliseconds 900
    Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900

    Resize 1500 520                       # 日付つきの行(14 行)が収まらない高さにして、縦スクロールが要る状態にする
    Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700

    # 期限切れの赤: Late のバーの右端(期限の側)
    $r = (Bar "Late").Current.BoundingRectangle
    Check "V-120o" ((Bar "Late").Current.Name -like "*期限切れ*") "期限切れの Late は読み上げに「期限切れ」が入る: $((Bar 'Late').Current.Name)"
    $px = Pixel-At ([int]($r.X + $r.Width - 6)) ([int]($r.Y + $r.Height / 2))
    $px0 = Pixel-At ([int]($r.X + 6)) ([int]($r.Y + $r.Height / 2))
    Check "V-120p" ((Is-Red $px) -and -not (Is-Red $px0)) "期限切れのバーは、期限の側(右端)だけが赤い: 右端 $($px -join ',') / 左端 $($px0 -join ',')"
    $null = Shot "N7-gantt-light"

    # 縦スクロールの連動: T24 のバーと左の列のタイトルが同じ高さにそろう
    $body = (Bar "Late").Current.BoundingRectangle
    Wheel ([int]($body.X + 200)) ([int]($body.Y + 50)) -30
    $null = Shot "N7-scrolled"
    $t24bar = Bar "T24"
    $t24txt = @(Find-Named "T24" $CT::Text)[0]
    Check "V-120q" ($t24bar -ne $null -and $t24txt -ne $null) "下へスクロールすると、最後のタスク T24 のバーと左の列のタイトルが見える"
    if ($t24bar -and $t24txt) {
        $by = $t24bar.Current.BoundingRectangle.Y + $t24bar.Current.BoundingRectangle.Height / 2
        $ty = $t24txt.Current.BoundingRectangle.Y + $t24txt.Current.BoundingRectangle.Height / 2
        Check "V-120r" ([Math]::Abs($by - $ty) -lt 14) "左の列とバーの縦スクロールが連動している(高さの差 $([int][Math]::Abs($by - $ty)) px)"
    }
    Check "V-120s" ((Bar "Late") -eq $null) "スクロールで外れた先頭の行(Late)は描かれない(見えている行だけを描く)"
    Wheel ([int]($body.X + 200)) ([int]($body.Y + 50)) 30
    Check "V-120w" ((Bar "Late") -ne $null) "上へ戻すと先頭の行(Late)がまた見える"
    Resize 1500 950

    # ダーク
    Set-Mode "ダーク"
    $r = (Bar "Late").Current.BoundingRectangle
    $bg = Pixel-At ([int]($r.X + $r.Width + 140)) ([int]($r.Y + $r.Height / 2))
    $fill = Pixel-At ([int]($r.X + 20)) ([int]($r.Y + $r.Height / 2))
    Check "V-120t" ((Luma $bg) -lt 90) "ダークでガントの背景が暗い: $($bg -join ',')"
    Check "V-120u" (Pixels-Differ $bg $fill 25) "ダークでバーが背景と見分けられる: 背景 $($bg -join ',') / バー $($fill -join ',')"
    $px = Pixel-At ([int]($r.X + $r.Width - 6)) ([int]($r.Y + $r.Height / 2))
    Check "V-120v" ((Is-Red $px) -or ($px[0] -gt 200 -and $px[1] -lt 140)) "ダークで期限切れの赤が見える: $($px -join ',')"
    $null = Shot "N7-gantt-dark"
    Set-Mode "ライト"

    # ───────── V-121: 狭い幅で横スクロールしてもタイトルがバーに追従する ─────────
    Resize 400 700
    Click-El (Find-El -Name "週の表示" -Timeout 2); Start-Sleep -Milliseconds 700
    Click-El (Find-El -Name "日の表示" -Timeout 2); Start-Sleep -Milliseconds 900
    $lb = (Bar "Long").Current.BoundingRectangle
    $label0 = @(Find-Named "Long" $CT::Text)[0]
    Check "V-121f" ($label0 -ne $null) "狭い幅で、Long のタイトルがバーの上に出る"
    $w = (Get-Root).Current.BoundingRectangle
    Wheel ([int]($w.X + 200)) ([int]($w.Y + 300)) 4 -Horizontal
    $lb2 = (Bar "Long").Current.BoundingRectangle
    $label1 = @(Find-Named "Long" $CT::Text)[0]
    Check "V-121g" ($lb2.X -lt $lb.X) "横スクロールで、バーが左へ動く(バーの x $([int]$lb.X) → $([int]$lb2.X))"
    if ($label1) {
        $lx = $label1.Current.BoundingRectangle.X
        Check "V-121h" (($lb2.X + $lb2.Width -gt $w.X + 60) -and ($lx -ge $w.X) -and ($lx -gt $lb2.X - 1)) "バーの左端が見えなくなっても、タイトルは見える位置に追従する(タイトル x $([int]$lx) / バー x $([int]$lb2.X))"
    } else { Check "V-121h" $false "横スクロール後に Long のタイトルが見つからない" }
    $null = Shot "N7-gantt-narrow-scrolled"
    Resize 1500 950
}
catch { Check "N7-script-error" $false ($_.Exception.Message + " @ " + ($_.ScriptStackTrace -split "`n")[0..2] -join " | "); $null = Shot "N7-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N7.txt")
