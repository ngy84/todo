# グループ A(続き): 移動・並べ替え・再起動後の保持・削除(V-002・V-003・V-006)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Move-Task([string]$title, [string]$destinationLabel) {
    Click-El (Find-TaskRow $title) -Right
    Click-MenuItem "別のセクションへ移動…"
    if ($destinationLabel) {
        # ダイアログのコンボボックス(名前が無いもの)を開いて目的の項目を選ぶ
        $combo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -ne "ステータス" })[0]
        Click-El $combo
        $item = $null
        foreach ($e in (Find-All $CT::ListItem)) { if ($e.FindFirst($TS::Descendants, (Cond-Name $destinationLabel)) -ne $null -or $e.Current.Name -eq $destinationLabel) { $item = $e; break } }
        if (-not $item) { $item = Find-El -Name $destinationLabel -Type $CT::Text -Timeout 2 }
        Click-El $item
    }
    Press-Dialog "移動"
    Start-Sleep -Milliseconds 800
}

try {
    Focus-App
    Select-Section "設計"

    # V-003: 完了済みのタスクを別グループへ移動 → 種別が一致するステータス(完了)に対応付けられる
    Move-Task "要件整理" "マイタスク / 未分類"   # 移動先の候補の先頭は「未分類」(未分類グループ。v0.8.0)なので、明示して選ぶ
    Check "V-003a" ((Task-Titles) -notcontains "要件整理") "移動元の一覧から消える: $((Task-Titles) -join ',')"
    Select-Section "未分類" 0
    $titles = Task-Titles
    $texts = Row-Texts "要件整理"
    Check "V-003b" (($titles -contains "要件整理") -and (($texts -join " ") -match "完了")) "別グループへ移動し、ステータス(完了)が維持される: $($texts -join '/')"

    # 同じグループ内の別セクションへ
    Select-Section "設計"
    Move-Task "画面設計" "仕事 / 未分類"
    Select-Section "未分類" 1
    Check "V-003c" ((Task-Titles) -contains "画面設計") "同一グループの別セクションへ移動: $((Task-Titles) -join ',')"

    # V-006: セクションの並べ替え(設計 を上へ → 設計, 未分類)
    $before = Tree-Names
    Click-El (Find-TreeItem "設計") -Right
    Click-MenuItem "上へ"
    $after = Tree-Names
    $idxDesign = [array]::IndexOf($after, "設計"); $idxWork = [array]::IndexOf($after, "仕事")
    Check "V-006a" (($idxDesign -gt $idxWork) -and ($after[$idxWork + 1] -eq "設計")) "セクションを上へ: $($before -join ',') → $($after -join ',')"

    # タスクのドラッグ並べ替え
    Select-Section "設計"
    foreach ($t in "T1", "T2", "T3") { Add-Task $t }
    $titles = Task-Titles
    $first = Center (Find-TaskRow "T1"); $last = Center (Find-TaskRow "T3")
    [UiNative]::SetCursorPos($first[0] + 150, $first[1]) | Out-Null; Start-Sleep -Milliseconds 400
    [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
    $dy = ($last[1] + 30) - $first[1]
    for ($i = 0; $i -lt 30; $i++) { [UiNative]::mouse_event(1, 0, [int]($dy / 30), 0, 0); Start-Sleep -Milliseconds 40 }
    Start-Sleep -Milliseconds 500; [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 1200
    $titles = Task-Titles
    Check "V-006b" (($titles -join ",") -like "*T2,T3,T1") "ドラッグで T1 を末尾へ: $($titles -join ',')"
    $null = Shot "A3-before-restart"
    $treeBefore = Tree-Names

    # 再起動して順序が保持されるか
    Stop-TestApp
    Start-Sleep -Milliseconds 800
    $null = Start-TestApp -Name a
    $treeAfter = Tree-Names
    Check "V-006c" (($treeBefore -join ",") -eq ($treeAfter -join ",")) "再起動後もツリーの順序が同じ: $($treeAfter -join ',')"
    Select-Section "設計"
    $titles = Task-Titles
    Check "V-006d" (($titles -join ",") -eq "T2,T3,T1,レビュー" -or ($titles -join ",").StartsWith("レビュー,T2,T3,T1") -or ($titles -join ",") -like "*T2,T3,T1*") "再起動後もタスクの順序が保持される: $($titles -join ',')"

    # V-002: 最後のセクションは削除できない
    Click-El (Find-TreeItem "未分類" 0) -Right
    Click-MenuItem "削除"
    Press-Dialog "削除"
    $msg = Has-TextLike "グループには少なくとも*" 3
    Check "A-last-section" $msg "グループ内の最後のセクションは削除できず、メッセージが出る"
    Press-Dialog "OK"

    # V-002: グループ削除は確認ダイアログの後、配下ごと削除される
    Click-El (Find-TreeItem "仕事") -Right
    Click-MenuItem "削除"
    $confirm = Has-TextLike "グループ「仕事」*" 3
    Check "V-002a" $confirm "グループ削除の確認ダイアログに対象と影響範囲が表示される"
    Press-Dialog "キャンセル"
    Check "V-002b" ((Tree-Names) -contains "仕事") "キャンセルでは削除されない"
    Click-El (Find-TreeItem "仕事") -Right
    Click-MenuItem "削除"
    Press-Dialog "削除"
    Start-Sleep -Milliseconds 800
    $names = Tree-Names
    Check "V-002c" (($names -notcontains "仕事") -and ($names -notcontains "設計")) "グループと配下のセクションが削除される: $($names -join ',')"
    $null = Shot "A3-after-delete"
}
catch { Check "A3-script-error" $false $_.Exception.Message; $null = Shot "A3-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-A3.txt")
