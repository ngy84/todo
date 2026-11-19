# V-041 の取り直し(タグ付与のタイミングを待ってから絞り込みを確認する)。B2-TagsSearch.ps1 と同じ関数を使う。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Tag-FilterItem([string]$name) {
    $list = Find-El -Name "タグで絞り込み"
    foreach ($i in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $t = $i.FindFirst($TS::Descendants, (Cond-Type $CT::Text))   # v0.7.5 から項目名は「名前 (件数)」
        if ($t -and (($t.Current.Name -replace " \(\d+\)$","") -eq $name)) { return $i }
    }
}
function Toggle-TagFilter([string]$name) {
    $p = (Tag-FilterItem $name).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    if ($p.Current.IsSelected) { $p.RemoveFromSelection() } else { $p.AddToSelection() }
    Start-Sleep -Milliseconds 1000
}

try {
    Focus-App
    # 「急ぎ」は レポート作成 のみ。「仕事」は レポート作成 と 会議準備
    Toggle-TagFilter "仕事"
    Check "V-041a" ((Task-Titles) -join "," -eq "レポート作成,会議準備") "タグ『仕事』で絞り込み: $((Task-Titles) -join ',')"
    Toggle-TagFilter "急ぎ"
    Check "V-041b" ((Task-Titles) -join "," -eq "レポート作成,会議準備") "複数タグ(いずれか)は和集合: $((Task-Titles) -join ',')"
    Click-El (Find-El -Id "TagMatchAllCheck"); Start-Sleep -Milliseconds 1000
    Check "V-041c" ((Task-Titles) -join "," -eq "レポート作成") "すべて一致(AND)は積集合: $((Task-Titles) -join ',')"
    Click-El (Find-El -Id "TagMatchAllCheck"); Toggle-TagFilter "急ぎ"
    Check "V-041e" ((Task-Titles) -join "," -eq "レポート作成,会議準備") "『急ぎ』を外し『仕事』のみに戻る: $((Task-Titles) -join ',')"
    Toggle-TagFilter "仕事"
    Check "V-041d" ((Task-Titles).Count -eq 4) "絞り込みを解除すると全件に戻る"
}
catch { Check "B3-script-error" $false $_.Exception.Message; $null = Shot "B3-error" }
