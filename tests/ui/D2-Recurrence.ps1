# グループ D(続き): 設定の変更・解除(V-038)。完了日基準・回数終了(V-032・V-033)は D1 で確認する。D1-Recurrence.ps1 に続けて操作する。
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
        if ($texts.Count -gt 0 -and $texts[0] -eq $title -and (($texts -join " ") -match [regex]::Escape($statusPart))) {
            Click-El ($row.FindFirst($TS::Descendants, (Cond-Type $CT::CheckBox))); Start-Sleep -Milliseconds 1300; return
        }
    }
    throw "行 '$title'($statusPart) が見つかりません"
}

function Select-Row([string]$title, [string]$statusPart) {
    $list = Find-El -Id "TaskList"
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
        if ($texts.Count -gt 0 -and $texts[0] -eq $title -and (($texts -join " ") -match [regex]::Escape($statusPart))) { Click-El $row; Start-Sleep -Milliseconds 1000; return }
    }
    throw "行 '$title'($statusPart) が見つかりません"
}

try {
    Focus-App
    # V-033(完了日基準)と V-032(回数で終了)は、D1-Recurrence.ps1 の後半で確認済み(D1 が R3・R4 を完了まで操作する)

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
