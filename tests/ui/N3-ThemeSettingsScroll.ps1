# v0.12.2〜v0.16.3: テーマの色(V-102〜V-104)・ハンバーガーとレール(V-105)・表示期間と週の開始曜日(V-112・V-113)・左ペインのスクロール(V-124)。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。新しいデータ(fresh)で起動して始める。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Resize([double]$w, [double]$h) {
    $t = (Get-Root).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1300
}
function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
# ヒートマップの左端の列にある曜日ラベル(進捗の棒の下の曜日ラベルと区別するため、ヒートマップの完了数の見出しより左の列だけを見る)
function Hm-Label([string]$day) {
    $w = (Get-Root).Current.BoundingRectangle
    return @(Find-Named $day | Where-Object { ($_.Current.BoundingRectangle.X - $w.X) -lt 330 -and ($_.Current.BoundingRectangle.X - $w.X) -gt 270 }).Count -gt 0
}
function Open-Settings {
 Invoke-El (Find-El -Name "設定" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 900 }
function Close-Settings { Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800 }
# 設定ダイアログのコンボ。画面の外(スクロールが必要)にあるものは ScrollItemPattern で見える位置へ送る
function Settings-Combo([string]$name) {
    $all = (Get-Root).FindAll($TS::Descendants, (Cond-Type $CT::ComboBox))
    $e = @($all | Where-Object { $_.Current.Name -eq $name })[0]
    if (-not $e) { return $null }
    if ($true) {
        $sp = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$sp)) { $sp.ScrollIntoView(); Start-Sleep -Milliseconds 600 }
    }
    return $e
}
function Set-Theme([string]$mode, [string]$preset) {
    Open-Settings
    if ($mode) { Pick-ComboItem (Settings-Combo "テーマ") $mode }
    if ($preset) { Pick-ComboItem (Settings-Combo "配色") $preset }
    Close-Settings
}
function Lum($px) { return 0.2126 * $px[0] + 0.7152 * $px[1] + 0.0722 * $px[2] }
function Px($rel) { $w = (Get-Root).Current.BoundingRectangle; return Pixel-At ([int]($w.X + $rel[0])) ([int]($w.Y + $rel[1])) }
function Add-Tag([string]$name) {
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit -Timeout 3
    Focus-App; $edit.SetFocus(); Start-Sleep -Milliseconds 150
    Set-Text $edit $name; Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 600
}

