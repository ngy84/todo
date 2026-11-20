# v0.11.0(M12): テーマ(モード・配色)・グループの色(V-097〜V-099)。新しいデータ(fresh)で起動して始める。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。ピクセルの色で確認する(ウィンドウは固定位置に置く)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

# 配色の期待値(ThemeRules.Resolve と同じ。ライト / ダーク)
$Palette = @{
    "スタンダード" = @{ L = @("#FFFFFF", "#F3F3F3"); D = @("#202020", "#2A2A2A") }
    "ウォーム"   = @{ L = @("#FBF6EE", "#F4EAD9"); D = @("#2A2420", "#352D26") }
    "クール"     = @{ L = @("#F1F6FB", "#E2EDF8"); D = @("#1B232C", "#232E39") }
    "ミント"     = @{ L = @("#F0F8F4", "#DFF0E7"); D = @("#1B2723", "#22312B") }
    "ラベンダー" = @{ L = @("#F6F3FB", "#EAE3F6"); D = @("#252030", "#2E2840") }
    "スレート"   = @{ L = @("#E8ECF0", "#D9E0E7"); D = @("#1E242B", "#262E37") }
}
function Hex([string]$h) { $s = $h.TrimStart('#'); return @([Convert]::ToInt32($s.Substring(0,2),16), [Convert]::ToInt32($s.Substring(2,2),16), [Convert]::ToInt32($s.Substring(4,2),16)) }
function Close-To($px, [string]$hex, [int]$tol = 6) { return -not (Pixels-Differ $px (Hex $hex) $tol) }
function Px($rel) { $w = (Get-Root).Current.BoundingRectangle; return Pixel-At ([int]($w.X + $rel[0])) ([int]($w.Y + $rel[1])) }

# 見る場所(ウィンドウ左上からの距離)。中央ペインの空き・左ペインの空き・タイトルバーの空き
$PT_PAGE = @(700, 700); $PT_NAV = @(120, 700); $PT_TITLE = @(700, 14)

function Open-Settings { Invoke-El (Find-El -Name "設定" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 900 }
function Close-Settings { Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800 }
function Set-Theme([string]$mode, [string]$preset) {
    Open-Settings
    if ($mode) { Pick-ComboItem (@(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "テーマ" })[0]) $mode }
    if ($preset) { Pick-ComboItem (@(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "配色" })[0]) $preset }
    Close-Settings
}

