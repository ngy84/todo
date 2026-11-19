# グループ C: ステータス管理(V-010・V-011・V-012)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Status-Rows {
    # ダイアログ内の「ステータス名」欄(行ごと)の値
    return @(Find-All $CT::Edit | Where-Object { $_.Current.Name -eq "ステータス名" } | ForEach-Object { Get-Value $_ })
}

function Open-StatusDialog {
    Invoke-El (Find-El -Name "ステータスを管理")
    Start-Sleep -Milliseconds 900
}


try {
    $null = Start-TestApp -Name c -Fresh
    Select-Section "未分類" 0
    foreach ($t in "K1", "K2", "K3") { Add-Task $t }

    Open-StatusDialog
    $rows = Status-Rows
    Check "V-011a" (($rows -join ",") -eq "未着手,進行中,完了") "管理ダイアログに既定の 3 ステータス: $($rows -join ',')"
    $null = Shot "C1-dialog"

    # 追加
    Set-Text (Find-El -Name "新しいステータス名" -Type $CT::Edit) "レビュー"
    Press-Dialog "追加"
    $rows = Status-Rows
    Check "V-011b" (($rows -join ",") -eq "未着手,進行中,完了,レビュー") "ステータスを追加できる: $($rows -join ',')"

    # 名前変更(フォーカスが外れたときに確定)
    $edit = @(Find-All $CT::Edit | Where-Object { $_.Current.Name -eq "ステータス名" })[3]
    Set-Text $edit "レビュー中"
    Focus-App; $edit.SetFocus(); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{TAB}"); Start-Sleep -Milliseconds 1000
    $rows = Status-Rows
    Check "V-011c" (($rows -join ",") -eq "未着手,進行中,完了,レビュー中") "名前変更が反映される: $($rows -join ',')"

    # 並べ替え(レビュー中 を 1 つ上へ → 完了 の前)
    $ups = @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq "上へ" -and $_.Current.IsEnabled })
    Click-El $ups[$ups.Count - 1]
    Start-Sleep -Milliseconds 1000
    $rows = Status-Rows
    Check "V-011d" (($rows -join ",") -eq "未着手,進行中,レビュー中,完了") "並べ替えが反映される: $($rows -join ',')"

    # V-010: 「完了」種別が 1 つだけの状態で、その種別を変更しようとすると拒否される
    $kindCombos = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "種別" })
    Pick-ComboItem $kindCombos[3] "進行中"
    $err = Has-TextLike "*最低 1 つずつ必要です*" 3
    Check "V-010a" $err "最後の『完了』種別は変更できず、エラーが表示される"
    $rows = Status-Rows
    Check "V-010b" (($rows -join ",") -eq "未着手,進行中,レビュー中,完了") "拒否後も一覧は元の状態: $($rows -join ',')"

    Press-Dialog "閉じる"
    Start-Sleep -Milliseconds 800

    # タスクを「レビュー中」にしてから、そのステータスを削除する(V-012)
    Select-Task "K1"; Start-Sleep -Milliseconds 800
    Pick-ComboItem (Find-El -Id "StatusCombo") "レビュー中"
    Check "V-011e" (((Row-Texts "K1") -join " ") -match "レビュー中") "変更したステータス名が詳細のコンボ・一覧に反映される: $((Row-Texts 'K1') -join '/')"

    Open-StatusDialog
    $deleteButtons = @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq "削除" })
    Click-El $deleteButtons[2]                                  # 3 行目 = レビュー中
    Start-Sleep -Milliseconds 700
    $migrate = Find-El -Name "移行先のステータス" -Type $CT::ComboBox -Timeout 3
    Check "V-012a" ($migrate -ne $null) "削除時に移行先を選ぶ UI が出る"
    Pick-ComboItem $migrate "未着手"
    Press-Dialog "削除する"
    Start-Sleep -Milliseconds 1200
    $rows = Status-Rows
    Check "V-012b" (($rows -join ",") -eq "未着手,進行中,完了") "ステータスが削除される: $($rows -join ',')"
    Press-Dialog "閉じる"
    Start-Sleep -Milliseconds 800
    Check "V-012c" (((Row-Texts "K1") -join " ") -match "未着手") "そのステータスのタスクは移行先へ移る: $((Row-Texts 'K1') -join '/')"
    $null = Shot "C1-final"
}
catch { Check "C1-script-error" $false $_.Exception.Message; $null = Shot "C1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-C1.txt")
