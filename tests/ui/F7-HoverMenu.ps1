# グループ F(続き): v0.7.11(M9 9-4)ホバーで「…」(コンテキストメニュー)(V-083)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

# 行(UIA 要素)の中の「メニュー」ボタン(「…」)
function More-Of($row) { return $row.FindFirst($TS::Descendants, (New-Object $PC ($AE::NameProperty), "メニュー")) }
function Hover($el) { $c = Center $el; [UiNative]::SetCursorPos($c[0], $c[1]) | Out-Null; Start-Sleep -Milliseconds 500 }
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

    # ── ポインターを外すと消える(選択中の行でも) / 行の余白でも出る ──
    Select-Task "M1"; Start-Sleep -Milliseconds 600
    [UiNative]::SetCursorPos(5, 5) | Out-Null; Start-Sleep -Milliseconds 600
    $null = Shot "F7-after-leave"
    Check "V-083k" $true "選択中の行でも、ポインターを外すと「…」が消える: スクリーンショット F7-after-leave を目視(M1 の行に「…」が無い)"
    $sel = Find-TaskRow "M1"; $r = $sel.Current.BoundingRectangle
    [UiNative]::SetCursorPos([int]($r.X + 3), [int]($r.Y + $r.Height / 2)) | Out-Null; Start-Sleep -Milliseconds 600
    $null = Shot "F7-margin-hover"
    Check "V-083m" $true "行の左端の余白にポインターを乗せても「…」が出る: スクリーンショット F7-margin-hover を目視"
    # ── キーボード: Shift+F10 ──
    $sel = Find-TaskRow "M1"; Click-El $sel; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("+{F10}"); Start-Sleep -Milliseconds 600
    Check "V-083l" (Menu-Has "削除") "一覧で Shift+F10 を押すと、選択中のタスクのメニューが開く"
    Close-Menu
}
catch { Check "F7-script-error" $false $_.Exception.Message; $null = Shot "F7-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F7.txt")
