# v0.9.0(M10): 一覧の複数選択・一括操作・複数行の貼り付け(V-089〜V-092)。新しいデータ(fresh)で起動して始める。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

# Ctrl を押しながらクリック(複数選択に加える / 外す)
function Ctrl-Click($el) {
    [UiNative]::keybd_event(0x11, 0, 0, 0); Start-Sleep -Milliseconds 80
    Click-El $el
    [UiNative]::keybd_event(0x11, 0, 2, 0); Start-Sleep -Milliseconds 500
}
function Shift-Click($el) {
    [UiNative]::keybd_event(0x10, 0, 0, 0); Start-Sleep -Milliseconds 80
    Click-El $el
    [UiNative]::keybd_event(0x10, 0, 2, 0); Start-Sleep -Milliseconds 500
}
function Bulk-Title { $e = Find-El -Id "BulkTitleText" -Timeout 1; if ($e -and -not $e.Current.IsOffscreen) { return $e.Current.Name } else { return "" } }
function Bulk-Button([string]$name) { return Find-El -Name $name -Type $CT::Button -Timeout 2 }
function Row-Joined([string]$title) { return ((Row-Texts $title) -join " ") }
function Set-ClipboardText([string]$text) {
    [System.Windows.Forms.Clipboard]::SetText($text)
}

