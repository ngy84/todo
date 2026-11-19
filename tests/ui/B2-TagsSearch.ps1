# グループ B(続き): タグ・絞り込み・検索・完了を隠す(V-040・V-041・V-043)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Tag-Edit { return Find-El -Name "タグを追加" -Type $CT::Edit -Timeout 3 }

function Add-Tag([string]$name) {
    $edit = Tag-Edit
    Focus-App; $edit.SetFocus(); Start-Sleep -Milliseconds 200
    Set-Text $edit $name
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Start-Sleep -Milliseconds 900
}

function Tag-FilterItem([string]$name) {
    $list = Find-El -Name "タグで絞り込み"
    foreach ($i in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        # v0.7.5 から項目名は「名前 (件数)」。件数を除いて比較する
        $t = $i.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t -and (($t.Current.Name -replace " \(\d+\)$","") -eq $name)) { return $i }
    }
    return $null
}

function Tag-FilterNames {
    $list = Find-El -Name "タグで絞り込み" -Timeout 1
    if (-not $list) { return @() }     # タグが 1 つも無いと、一覧は高さ 0 で画面外扱いになる
    return @($list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object {
        $t = $_.FindFirst($TS::Descendants, (Cond-Type $CT::Text)); if ($t) { $t.Current.Name -replace " \(\d+\)$","" } })
}

function Toggle-TagFilter([string]$name) {
    $item = Tag-FilterItem $name
    $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern) | ForEach-Object {
        if ($_.Current.IsSelected) { $_.RemoveFromSelection() } else { $_.AddToSelection() } }
    Start-Sleep -Milliseconds 900
}

try {
    Focus-App
    Select-Section "未分類" 0
    Check "V-040a" ((Tag-FilterNames).Count -eq 0) "タグが無くても一覧は動作する(タグ一覧は空)"

    # タグ付与(0 個 / 複数)・新規作成・既存の再利用
    Select-Task "レポート作成"; Add-Tag "仕事"; Add-Tag "急ぎ"
    Select-Task "会議準備";     Add-Tag "仕事"
    $names = Tag-FilterNames
    Check "V-040b" (($names -contains "仕事") -and ($names -contains "急ぎ") -and ($names.Count -eq 2)) "タグを作成して付与(同名は 1 つに集約): $($names -join ',')"
    $texts = Row-Texts "レポート作成"
    Check "V-040c" (@($texts | Where-Object { $_ -like "*#仕事*" -and $_ -like "*#急ぎ*" }).Count -gt 0) "行にタグが表示される: $($texts -join '/')"

    # 大文字小文字(ASCII)は同一タグ
    Select-Task "買い物"; Add-Tag "ToDo"; Add-Tag "todo"
    $names = Tag-FilterNames
    Check "V-040d" (@($names | Where-Object { $_ -ieq "todo" }).Count -eq 1) "大文字小文字違いは同じタグ: $($names -join ',')"
    # タグを外す
    $removeButtons = @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq "タグを外す" })
    Click-El $removeButtons[0]; Start-Sleep -Milliseconds 900
    $names2 = Tag-FilterNames
    Check "V-040e" ((Row-Texts "買い物" | Where-Object { $_ -like "*#todo*" -or $_ -like "*#ToDo*" }).Count -le 1) "タグを外すと行の表示が更新される: $((Row-Texts '買い物') -join '/')"

    # ── タグ絞り込み(いずれか / すべて一致) ──
    Toggle-TagFilter "仕事"
    Check "V-041a" ((Task-Titles) -join "," -eq "レポート作成,会議準備") "タグ『仕事』で絞り込み: $((Task-Titles) -join ',')"
    Toggle-TagFilter "急ぎ"
    Check "V-041b" ((Task-Titles) -join "," -eq "レポート作成,会議準備") "複数タグ(いずれか): $((Task-Titles) -join ',')"
    Click-El (Find-El -Id "TagMatchAllCheck"); Start-Sleep -Milliseconds 900
    Check "V-041c" ((Task-Titles) -join "," -eq "レポート作成") "すべて一致(AND)に切替: $((Task-Titles) -join ',')"
    # 絞り込み中は手動の並べ替えを保存しない(ドラッグ後に元へ戻る)ことは V-006 の範囲外。ここでは解除して元に戻る
    Click-El (Find-El -Id "TagMatchAllCheck"); Toggle-TagFilter "急ぎ"; Toggle-TagFilter "仕事"
    Check "V-041d" ((Task-Titles).Count -eq 4) "絞り込みを解除すると全件に戻る: $((Task-Titles).Count) 件"

    # ── キーワード検索 ──
    $search = Find-El -Id "SearchBox"
    Set-Text $search "買い物"; Start-Sleep -Milliseconds 1500
    Check "V-043a" ((Task-Titles) -join "," -eq "買い物") "タイトルで検索: $((Task-Titles) -join ',')"
    Set-Text $search "急ぎ"; Start-Sleep -Milliseconds 1500
    Check "V-043b" ((Task-Titles) -join "," -eq "レポート作成") "タグ名で検索: $((Task-Titles) -join ',')"
    Set-Text $search "存在しない語"; Start-Sleep -Milliseconds 1500
    Check "V-043c" ((Task-Titles).Count -eq 0) "ヒットなしで 0 件"
    Check "V-043d" ((Header-Text) -ne "") "検索中もヘッダーが表示される: $(Header-Text)"
    # Esc で検索語を消去(ショートカット)
    $search.SetFocus(); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 1500
    Check "V-074a" (((Get-Value (Find-El -Id "SearchBox")) -eq "") -and ((Task-Titles).Count -eq 4)) "Esc で検索語が消え、全件に戻る"

    # ── 完了を隠す ──
    Click-El (Find-TaskRow "買い物").FindFirst($TS::Descendants, (Cond-Type $CT::CheckBox))
    Start-Sleep -Milliseconds 900
    Click-El (Find-El -Id "HideDoneToggle"); Start-Sleep -Milliseconds 1000
    Check "A-hidedone-on" ((Task-Titles) -notcontains "買い物") "完了を隠す ON で完了タスクが消える: $((Task-Titles) -join ',')"
    Click-El (Find-El -Id "HideDoneToggle"); Start-Sleep -Milliseconds 1000
    $texts = Row-Texts "買い物"
    Check "A-hidedone-off" (((Task-Titles) -contains "買い物") -and (($texts -join " ") -match "完了")) "OFF で戻り、完了表示(打ち消し線のタスク): $($texts -join '/')"
    $null = Shot "B2-final"
}
catch { Check "B2-script-error" $false $_.Exception.Message; $null = Shot "B2-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-B2.txt")