try {
    $null = Start-TestApp -Name m -Fresh
    Focus-App

    # ── 既定(V-097a) ──
    Open-Settings
    $modeCombo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "テーマ" })[0]
    $presetCombo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "配色" })[0]
    Check "V-097a" (($modeCombo -ne $null) -and ($presetCombo -ne $null)) "設定画面に「テーマ」「配色」の選択がある"
    $null = Shot "K1-settings"
    Close-Settings

    # ── ライトで 6 種(V-097b・V-098a) ──
    Set-Theme "ライト" "スタンダード"
    foreach ($name in "スタンダード", "ウォーム", "クール", "ミント", "ラベンダー", "スレート") {
        if ($name -ne "スタンダード") { Set-Theme $null $name }
        $e = $Palette[$name].L
        $page = Px $PT_PAGE; $nav = Px $PT_NAV
        Check "V-097b-$name" ((Close-To $page $e[0]) -and (Close-To $nav $e[1])) "ライト/${name}: 背景 $($page -join ',') ≈ $($e[0]) / 左ペイン $($nav -join ',') ≈ $($e[1])"
        if ($name -ne "スタンダード") {
            $title = Px $PT_TITLE
            Check "V-101-$name" (Close-To $title $e[1]) "ライト/${name}: タイトルバーが左ペインと同じ色 $($title -join ',') ≈ $($e[1])"
        }
        $null = Shot "K1-light-$name"
    }

    # ── ダークで 6 種 ──
    Set-Theme "ダーク" "スタンダード"
    foreach ($name in "スタンダード", "ウォーム", "クール", "ミント", "ラベンダー", "スレート") {
        if ($name -ne "スタンダード") { Set-Theme $null $name }
        $e = $Palette[$name].D
        $page = Px $PT_PAGE; $nav = Px $PT_NAV
        Check "V-097c-$name" ((Close-To $page $e[0]) -and (Close-To $nav $e[1] 10)) "ダーク/${name}: 背景 $($page -join ',') ≈ $($e[0]) / 左ペイン $($nav -join ',') ≈ $($e[1])"
        if ($name -ne "スタンダード") {
            $title = Px $PT_TITLE
            Check "V-101d-$name" (Close-To $title $e[1] 10) "ダーク/${name}: タイトルバー $($title -join ',') ≈ $($e[1])"
        }
        $null = Shot "K1-dark-$name"
    }

    # ── 保存と再起動(V-097d) ──
    Set-Theme "ダーク" "ラベンダー"
    Stop-TestApp; Start-Sleep -Milliseconds 1200
    $null = Start-TestApp -Name m; Focus-App; Start-Sleep -Milliseconds 800
    $page = Px $PT_PAGE
    Check "V-097d" (Close-To $page $Palette["ラベンダー"].D[0]) "再起動後もダーク/ラベンダー: 背景 $($page -join ',')"
    Open-Settings
    $modeCombo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "テーマ" })[0]
    $presetCombo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "配色" })[0]
    $sel1 = Combo-Selected $modeCombo
    $sel2 = Combo-Selected $presetCombo
    Check "V-097e" (($sel1 -match "ダーク") -and ($sel2 -match "ラベンダー")) "設定画面の選択が保存されている: $sel1 / $sel2"
    Close-Settings

    # ── 文字が読める(V-098b): ダーク/ラベンダーの一覧の文字と背景の差 ──
    Select-Section "未分類" 0; Add-Task "読めるか"; Start-Sleep -Milliseconds 600
    $null = Shot "K1-dark-lavender-task"

    # ── システムに従うに戻す(V-097f) ──
    Set-Theme "システムに従う" "スタンダード"
    $sys = Px $PT_PAGE
    Check "V-097f" ((Close-To $sys "#FFFFFF") -or (Close-To $sys "#202020")) "システムに従う + スタンダード: 背景はシステムのライト/ダーク: $($sys -join ',')"

    # ── グループの色(V-099) ──
    Set-Theme "ライト" "スタンダード"
    Click-El (Find-TreeItem "マイタスク") -Right; Start-Sleep -Milliseconds 700
    Check "V-099a" ((Find-El -Name "色を変更…" -Type $CT::MenuItem -Timeout 2) -ne $null) "グループのメニューに「色を変更…」"
    Click-MenuItem "色を変更…"; Start-Sleep -Milliseconds 900
    $chips = @(Find-All $CT::ListItem | Where-Object { $_.Current.Name -in @("グレー", "レッド", "オレンジ", "イエロー", "グリーン", "ティール", "ブルー", "パープル", "ピンク") })
    Check "V-099b" ($chips.Count -eq 9) "色の選択肢が 9 つ: $($chips.Count)"
    $null = Shot "K1-color-dialog"
    $blue = $chips | Where-Object { $_.Current.Name -eq "ブルー" } | Select-Object -First 1
    if ($blue) { Click-El $blue; Start-Sleep -Milliseconds 500 }
    Press-Dialog "OK"; Start-Sleep -Milliseconds 1000
    # 色丸(●)の位置: マイタスクの行の左側
    $row = Find-TreeItem "マイタスク"; $rr = $row.Current.BoundingRectangle
    $found = $false; $best = $null
    for ($x = [int]$rr.X; $x -lt [int]$rr.X + 120; $x += 2) {
        for ($y = [int]($rr.Y + $rr.Height / 2) - 8; $y -le [int]($rr.Y + $rr.Height / 2) + 8; $y += 2) {
            $px = Pixel-At $x $y
            if (-not (Pixels-Differ $px (Hex "#2F7BE0") 30)) { $found = $true; $best = $px }
        }
    }
    Check "V-099c" $found "グループ「マイタスク」の色丸がブルー(#2F7BE0)に変わる: $($best -join ',')"
    $null = Shot "K1-group-blue"
    # 未分類の色は変えられない(メニューに「色を変更…」なし)
    Click-El (Find-TreeItem "📥 未分類") -Right; Start-Sleep -Milliseconds 700
    Check "V-099d" ((Find-El -Name "色を変更…" -Type $CT::MenuItem -Timeout 1) -eq $null) "未分類のメニューに「色を変更…」は無い"
    Send-Keys "{ESC}"; Start-Sleep -Milliseconds 500
    # 再起動後も保たれる
    Stop-TestApp; Start-Sleep -Milliseconds 1200
    $null = Start-TestApp -Name m; Focus-App; Start-Sleep -Milliseconds 1000
    $row = Find-TreeItem "マイタスク"; $rr = $row.Current.BoundingRectangle
    $found = $false
    for ($x = [int]$rr.X; $x -lt [int]$rr.X + 120; $x += 2) {
        for ($y = [int]($rr.Y + $rr.Height / 2) - 8; $y -le [int]($rr.Y + $rr.Height / 2) + 8; $y += 2) {
            if (-not (Pixels-Differ (Pixel-At $x $y) (Hex "#2F7BE0") 30)) { $found = $true }
        }
    }
    Check "V-099e" $found "再起動後も色丸がブルーのまま"
}
catch { Check "K1-script-error" $false $_.Exception.Message; $null = Shot "K1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-K1.txt")