try {
    $null = Start-TestApp -Name q -Fresh
    Focus-App

    # ───────── V-105: ハンバーガーとレール ─────────
    $win = (Get-Root).Current.BoundingRectangle
    $hb = (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2).Current.BoundingRectangle
    Check "V-105a" ($hb.Width -eq 28 -and $hb.Height -eq 28) "ハンバーガーが 28 x 28: $($hb.Width) x $($hb.Height)"
    $gap = $hb.Y - $win.Y
    Check "V-105b" ($gap -ge 2 -and $gap -le 5) "ハンバーガーの上の余白が約 2(枠の分を含め 2〜5): $gap"
    Resize 800 800   # 中 = レール
    Start-Sleep -Milliseconds 500
    $railBtn = (Find-El -Name "今日" -Type $CT::Button -Timeout 3)
    $rr = $railBtn.Current.BoundingRectangle
    Check "V-105c" ($rr.Width -eq 28 -and $rr.Height -eq 28) "レールのアイコンボタンが 28 x 28: $($rr.Width) x $($rr.Height)"
    $center = (Find-El -Id "SearchBox" -Timeout 2).Current.BoundingRectangle
    $gapRight = $center.X - ($rr.X + $rr.Width)   # レールのボタンの右端から一覧の左まで = レールの右の余白 4 + 一覧の余白 16(レール幅 36 = ボタン 28 + 左右 4)
    $gapLeft = $rr.X - $hb.X
    Check "V-105d" ($gapRight -ge 19 -and $gapRight -le 21 -and $gapLeft -le 1) "レール幅 36(ボタン 28 + 左右 4): ボタンの右から一覧まで $gapRight(= 4 + 16)、ハンバーガーとの左端のずれ $gapLeft"
    $null = Shot "N3-rail"
    Resize 1500 950

    # ───────── V-112・V-113: 表示期間・週の開始曜日(ふりかえり) ─────────
    Select-View "ふりかえり"; Start-Sleep -Milliseconds 1200
    $m3 = @(Find-Named "完了数のヒートマップ*")[0].Current.Name
    $from3 = (Get-Date).AddMonths(-3).ToString("yyyy/M/d"); $from12 = (Get-Date).AddMonths(-12).ToString("yyyy/M/d")   # 実施日から計算(日付に依存しない)
    Check "V-112a" ($m3 -like "*$from3*") "既定 3 か月: $m3"
    Open-Settings
    Check "V-112b" ((Combo-Selected (Settings-Combo "ヒートマップの表示期間")) -like "*3 か月*") "設定の既定は 3 か月"
    Pick-ComboItem (Settings-Combo "ヒートマップの表示期間") "12 か月"
    Close-Settings; Start-Sleep -Milliseconds 800
    $m12 = @(Find-Named "完了数のヒートマップ*")[0].Current.Name
    Check "V-112c" ($m12 -like "*$from12*") "12 か月にすると即時に反映される: $m12"
    $null = Shot "N3-review-12m"
    # 曜日の並び(日曜始まり: 月・水・金が 2 行目・4 行目・6 行目)
    $sun = (Hm-Label "月") -and (Hm-Label "水") -and -not (Hm-Label "火")
    Open-Settings
    Pick-ComboItem (Settings-Combo "週の開始曜日") "月曜日"
    Close-Settings; Start-Sleep -Milliseconds 800
    $mon = (Hm-Label "火") -and (Hm-Label "木") -and -not (Hm-Label "月")
    Check "V-113a" ($sun -and $mon) "週の開始曜日を月曜にすると、ヒートマップの曜日の並びが変わる(日曜始まり: 月水金 → 月曜始まり: 火木土): 日=$sun 月=$mon"
    Select-Section "未分類" 0 2>$null
    Stop-TestApp; Start-Sleep -Seconds 2
    $null = Start-TestApp -Name q; Focus-App
    Select-View "ふりかえり"; Start-Sleep -Milliseconds 1200
    $again = @(Find-Named "完了数のヒートマップ*")[0].Current.Name
    Check "V-112d" ($again -like "*$from12*") "再起動後も 12 か月が保たれる: $again"
    Open-Settings
    Check "V-113b" ((Combo-Selected (Settings-Combo "週の開始曜日")) -like "*月曜日*") "再起動後も週の開始曜日(月曜日)が保たれる"
    Pick-ComboItem (Settings-Combo "週の開始曜日") "日曜日"
    Pick-ComboItem (Settings-Combo "ヒートマップの表示期間") "3 か月"
    Close-Settings

    # ───────── V-102〜V-104: テーマの色 ─────────
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 600
    Add-Task "色の確認"; Start-Sleep -Milliseconds 500
    Select-Task "色の確認"; Pick-Date "期限の日付" 20   # 期限切れ(赤)
    Add-Task "今日の確認"; Select-Task "今日の確認"; Pick-Date "期限の日付" 25
    # ライト × スタンダード(V-104)
    Set-Theme "ライト" "スタンダード"; Start-Sleep -Milliseconds 600
    $nav = Px @(120, 700); $page = Px @(900, 700)
    Check "V-104a" (-not (Pixels-Differ $nav @(243, 243, 243) 6)) "ライト×スタンダードの左ペインが #F3F3F3: ($($nav -join ','))"
    Check "V-104b" (-not (Pixels-Differ $page @(255, 255, 255) 6)) "中央は白: ($($page -join ','))"
    Check "V-104c" (Pixels-Differ $nav $page 6) "左ペインと中央の境が分かる"
    $null = Shot "N3-light"
    # ライトのダイアログ・メニュー(V-102)
    Open-Settings
    $tc = (Settings-Combo "テーマ").Current.BoundingRectangle
    $dlgL = Pixel-At ([int]($tc.X + 4)) ([int]($tc.Y - 22))
    Check "V-102a" ((Lum $dlgL) -gt 200) "ライト固定: 設定ダイアログが明るい: ($($dlgL -join ','))"
    Close-Settings
    # ダーク
    Set-Theme "ダーク" "スタンダード"; Start-Sleep -Milliseconds 600
    $navD = Px @(120, 700); $pageD = Px @(900, 700)
    Check "V-102b" ((Lum $navD) -lt 80 -and (Lum $pageD) -lt 80) "ダーク固定: 左ペイン・中央が暗い: ($($navD -join ',')) / ($($pageD -join ','))"
    Open-Settings
    $tc = (Settings-Combo "テーマ").Current.BoundingRectangle
    $dlgD = Pixel-At ([int]($tc.X + 4)) ([int]($tc.Y - 22))
    Check "V-102c" ((Lum $dlgD) -lt 90) "ダーク固定: 設定ダイアログが暗い: ($($dlgD -join ','))"
    $null = Shot "N3-dark-settings"
    Close-Settings
    # 右クリックメニュー(ダーク)
    Click-El (Find-TaskRow "色の確認") -Right; Start-Sleep -Milliseconds 800
    $mi = Find-El -Name "削除" -Type $CT::MenuItem -Timeout 3
    if ($mi) {
        $r = $mi.Current.BoundingRectangle
        $menuPx = Pixel-At ([int]($r.X + 6)) ([int]($r.Y + $r.Height / 2))
        Check "V-102d" ((Lum $menuPx) -lt 90) "ダーク固定: 右クリックメニューが暗い: ($($menuPx -join ','))"
        $null = Shot "N3-dark-menu"
    } else { Check "V-102d" $false "右クリックメニューが開かない" }
    Send-Keys "{ESC}"; Start-Sleep -Milliseconds 400
    # ダークの行の期限切れ・今日の文字(V-103): 行のスクリーンショットを残し、補助行の文字色の明るさを測る
    $null = Shot "N3-dark-rows"
    $row = (Find-TaskRow "色の確認").Current.BoundingRectangle
    # 補助行(2 行目)の領域でいちばん明るい画素 = 文字の色(背景より十分明るい)
    $best = 0; $bestPx = @(0, 0, 0)
    for ($x = [int]($row.X + 70); $x -lt [int]($row.X + 260); $x += 2) {
        $p = Pixel-At $x ([int]($row.Y + $row.Height - 12))
        $score = [Math]::Max($p[0], [Math]::Max($p[1], $p[2]))
        if ($score -gt $best) { $best = $score; $bestPx = $p }
    }
    Check "V-103a" ($best -gt 150) "ダークで期限切れの行の補助行の文字が背景より明るい(読める): 最大 $best ($($bestPx -join ','))"
    Set-Theme "システムに従う" "スタンダード"

    # ───────── V-124: 左ペインの縦スクロール ─────────
    Select-Task "色の確認"
    foreach ($i in 1..24) { Add-Tag ("タグ" + $i) }
    Resize 1500 520   # 高さを小さく
    Start-Sleep -Milliseconds 800
    $tree = @((Get-Root).FindAll($TS::Descendants, (Cond-Id "ListControl")))[0]
    $tr = $tree.Current.BoundingRectangle
    $g = @($tree.FindAll($TS::Descendants, (Cond-Type $CT::TreeItem)) | Where-Object { $_.Current.Name -eq "マイタスク" })[0]
    $sp2 = $null
    if ($g -and $g.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$sp2)) { $sp2.ScrollIntoView(); Start-Sleep -Milliseconds 600 }
    $gr = $g.Current.BoundingRectangle; $winR = (Get-Root).Current.BoundingRectangle
    Check "V-124a" ($gr.Height -gt 0 -and $gr.Y -ge $winR.Y -and ($gr.Y + $gr.Height) -le ($winR.Y + $winR.Height)) "タグが 24 個で高さが小さくても、グループがウィンドウ内に見える位置へスクロールできる: Y=$($gr.Y) 高さ $($gr.Height)(ウィンドウ $($winR.Y)〜$($winR.Y + $winR.Height))"
    Check "V-124b" ($g -ne $null -and -not $g.Current.IsOffscreen) "グループ「マイタスク」を一覧から探せる(左ペインがスクロールできる)"
    $set = Find-El -Name "設定" -Type $CT::Button -Timeout 2
    $win2 = (Get-Root).Current.BoundingRectangle
    Check "V-124c" ($set -ne $null -and ($set.Current.BoundingRectangle.Y + $set.Current.BoundingRectangle.Height) -le ($win2.Y + $win2.Height + 2)) "設定ボタンが下に固定されて見える: Y=$($set.Current.BoundingRectangle.Y)"
    $null = Shot "N3-leftpane-small"
    # ツリーのグループを選べる
    if ($g) { Select-El $g; Start-Sleep -Milliseconds 700 }
    Check "V-124d" ((Header-Text) -like "*マイタスク*") "小さい高さでもグループを選べる: $(Header-Text)"
    # 設定ダイアログのスクロール(右端に余白)
    Open-Settings
    $null = Shot "N3-settings-small"
    Close-Settings
    Resize 1500 950
}
catch { Check "N3-script-error" $false $_.Exception.Message; $null = Shot "N3-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N3.txt")



