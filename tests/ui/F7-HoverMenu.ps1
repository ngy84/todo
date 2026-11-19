# グループ F(続き): v0.7.11(M9 9-4)ホバーで「…」(コンテキストメニュー)(V-083)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

# 行(UIA 要素)の中の「メニュー」ボタン(「…」)
function More-Of($row) { return $row.FindFirst($TS::Descendants, (New-Object $PC ($AE::NameProperty), "メニュー")) }
# 実際の移動としてマウスを動かす(SetCursorPos ではポインターのイベントが発生せず、ホバーが反応しない)
function Hover($el) { $c = Center $el; Move-Mouse-Smooth $c[0] $c[1] 6; Start-Sleep -Milliseconds 400 }
# 「…」が見えているか: ボタンの上端近くの画素と、同じ行の少し左(行の背景)の画素が違えば、ボタンの背景が描かれている
function More-Shown($row) {
    $m = More-Of $row; if (-not $m) { return $false }
    $r = $m.Current.BoundingRectangle
    $center = Pixel-At ([int]($r.X + $r.Width / 2)) ([int]($r.Y + 3))
    $beside = Pixel-At ([int]($r.X - 70)) ([int]($r.Y + 3))
    return (Pixels-Differ $center $beside 6)
}
function Menu-Has([string]$text) { return (Find-El -Name $text -Type $CT::MenuItem -Timeout 1.5) -ne $null }
function Close-Menu { [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 400 }

try {
    $null = Start-TestApp -Name l -Fresh
    Focus-App
    Select-Section "未分類" 0
    Add-Task "M1"; Add-Task "M2"
    Add-Group "G2"
    Select-Section "未分類" 0
    Select-Task "M1"; Start-Sleep -Milliseconds 500
    # タグを 1 つ付ける(タグの行のため)
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit -Timeout 3; Set-Text $edit "T1"; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 900

    # ── タスク行 ──
    $row = Find-TaskRow "M2"; Hover $row
    $more = More-Of $row
    Check "V-083a" ($more -ne $null) "タスク行に「…」(メニュー)ボタンがある"
    Click-El $more; Start-Sleep -Milliseconds 500
    Check "V-083b" ((Menu-Has "削除") -and (Menu-Has "別のセクションへ移動…") -and (Menu-Has "フラグを付ける")) "「…」から、右クリックと同じメニュー(フラグ・移動・削除)が開く"
    Close-Menu
    Click-El $row -Right; Start-Sleep -Milliseconds 500
    Check "V-083c" ((Menu-Has "削除") -and (Menu-Has "別のセクションへ移動…")) "右クリックでも同じメニューが開く"
    Close-Menu

    # フラグを付ける → 「フラグを外す」に変わる
    $row = Find-TaskRow "M2"; Hover $row; Click-El (More-Of $row); Start-Sleep -Milliseconds 500
    Invoke-El (Find-El -Name "フラグを付ける" -Type $CT::MenuItem -Timeout 2); Start-Sleep -Milliseconds 900
    $row = Find-TaskRow "M2"; Hover $row; Click-El (More-Of $row); Start-Sleep -Milliseconds 500
    Check "V-083d" (Menu-Has "フラグを外す") "メニューからフラグを付けると、次回は「フラグを外す」と表示される"
    Close-Menu

    # 削除(確認 → キャンセル)
    $row = Find-TaskRow "M2"; Hover $row; Click-El (More-Of $row); Start-Sleep -Milliseconds 500
    Invoke-El (Find-El -Name "削除" -Type $CT::MenuItem -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-083e" (Dialog-Open) "「…」→ 削除で確認ダイアログが開く"
    Press-Dialog "キャンセル"; Start-Sleep -Milliseconds 500

    # ── グループ・セクション ──
    $g = Find-TreeItem "G2"; Hover $g
    $gm = More-Of $g
    Check "V-083f" ($gm -ne $null) "グループの行に「…」がある"
    Click-El $gm; Start-Sleep -Milliseconds 500
    Check "V-083g" ((Menu-Has "セクションを追加") -and (Menu-Has "名前を変更") -and (Menu-Has "上へ") -and (Menu-Has "下へ") -and (Menu-Has "削除")) "グループの「…」: セクションを追加・名前変更・上へ・下へ・削除"
    Close-Menu
    $s = Find-TreeItem "未分類" 0; Hover $s
    $sm = More-Of $s
    Click-El $sm; Start-Sleep -Milliseconds 500
    Check "V-083h" ((Menu-Has "名前を変更") -and -not (Menu-Has "セクションを追加")) "セクションの「…」: 名前変更・上へ・下へ・削除(「セクションを追加」は出ない)"
    Close-Menu

    # ── タグ ──
    $list = Find-El -Name "タグで絞り込み" -Timeout 2
    $tagRow = $list.FindFirst($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)
    Hover $tagRow
    $tm = More-Of $tagRow
    Check "V-083i" ($tm -ne $null) "タグの行に「…」がある"
    Click-El $tm; Start-Sleep -Milliseconds 500
    Check "V-083j" ((Menu-Has "名前を変更") -and (Menu-Has "削除")) "タグの「…」: 名前変更・削除"
    Close-Menu

    # ── ホバーで出る / 外すと消える(選択中の行でも) / 行の余白でも出る(画素で判定) ──
    Select-Task "M1"; Start-Sleep -Milliseconds 600
    $sel = Find-TaskRow "M1"; $sr = $sel.Current.BoundingRectangle; $sy = [int]($sr.Y + $sr.Height / 2)
    Move-Mouse-Smooth ([int]($sr.X + 300)) $sy 6; Start-Sleep -Milliseconds 400
    Check "V-083n" (More-Shown $sel) "ホバー中の行には「…」(ボタンの背景)が描かれている"
    Move-Mouse-Smooth ([int]($sr.X + 300)) ([int]($sr.Y + $sr.Height * 3)) 6; Start-Sleep -Milliseconds 400   # 下の空き領域へ
    Check "V-083k" (-not (More-Shown $sel)) "選択中の行でも、ポインターが外れると「…」が消える"
    Move-Mouse-Smooth ([int]($sr.X + 3)) $sy 6; Start-Sleep -Milliseconds 400
    Check "V-083m" (More-Shown $sel) "行の左端の余白にポインターを乗せても「…」が出る"
    Move-Mouse-Smooth -5 $sy 20; Start-Sleep -Milliseconds 500
    Check "V-083o" (-not (More-Shown $sel)) "ポインターが窓の外へ出ると「…」が消える"
    $null = Shot "F7-after-leave"
    # ── キーボード: Shift+F10 ──
    $sel = Find-TaskRow "M1"; Click-El $sel; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("+{F10}"); Start-Sleep -Milliseconds 600
    Check "V-083l" (Menu-Has "削除") "一覧で Shift+F10 を押すと、選択中のタスクのメニューが開く"
    Close-Menu
}
catch { Check "F7-script-error" $false $_.Exception.Message; $null = Shot "F7-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F7.txt")
