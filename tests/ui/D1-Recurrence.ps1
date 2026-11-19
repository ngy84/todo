# グループ D: 繰り返しタスク(V-032〜V-038)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Open-Recurrence { Invoke-El (Find-El -Name "繰り返しを設定"); Start-Sleep -Milliseconds 1000 }

function Set-Recurrence-Daily([int]$interval = 1) {
    Open-Recurrence
    if ($interval -ne 1) { Set-Text (Num-Edit "間隔") "$interval"; Start-Sleep -Milliseconds 500 }
}

function Complete-Task([string]$title, [int]$Index = 0) {
    $rows = @(Find-All $CT::ListItem | Where-Object { $true })
    $list = Find-El -Id "TaskList"
    $matches = @()
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $t = $row.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t -and $t.Current.Name -eq $title) { $matches += $row }
    }
    $row = $matches[$Index]
    Click-El ($row.FindFirst($TS::Descendants, (Cond-Type $CT::CheckBox)))
    Start-Sleep -Milliseconds 1200
}

function Rows-Of([string]$title) {
    $list = Find-El -Id "TaskList"
    $out = @()
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
        if ($texts.Count -gt 0 -and $texts[0] -eq $title) { $out += ,($texts -join "|") }
    }
    return $out
}

try {
    $null = Start-TestApp -Name d -Fresh
    Select-Section "未分類" 0
    foreach ($t in "R1", "R2", "R3", "R4") { Add-Task $t }

    # ── V-037: 期限が無いと繰り返しは設定できない ──
    Select-Task "R1"; Start-Sleep -Milliseconds 800
    Invoke-El (Find-El -Name "繰り返しを設定"); Start-Sleep -Milliseconds 900
    Check "V-037a" (Visible-Contains "繰り返しには期限が必要です") "期限なしで繰り返しを設定しようとすると、期限が必要と案内される"
    Press-Dialog "OK"

    # ── 毎日の繰り返しを設定(R1) ──
    Pick-Date "期限の日付" 19
    Open-Recurrence
    $null = Shot "D1-dialog"
    Check "V-034a" ((Visible-Contains "の次は 2026/11/20") -and (Visible-Contains "毎日")) "設定ダイアログに説明と『期限の次は…』のプレビューが出る"
    Press-Dialog "保存"; Start-Sleep -Milliseconds 1000
    $null = Shot "D1-after-save"
    Check "V-034b1" (Visible-Contains "毎日") "保存すると詳細に『毎日』が出る"
    $r1rows = @(Rows-Of "R1"); Check "V-034b2" ((@($r1rows | Where-Object { $_ -like "*↻*" }).Count -ge 1)) "保存すると一覧に ↻ が付く: $($r1rows -join ' ; ')"

    # ── V-034: 完了すると次回が生成される(履歴が残る) ──
    Complete-Task "R1"
    $rows = Rows-Of "R1"
    Check "V-034c" ($rows.Count -eq 2) "完了した回と次回(2 件の R1): $($rows -join ' ; ')"
    Check "V-034d" ((@($rows | Where-Object { $_ -like "*完了*" }).Count -eq 1) -and (@($rows | Where-Object { $_ -like "*11/20*" -and $_ -like "*未着手*" -and $_ -like "*↻*" }).Count -eq 1)) "完了の履歴 + 次回(11/20・未着手・↻)"

    # 未完了に戻すと、生成済みの次回があることを注意する
    Complete-Task "R1" 0
    $warn = Visible-Contains "次回分は既に作成されています"
    Check "V-034e" $warn "完了を取り消すと『次回分は既に作成されています』と注意される"
    if ($warn) { Press-Dialog "OK" }
    Start-Sleep -Milliseconds 800
    Complete-Task "R1" 0       # 再度完了(重複して生成されない)
    Check "V-034f" ((Rows-Of "R1").Count -eq 2) "再完了しても次回が重複生成されない: $((Rows-Of 'R1').Count) 件"

    # ── V-037b: 繰り返し中は期限を解除できない ──
    $activeIndex = 0
    $list = Find-El -Id "TaskList"
    Select-Task "R2"
    # R1 の次回(未完了)を選んで期限の解除を試す
    $r1rows = @($list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { ($_.FindFirst($TS::Descendants, (Cond-Type $CT::Text))).Current.Name -eq "R1" })
    Click-El $r1rows[1]; Start-Sleep -Milliseconds 900
    if ((Get-Value (Find-El -Id "DuePicker")) -notlike "*11/20*") { Click-El $r1rows[0]; Start-Sleep -Milliseconds 900 }
    Invoke-El (Find-El -Name "期限を解除"); Start-Sleep -Milliseconds 900
    Check "V-037b" (Visible-Contains "繰り返しタスクの期限は解除できません") "繰り返し中は期限を解除できない"
    Press-Dialog "OK"

    # ── V-035: 期限を大きく過ぎて完了 → 過去の期限は作らず、完了日以降の最初の該当日 ──
    Select-Task "R2"; Start-Sleep -Milliseconds 800
    Pick-Date "期限の日付" 5
    Open-Recurrence; Press-Dialog "保存"; Start-Sleep -Milliseconds 900
    Complete-Task "R2"
    $rows = Rows-Of "R2"
    Check "V-035" (@($rows | Where-Object { $_ -like "*11/19*" -and $_ -like "*未着手*" }).Count -eq 1) "11/5 期限を 11/19 に完了 → 次回は 11/19(今日): $($rows -join ' ; ')"
    $null = Shot "D1-late"

    # ── V-033: 完了日基準(7 日ごと) ──
    Select-Task "R3"; Start-Sleep -Milliseconds 800
    Pick-Date "期限の日付" 10
    Open-Recurrence
    Set-Text (Num-Edit "間隔") "7"; Start-Sleep -Milliseconds 400
    Pick-ComboItem (Find-El -Name "次回の期限の決め方" -Type $CT::ComboBox) "完了日基準"
    Check "V-033a" (Visible-Contains "7日ごと") "プレビューに『7日ごと・完了日基準』が出る"
    Press-Dialog "保存"; Start-Sleep -Milliseconds 900
    Complete-Task "R3"
    $rows = Rows-Of "R3"
    Check "V-033b" (@($rows | Where-Object { $_ -like "*11/26*" -and $_ -like "*未着手*" }).Count -eq 1) "完了日(11/19)から 7 日後 = 11/26: $($rows -join ' ; ')"

    # ── V-032: 回数で終了(2 回まで) ──
    Select-Task "R4"; Start-Sleep -Milliseconds 800
    Pick-Date "期限の日付" 19
    Open-Recurrence
    Pick-ComboItem (Find-El -Name "終了条件" -Type $CT::ComboBox) "回数で終了"
    Set-Text (Num-Edit "終了までの回数") "2"; Start-Sleep -Milliseconds 400
    Press-Dialog "保存"; Start-Sleep -Milliseconds 900
    Complete-Task "R4"                     # 2 回目を生成
    $rows = Rows-Of "R4"
    Check "V-032a" ($rows.Count -eq 2) "1 回目の完了で 2 回目が生成される: $($rows.Count) 件"
    $idx = 0; foreach ($i in 0..($rows.Count - 1)) { if ($rows[$i] -like "*未着手*") { $idx = $i } }
    Complete-Task "R4" $idx                # 2 回目を完了 → 3 回目は生成されない
    Check "V-032b" ((Rows-Of "R4").Count -eq 2) "2 回で終了し、3 回目は生成されない: $((Rows-Of 'R4').Count) 件"
    $null = Shot "D1-final"
}
catch { Check "D1-script-error" $false $_.Exception.Message; $null = Shot "D1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-D1.txt")
