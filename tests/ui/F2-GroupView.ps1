# グループ F(続き): v0.7.6(M8 8-3)グループ選択時の全タスク表示・見出し付き/フラットの切替・グループ上からの追加(V-049)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    $null = Start-TestApp -Name g -Fresh
    Focus-App

    # 準備: グループ G1(既定のセクション「未分類」)+ セクション「仕事」、他グループ G2
    Add-Group "G1"
    Add-Section "G1" "仕事"
    Select-Section "未分類" 1; Add-Task "U1"   # 0 は既定のグループ「マイタスク」の未分類
    Select-Section "仕事" 0;   Add-Task "W1"; Add-Task "W2"
    Add-Group "G2"
    Select-Section "未分類" 2; Add-Task "OTHER"

    # ── グループを選択 ──
    $g1 = Find-TreeItem "G1"; Click-El $g1; Start-Sleep -Milliseconds 1200
    Check "V-049a" ((Header-Text) -eq "G1") "グループを選択すると、見出しはグループ名だけ(「(すべてのセクション)」は付けない): $(Header-Text)"
    $titles = @(Task-Titles)
    Check "V-049b" (($titles -contains "U1") -and ($titles -contains "W1") -and ($titles -contains "W2") -and ($titles -notcontains "OTHER")) "配下の全セクションのタスクが表示され、他グループは含まれない: $($titles -join ',')"
    $h1 = Find-El -Name "未分類 (1)" -Timeout 2; $h2 = Find-El -Name "仕事 (2)" -Timeout 2
    Check "V-049c" (($h1 -ne $null) -and ($h2 -ne $null)) "既定ではセクションの見出し(件数つき)で分けて表示される"
    $order = @(Task-Titles)
    Check "V-049d" (($order.IndexOf("U1") -lt $order.IndexOf("W1")) -and ($order.IndexOf("W1") -lt $order.IndexOf("W2"))) "セクションの並び順 → セクション内の並び順: $($order -join ',')"

    # ── フラット表示 ──
    $toggle = Find-El -Name "セクション別に表示" -Timeout 2
    Check "V-049e" ($toggle -ne $null) "グループ選択中は「セクション別」のトグルが表示される"
    Invoke-El $toggle; Start-Sleep -Milliseconds 1200
    $gone = (Find-El -Name "仕事 (2)" -Timeout 1) -eq $null
    $texts = Row-Texts "W1"
    Check "V-049f" ($gone -and (@($texts | Where-Object { $_ -like "*仕事*" }).Count -gt 0)) "オフにすると見出しが消え、行にセクション名が表示される: $($texts -join '/')"
    # 再起動しても表示形式が保たれる(グループは最後の画面として復元される)
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name g; Focus-App; Start-Sleep -Milliseconds 1800
    Check "V-049g" (((Header-Text) -like "G1*") -and ((Find-El -Name "仕事 (2)" -Timeout 1) -eq $null)) "再起動後もグループを開き、「セクション別」OFF(フラット表示)が保たれる: $(Header-Text)"
    Invoke-El (Find-El -Name "セクション別に表示" -Timeout 2); Start-Sleep -Milliseconds 1000

    # ── グループ上から追加 ──
    $box = Find-El -Name "タスクを追加" -Type $CT::Edit -Timeout 2
    Check "V-049h" ($box -ne $null -and $box.Current.IsEnabled) "グループ選択中もタスク追加欄が使える"
    Type-Enter $box "Q1"; Start-Sleep -Milliseconds 1200
    Check "V-049i" ((Find-TaskRow "Q1") -ne $null) "グループ上から追加したタスクが一覧に出る"
    Check "V-049j" ((Find-El -Name "未分類 (2)" -Timeout 2) -ne $null) "追加先は「未分類」セクション(見出しの件数が 1 → 2)"

    # 「未分類」が無いグループへの追加 → 自動作成
    Select-Section "未分類" 1
    $tree = Find-TreeItem "未分類" 1; Click-El $tree -Right; Start-Sleep -Milliseconds 400
    Click-MenuItem "削除"; Start-Sleep -Milliseconds 600
    $d = Find-El -Name "削除" -Type $CT::Button -Timeout 2; if ($d) { Invoke-El $d }; Start-Sleep -Milliseconds 1000
    $g1 = Find-TreeItem "G1"; Click-El $g1; Start-Sleep -Milliseconds 1000
    $box = Find-El -Name "タスクを追加" -Type $CT::Edit -Timeout 2
    Type-Enter $box "Q2"; Start-Sleep -Milliseconds 1500
    $names = Tree-Names
    Check "V-049k" ((Find-TaskRow "Q2") -ne $null -and (@($names | Where-Object { $_ -eq "未分類" }).Count -ge 1)) "「未分類」が無いグループへ追加すると、セクションが自動作成される: $($names -join ',')"

    # ── かんばんとの併用 ──
    $kb = Find-El -Name "かんばん表示" -Timeout 2
    if ($kb) { Invoke-El $kb; Start-Sleep -Milliseconds 1200 }
    Check "V-049l" ((Find-El -Name "タスクを追加" -Type $CT::Edit -Timeout 2).Current.IsEnabled) "かんばん(グループ全体で 1 ボード)でもグループ上から追加できる"
    $null = Shot "F2-kanban"
}
catch { Check "F2-script-error" $false $_.Exception.Message; $null = Shot "F2-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F2.txt")
