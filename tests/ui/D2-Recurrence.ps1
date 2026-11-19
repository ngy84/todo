# グループ D(続き): 完了日基準・回数終了・設定の変更・解除(V-032・V-033・V-038)。D1-Recurrence.ps1 に続けて操作する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Open-Recurrence { Invoke-El (Find-El -Name "繰り返しを設定"); Start-Sleep -Milliseconds 1000 }

function Rows-Of([string]$title) {
    $list = Find-El -Id "TaskList"
    $out = @()
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
        if ($texts.Count -gt 0 -and $texts[0] -eq $title) { $out += ,($texts -join "|") }
    }
    return $out
}

function Complete-Row([string]$title, [string]$statusPart) {
    $list = Find-El -Id "TaskList"
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
        if ($texts.Count -gt 0 -and $texts[0] -eq $title -and ($texts -contains $statusPart)) {
            Click-El ($row.FindFirst($TS::Descendants, (Cond-Type $CT::CheckBox))); Start-Sleep -Milliseconds 1300; return
        }
    }
    throw "行 '$title'($statusPart) が見つかりません"
}

function Select-Row([string]$title, [string]$statusPart) {
    $list = Find-El -Id "TaskList"
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
        if ($texts.Count -gt 0 -and $texts[0] -eq $title -and ($texts -contains $statusPart)) { Click-El $row; Start-Sleep -Milliseconds 1000; return }
    }
    throw "行 '$title'($statusPart) が見つかりません"
}

try {
    Focus-App
    # ── V-033: 完了日基準(7 日ごと) ──
    Select-Row "R3" "未着手"
    Pick-Date "期限の日付" 10
    Open-Recurrence
    Set-Text (Num-Edit "間隔") "7"; Start-Sleep -Milliseconds 500
    Pick-ComboItem (Find-El -Name "次回の期限の決め方" -Type $CT::ComboBox) "完了日基準"
    Check "V-033a" (Visible-Contains "7日ごと・完了日基準") "プレビューに『7日ごと・完了日基準』: $((Get-VisibleTexts | Where-Object { $_ -like '*7日*' }) -join '/')"
    Press-Dialog "保存"; Start-Sleep -Milliseconds 900
    Complete-Row "R3" "未着手"
    $rows = Rows-Of "R3"
    Check "V-033b" (@($rows | Where-Object { $_ -like "*11/26*" -and $_ -like "*未着手*" }).Count -eq 1) "完了日(11/19)から 7 日後 = 11/26: $($rows -join ' ; ')"

    # ── V-032: 回数で終了(2 回まで) ──
    Select-Row "R4" "未着手"
    Pick-Date "期限の日付" 19
    Open-Recurrence
    Pick-ComboItem (Find-El -Name "終了条件" -Type $CT::ComboBox) "回数で終了"
    Set-Text (Num-Edit "終了までの回数") "2"; Start-Sleep -Milliseconds 500
    Check "V-032a" (Visible-Contains "2回まで") "プレビューに『2回まで』"
    Press-Dialog "保存"; Start-Sleep -Milliseconds 900
    Complete-Row "R4" "未着手"
    Check "V-032b" ((Rows-Of "R4").Count -eq 2) "1 回目の完了で 2 回目が生成される: $((Rows-Of 'R4').Count) 件"
    Complete-Row "R4" "未着手"
    Check "V-032c" ((Rows-Of "R4").Count -eq 2) "2 回で終了し、3 回目は生成されない: $((Rows-Of 'R4').Count) 件"
    $null = Shot "D2-count"

    # ── V-038: 設定の変更(毎週・月曜) → 詳細の説明に反映 ──
    Select-Row "R1" "未着手"
    Open-Recurrence
    Pick-ComboItem (Find-El -Name "繰り返しの種類" -Type $CT::ComboBox) "毎週"
    # 既定の曜日(期限の曜日)を外して月曜にする
    $toggles = @(Find-All $CT::Button | Where-Object { $_.Current.Name -like "*曜日" -and $_.Current.Name.Length -le 3 })
    foreach ($t in $toggles) { $p = $null; if ($t.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p) -and $p.Current.ToggleState -eq 'On') { $p.Toggle() } }
    Start-Sleep -Milliseconds 400
    $mon = $toggles | Where-Object { $_.Current.Name -eq "月曜日" } | Select-Object -First 1
    if ($mon) { $p = $mon.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern); $p.Toggle() }
    Start-Sleep -Milliseconds 500
    Check "V-038a" (Visible-Contains "毎週 月") "プレビューに『毎週 月』"
    Press-Dialog "保存"; Start-Sleep -Milliseconds 1000
    Check "V-038b" (Visible-Contains "毎週 月") "保存すると詳細の説明が『毎週 月』になる"
    # 次回タスクに新しい設定が引き継がれる(R1 を完了 → 次回の期限は次の月曜 11/23)
    Complete-Row "R1" "未着手"
    $rows = Rows-Of "R1"
    Check "V-038c" (@($rows | Where-Object { $_ -like "*11/23*" -and $_ -like "*未着手*" }).Count -eq 1) "変更した設定が次回に反映される(次の月曜 11/23): $($rows -join ' ; ')"

    # ── 繰り返しの解除 ──
    Select-Row "R1" "未着手"
    $clear = Find-El -Name "繰り返しを解除" -Type $CT::Button
    Click-El $clear; Start-Sleep -Milliseconds 800
    Press-Dialog "解除"; Start-Sleep -Milliseconds 1000
    Check "V-038d" ((Visible-Contains "なし") -and (@(Rows-Of "R1" | Where-Object { $_ -like "*↻*" -and $_ -like "*未着手*" }).Count -eq 0)) "繰り返しを解除すると『なし』になり ↻ も消える"
    $null = Shot "D2-final"
}
catch { Check "D2-script-error" $false $_.Exception.Message; $null = Shot "D2-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-D2.txt")
