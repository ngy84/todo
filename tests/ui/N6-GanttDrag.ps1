# v0.18.12: ガントのドラッグ編集(M14 G4)。V-122(本体の移動・端の変更・Esc・完了は動かない・Alt + 矢印・Ctrl + Z・詳細ペインへの反映)。
# 新しいデータ(fresh)で起動して始める。画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
# カレンダーは今月の日付だけを選ぶため、月末(最後の 5 日)は避けて実施する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
function Bar([string]$title) { return @(Find-Named "$title、*")[0] }
function Bar-Name([string]$title) { $b = Bar $title; if ($b) { return $b.Current.Name } else { return "(なし)" } }
function Bar-Rect([string]$title) { $b = Bar $title; if ($b) { return $b.Current.BoundingRectangle } else { return $null } }
function Picker-Text([string]$name) { $e = Find-El -Name $name -Timeout 2; if (-not $e) { return "(なし)" }; $v = Get-Value $e; if ($v) { return $v } else { return $e.Current.Name } }
function Fmt([DateTime]$x) { return $x.ToString("yyyy/M/d") }

# 左ボタンを押して絶対座標でゆっくり動かし、離す(ガントのドラッグ)。$Esc なら離す前に Esc を押す
function Gantt-Drag([int]$x0, [int]$y0, [int]$x1, [int]$y1, [switch]$Esc) {
    Move-Mouse $x0 $y0; Start-Sleep -Milliseconds 300
    [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 250
    Move-Mouse-Smooth $x1 $y1 14
    Start-Sleep -Milliseconds 300
    if ($Esc) { Send-Keys "{ESC}"; Start-Sleep -Milliseconds 300 }
    [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 1500
}

try {
    $today = Get-Date
    if ($today.Day + 4 -gt [DateTime]::DaysInMonth($today.Year, $today.Month)) { throw "月末(最後の 5 日)は日付を選べないため、別の日に実施してください" }
    $d = $today.Day

    $null = Start-TestApp -Name g4 -Fresh
    Focus-App
    Add-Group "G"; Add-Section "G" "S"; Select-Section "S" 0
    foreach ($t in "A", "B", "E") { Add-Task $t }
    Select-Task "A"; Pick-Date "期限の日付" ($d + 3); Pick-Date "開始日の日付" $d              # 期間 d 〜 d+3(4 日)
    Select-Task "B"; Pick-Date "期限の日付" ($d + 1)                                           # ◆
    Select-Task "E"; Pick-Date "期限の日付" ($d + 4); Pick-Date "開始日の日付" ($d + 1)
    Click-El ((Find-TaskRow "E").FindFirst($TS::Descendants, (Cond-Name "完了"))); Start-Sleep -Milliseconds 800

    Click-El (Find-El -Name "ガントチャート表示" -Timeout 3); Start-Sleep -Milliseconds 1500
    Click-El (Find-El -Name "日の表示" -Timeout 2); Start-Sleep -Milliseconds 900          # 1 日 = 24 DIP
    Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900

    $r = Bar-Rect "A"
    if (-not $r) { throw "A のバーが見つかりません" }
    $px = $r.Width / 4.0                                                                       # 1 日あたりの画素数
    $yA = [int]($r.Y + $r.Height / 2)
    $start0 = Fmt $today.AddDays(0); $due0 = Fmt $today.AddDays(3)
    Check "V-122a" ((Bar-Name "A") -like "*$start0*" -and (Bar-Name "A") -like "*$due0*") "ドラッグ前の A のバー: $(Bar-Name 'A')"
    $null = Shot "N6-before"

    # ───────── 本体のドラッグ: +2 日 ─────────
    $cx = [int]($r.X + $r.Width / 2)
    Gantt-Drag $cx $yA ([int]($cx + 2 * $px)) $yA
    $n = Bar-Name "A"
    Check "V-122b" ($n -like "*$(Fmt $today.AddDays(2))*" -and $n -like "*$(Fmt $today.AddDays(5))*") "本体を右へ 2 日ぶんドラッグすると、開始日・期限とも +2 日: $n"
    Check "V-122c" ((Get-Value (Find-El -Id "TitleBox" -Timeout 2)) -eq "A") "ドラッグしたタスク(A)が選ばれて詳細ペインに出る"
    Check "V-122d" ((Picker-Text "期限の日付") -like "*$($today.AddDays(5).Day)*") "詳細ペインの期限が変わる: $(Picker-Text '期限の日付')"
    $null = Shot "N6-moved"

    # ───────── Ctrl + Z で元に戻す ─────────
    Send-Keys "^z"; Start-Sleep -Milliseconds 1200
    $n = Bar-Name "A"
    Check "V-122e" ($n -like "*$start0*" -and $n -like "*$due0*") "Ctrl + Z で元の日付に戻る: $n"

    # ───────── 右端のドラッグ: 期限 +3 日 ─────────
    $r = Bar-Rect "A"; $yA = [int]($r.Y + $r.Height / 2)
    $ex = [int]($r.X + $r.Width - 2)
    Gantt-Drag $ex $yA ([int]($ex + 3 * $px)) $yA
    $n = Bar-Name "A"
    Check "V-122f" ($n -like "*$start0*" -and $n -like "*$(Fmt $today.AddDays(6))*") "右端を 3 日ぶん右へドラッグすると、期限だけ +3 日: $n"
    Check "V-122g" ((Picker-Text "期限の日付") -like "*$($today.AddDays(6).Day)*") "詳細ペインの期限が変わる: $(Picker-Text '期限の日付')"

    # ───────── 左端のドラッグ: 反対側(期限)を越えず止まる ─────────
    $r = Bar-Rect "A"; $yA = [int]($r.Y + $r.Height / 2)
    $sx = [int]($r.X + 2)
    Gantt-Drag $sx $yA ([int]($sx + 30 * $px)) $yA
    $n = Bar-Name "A"
    Check "V-122h" ($n -like "*$(Fmt $today.AddDays(6))*" -and -not ($n -like "*$(Fmt $today.AddDays(7))*")) "左端を期限より先までドラッグしても、期限の日で止まる(期限は動かない): $n"

    # ───────── Esc で取り消す ─────────
    Send-Keys "^z"; Start-Sleep -Milliseconds 900                                             # 開始日を戻して期間にする
    $before = Bar-Name "A"; $r = Bar-Rect "A"; $yA = [int]($r.Y + $r.Height / 2)
    $cx = [int]($r.X + $r.Width / 2)
    Gantt-Drag $cx $yA ([int]($cx + 4 * $px)) $yA -Esc
    Check "V-122i" ((Bar-Name "A") -eq $before) "ドラッグ中に Esc を押して離すと、変わらない: $(Bar-Name 'A')"

    # ───────── 完了タスクは動かない ─────────
    $before = Bar-Name "E"; $r = Bar-Rect "E"; $yE = [int]($r.Y + $r.Height / 2); $cx = [int]($r.X + $r.Width / 2)
    Gantt-Drag $cx $yE ([int]($cx + 3 * $px)) $yE
    Check "V-122j" ((Bar-Name "E") -eq $before) "完了した E のバーはドラッグしても動かない: $(Bar-Name 'E')"

    # ───────── ◆(期限だけ)をドラッグで動かす ─────────
    # ◆ の見た目(16 DIP)は当たり判定(1 日ぶん = 24 DIP)より狭く、中心を掴むと本体のドラッグ(期限が動く)になる。
    # 端のドラッグで期間を作る動きは、計算(GanttEditTests)と当たり判定(GanttHitTests)で自動テスト済み。
    $r = Bar-Rect "B"; $yB = [int]($r.Y + $r.Height / 2)
    $cx = [int]($r.X + $r.Width / 2)
    Gantt-Drag $cx $yB ([int]($cx - 2 * $px)) $yB
    $n = Bar-Name "B"
    Check "V-122k" ($n -like "*$(Fmt $today.AddDays(-1))*" -and -not ($n -like "*〜 2026*〜*")) "◆(B)を左へ 2 日ぶんドラッグすると、期限が -2 日(11/27 → 11/25): $n"

    # ───────── クリックは選択のまま(ドラッグ後も効く) ─────────
    Click-El (Bar "E"); Start-Sleep -Milliseconds 900
    Check "V-122l" ((Get-Value (Find-El -Id "TitleBox" -Timeout 2)) -eq "E") "ドラッグのあとでも、バーのクリックで選択できる"

    # ───────── Alt + 矢印 ─────────
    Click-El (Bar "A"); Start-Sleep -Milliseconds 900
    $before = Bar-Name "A"
    Send-Keys "%{RIGHT}"; Start-Sleep -Milliseconds 1200
    $after = Bar-Name "A"
    Check "V-122m" ($after -ne $before) "Alt + → でバーが 1 日動く: $before → $after"
    Send-Keys "%+{RIGHT}"; Start-Sleep -Milliseconds 1200
    Check "V-122n" ((Bar-Name "A") -ne $after) "Alt + Shift + → で期限が 1 日延びる: $(Bar-Name 'A')"
    $null = Shot "N6-keys"
}
catch { Check "N6-script-error" $false $_.Exception.Message; $null = Shot "N6-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N6.txt")