try {
    $null = Start-TestApp -Name i -Fresh
    Focus-App
    Select-Section "未分類" 0
    foreach ($t in "T1", "T2", "T3", "T4", "T5", "T6") { Add-Task $t }
    Check "I-setup" ((Task-Titles).Count -eq 6) "T1〜T6 を作成: $((Task-Titles) -join ',')"

    # ── 複数選択(V-089) ──
    Select-Task "T1"
    Check "V-089a" ((Detail-Visible) -and (Bulk-Title) -eq "") "1 件選択: 通常の詳細が出る(一括操作は出ない)"
    Ctrl-Click (Find-TaskRow "T3")
    Check "V-089b" ((Bulk-Title) -eq "2 件を選択中") "Ctrl+クリックで 2 件選択: 「$(Bulk-Title)」"
    Check "V-089c" (-not (Detail-Visible)) "2 件以上では、個別の詳細(タイトル欄)は出ない"
    Ctrl-Click (Find-TaskRow "T5")
    Check "V-089d" ((Bulk-Title) -eq "3 件を選択中") "もう 1 件追加して 3 件: 「$(Bulk-Title)」"
    Ctrl-Click (Find-TaskRow "T5")
    Check "V-089e" ((Bulk-Title) -eq "2 件を選択中") "Ctrl+クリックで外すと 2 件に戻る: 「$(Bulk-Title)」"
    $null = Shot "I1-bulk-panel"

    # 範囲選択(Shift)
    Select-Task "T2"
    Shift-Click (Find-TaskRow "T4")
    Check "V-089f" ((Bulk-Title) -eq "3 件を選択中") "Shift+クリックの範囲選択(T2〜T4): 「$(Bulk-Title)」"

    # Esc で解除
    Send-Keys "{ESC}"
    Check "V-089g" ((Bulk-Title) -eq "") "Esc で選択を解除すると一括操作パネルが消える"

    # ── 一括の完了・未完了(V-090) ──
    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T3")
    Invoke-El (Bulk-Button "選択を完了にする"); Start-Sleep -Milliseconds 1000
    Check "V-090a" (((Row-Joined "T1") -match "完了") -and ((Row-Joined "T3") -match "完了") -and -not ((Row-Joined "T2") -match "完了")) "T1・T3 だけが完了になる: T1=$(Row-Joined 'T1') / T2=$(Row-Joined 'T2')"
    Check "V-090b" ((Bulk-Title) -eq "") "操作後は選択が外れ、一括操作パネルが閉じる(一覧が作り直される)"

    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T3"); Ctrl-Click (Find-TaskRow "T2")
    Invoke-El (Bulk-Button "選択を未完了に戻す"); Start-Sleep -Milliseconds 1000
    Check "V-090c" (-not ((Row-Joined "T1") -match "完了") -and -not ((Row-Joined "T3") -match "完了")) "未完了に戻すと T1・T3 が未着手に戻る(T2 は未完了のまま変わらない)"

    # フラグ
    Select-Task "T2"; Ctrl-Click (Find-TaskRow "T4")
    Invoke-El (Bulk-Button "選択にフラグを付ける"); Start-Sleep -Milliseconds 1000
    $flagged = @(Task-Rows | Where-Object { ($_.FindAll($TS::Descendants, (Cond-Type $CT::Button)) | Where-Object { $_.Current.Name -eq "フラグ" }) -ne $null }).Count
    Select-View "フラグ付き"; Start-Sleep -Milliseconds 800
    Check "V-090d" (((Task-Titles) -contains "T2") -and ((Task-Titles) -contains "T4") -and (Task-Titles).Count -eq 2) "フラグ付きビューに T2・T4: $((Task-Titles) -join ',')"
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 600

    # 今日のタスク
    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T6")
    Invoke-El (Bulk-Button "選択を今日のタスクにする"); Start-Sleep -Milliseconds 1000
    Check "V-090e" (((Row-Joined "T1") -match "☀ 今日") -and ((Row-Joined "T6") -match "☀ 今日")) "一括で今日のタスクにすると行に「☀ 今日」: T1=$(Row-Joined 'T1')"

    # 別のセクションへ移動
    Add-Section "マイタスク" "移動先"
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 600
    Select-Task "T5"; Ctrl-Click (Find-TaskRow "T6")
    Invoke-El (Bulk-Button "選択を別のセクションへ移動"); Start-Sleep -Milliseconds 800
    $combo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "移動先のセクション" })[0]
    Check "V-090f" ($combo -ne $null) "移動先のダイアログが開く(選択件数入りのタイトル)"
    if ($combo) {
        Pick-ComboItem $combo "マイタスク / 移動先"
        Press-Dialog "移動"; Start-Sleep -Milliseconds 1000
        Check "V-090g" (-not ((Task-Titles) -contains "T5") -and -not ((Task-Titles) -contains "T6")) "移動した 2 件が元のセクションから消える"
        Select-Section "移動先" 0; Start-Sleep -Milliseconds 700
        Check "V-090h" (((Task-Titles) -contains "T5") -and ((Task-Titles) -contains "T6")) "移動先に T5・T6 がある(選択した順): $((Task-Titles) -join ',')"
        Select-Section "未分類" 0; Start-Sleep -Milliseconds 600
    }

    # 右クリックのメニュー
    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T2")
    Click-El (Find-TaskRow "T2") -Right; Start-Sleep -Milliseconds 700
    Check "V-090i" ((Find-El -Name "選択した 2 件を削除…" -Type $CT::MenuItem -Timeout 2) -ne $null) "選択した行の右クリックに「選択した 2 件を…」のメニューが出る"
    $null = Shot "I1-bulk-menu"
    Send-Keys "{ESC}"; Start-Sleep -Milliseconds 400

    # 削除(確認ダイアログ → キャンセル → 削除)
    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T2")
    Invoke-El (Bulk-Button "選択を削除"); Start-Sleep -Milliseconds 800
    Check "V-090j" (Visible-Contains "2 件のタスク") "削除の確認ダイアログに件数が出る"
    Press-Dialog "キャンセル"; Start-Sleep -Milliseconds 600
    Check "V-090k" (((Task-Titles) -contains "T1") -and ((Task-Titles) -contains "T2")) "キャンセルすると削除されない"
    Select-Task "T1"; Ctrl-Click (Find-TaskRow "T2")
    Invoke-El (Bulk-Button "選択を削除"); Start-Sleep -Milliseconds 800
    Press-Dialog "削除"; Start-Sleep -Milliseconds 1000
    Check "V-090l" (-not ((Task-Titles) -contains "T1") -and -not ((Task-Titles) -contains "T2") -and ((Task-Titles) -contains "T3")) "削除を確定すると T1・T2 が消える: $((Task-Titles) -join ',')"

    # ── キーボード(V-091): Ctrl+A、Space、Delete ──
    Select-Task "T3"
    $list = Find-El -Id "TaskList"
    Send-Keys "^a"; Start-Sleep -Milliseconds 600
    $n = (Task-Titles).Count
    Check "V-091a" ((Bulk-Title) -eq "$n 件を選択中") "Ctrl+A で全件を選択: 「$(Bulk-Title)」(一覧 $n 件)"
    Send-Keys " "; Start-Sleep -Milliseconds 1000
    $allDone = (@(Task-Titles | ForEach-Object { (Row-Joined $_) -match "完了" } | Where-Object { $_ }).Count -eq $n)
    Check "V-091b" $allDone "Space で選択全体が完了になる(選択が 1 件に戻らない)"
    Select-Task "T3"; Send-Keys "^a"; Start-Sleep -Milliseconds 500
    Send-Keys " "; Start-Sleep -Milliseconds 1000
    $noneDone = (@(Task-Titles | ForEach-Object { (Row-Joined $_) -match "完了" } | Where-Object { $_ }).Count -eq 0)
    Check "V-091c" $noneDone "もう一度 Space(すべて完了済み)で、選択全体が未完了に戻る"
    Select-Task "T3"; Send-Keys "^a"; Start-Sleep -Milliseconds 500
    Send-Keys "{DELETE}"; Start-Sleep -Milliseconds 800
    Check "V-091d" (Visible-Contains "$n 件のタスク") "Delete で選択全体の削除確認が出る(件数: $n)"
    Press-Dialog "削除"; Start-Sleep -Milliseconds 1000
    Check "V-091e" ((Task-Titles).Count -eq 0) "確定すると全件が消える"

    # ── 複数行の貼り付け(V-092) ──
    Set-ClipboardText "親A`r`n  子A1`r`n  子A2`r`n- 親B`r`n`r`n* [ ] 親C"
    $box = Find-El -Id "QuickAddBox"; Focus-App; $box.SetFocus(); Start-Sleep -Milliseconds 300
    Send-Keys "^v"; Start-Sleep -Milliseconds 1200
    Check "V-092a" (Visible-Contains "3 件のタスクを追加しますか") "複数行の貼り付けで確認ダイアログ(3 件): "
    Check "V-092b" (Visible-Contains "サブタスク 2 件を含む") "サブタスクの件数が出る"
    $null = Shot "I1-paste-dialog"
    Press-Dialog "追加"; Start-Sleep -Milliseconds 1200
    Check "V-092c" ((Task-Titles) -join "," -eq "親A,親B,親C") "親A・親B・親C が追加される(記号・空行は除かれる): $((Task-Titles) -join ',')"
    Select-Task "親A"; Start-Sleep -Milliseconds 800
    $subList = Find-El -Id "SubtaskList"
    $subChecks = @($subList.FindAll($TS::Descendants, (Cond-Type $CT::CheckBox)))
    $subEdits = @($subList.FindAll($TS::Descendants, (Cond-Type $CT::Edit)) | ForEach-Object { Get-Value $_ })
    Check "V-092d" ($subChecks.Count -eq 2 -and ($subEdits -contains "子A1") -and ($subEdits -contains "子A2")) "親A のサブタスクに 子A1・子A2 が入る: $($subEdits -join ',')"

    # 1 行だけの貼り付けは通常の貼り付け
    Set-ClipboardText "単発の貼り付け`r`n"
    $box = Find-El -Id "QuickAddBox"; Focus-App; $box.SetFocus(); Start-Sleep -Milliseconds 300
    Send-Keys "^v"; Start-Sleep -Milliseconds 900
    Check "V-092e" (-not (Visible-Contains "追加しますか") -and (Get-Value (Find-El -Id "QuickAddBox")) -eq "単発の貼り付け") "1 行だけは確認なしで入力欄に入る: 「$(Get-Value (Find-El -Id 'QuickAddBox'))」"
    $null = Shot "I1-end"
}
catch { Check "I1-script-error" $false $_.Exception.Message; $null = Shot "I1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-I1.txt")
