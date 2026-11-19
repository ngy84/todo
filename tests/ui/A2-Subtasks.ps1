# グループ A(続き): 詳細ペイン・ステータス・サブタスク(V-001・V-004・V-005)。A-Hierarchy.ps1 で起動したアプリに続けて操作する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    Focus-App
    Select-Task "要件整理"
    Check "A-detail" ((Detail-Visible) -and ((Get-Value (Find-El -Id "TitleBox")) -eq "要件整理")) "タスク選択で詳細ペインにタイトルが表示される"

    # ステータス: 既定の 3 つ(V-001)
    $combo = Find-El -Id "StatusCombo"
    Click-El $combo
    $opts = Get-VisibleTexts
    Check "V-001c" (($opts -contains "未着手") -and ($opts -contains "進行中") -and ($opts -contains "完了")) "既定ステータス(未着手/進行中/完了)がコンボに出る"
    $inProgress = Find-El -Name "進行中" -Type $CT::Text -Timeout 2
    # 開いたドロップダウン内の「進行中」を選択
    $item = $null
    foreach ($e in (Find-All $CT::ListItem)) { if ($e.Current.Name -eq "進行中" -or ($e.FindFirst($TS::Descendants, (Cond-Name "進行中")) -ne $null)) { $item = $e; break } }
    if ($item) { Click-El $item } else { Click-El $inProgress }
    Start-Sleep -Milliseconds 700
    $texts = Row-Texts "要件整理"
    Check "A-status-change" (($texts -join " ") -match "進行中") "ステータス変更が一覧に反映される: $($texts -join '/')"

    # サブタスク追加・進捗(V-004)
    $sub = Find-El -Id "SubtaskAddBox"
    Type-Enter $sub "調査"
    Type-Enter $sub "整理"
    $subList = Find-El -Id "SubtaskList"
    $subChecks = @($subList.FindAll($TS::Descendants, (Cond-Type $CT::CheckBox)))
    Check "V-004a" ($subChecks.Count -eq 2) "サブタスクを 2 件追加: チェックボックス $($subChecks.Count) 個"
    Click-El $subChecks[0]
    Start-Sleep -Milliseconds 700
    $texts = Row-Texts "要件整理"
    Check "V-004b" (($texts -join " ") -match "1/2") "サブタスク 1 件完了で進捗 1/2: $($texts -join '/')"

    # サブタスクに期限・タグ・通知などの入力欄がない(V-004): サブタスク行には CheckBox・Edit(タイトル)・削除ボタンのみ
    $firstRow = $subList.FindFirst($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $kinds = @($firstRow.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.ControlType.ProgrammaticName } | Sort-Object -Unique)
    $extra = @($kinds | Where-Object { $_ -notin @("ControlType.CheckBox", "ControlType.Edit", "ControlType.Button", "ControlType.Text", "ControlType.Group", "ControlType.Custom", "ControlType.Pane") })
    Check "V-004c" ($extra.Count -eq 0) "サブタスク行の部品: $($kinds -join ',')"

    # 全サブタスク完了 → 親は自動完了せず確認のみ(V-005)
    Click-El $subChecks[1]
    Start-Sleep -Milliseconds 900
    $dialog = Find-El -Name "完了にする" -Type $CT::Button -Timeout 3
    Check "V-005a" ($dialog -ne $null) "全サブタスク完了で『タスクも完了にしますか?』の確認が出る"
    $null = Shot "A2-confirm"
    Press-Dialog "キャンセル"
    Start-Sleep -Milliseconds 700
    $texts = Row-Texts "要件整理"
    Check "V-005b" ((($texts -join " ") -notmatch "完了") -and (($texts -join " ") -match "2/2")) "キャンセルすると親は未完了のまま(進捗 2/2): $($texts -join '/')"

    # もう一度: サブタスクを外して付け直し → 「完了にする」で親が完了
    Click-El $subChecks[1]; Start-Sleep -Milliseconds 700
    Click-El $subChecks[1]; Start-Sleep -Milliseconds 900
    if (Find-El -Name "完了にする" -Type $CT::Button -Timeout 3) { Press-Dialog "完了にする" }
    Start-Sleep -Milliseconds 800
    $texts = Row-Texts "要件整理"
    Check "V-005c" (($texts -join " ") -match "完了") "『完了にする』で親が完了になる: $($texts -join '/')"
    $null = Shot "A2-done"
}
catch { Check "A2-script-error" $false $_.Exception.Message; $null = Shot "A2-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-A2.txt")
