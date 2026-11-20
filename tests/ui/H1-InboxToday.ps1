# v0.8.0(M15): 未分類グループ・「今日」「すべて」での追加・今日のタスク(V-085〜V-088)。H0 の続き(アプリは起動したまま)。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Today-On { $t = Find-El -Id "TodayToggle" -Timeout 2; if (-not $t) { return $null }; return (Get-Toggle $t) }
function Row-Joined([string]$title) { return ((Row-Texts $title) -join " ") }

try {
    Focus-App
    # ── 「今日」で追加(V-086) ──
    Select-View "今日"; Start-Sleep -Milliseconds 800
    $box = Find-El -Id "QuickAddBox"
    Check "V-086a" ($box.Current.IsEnabled) "「今日」では追加欄が使える"
    Check "V-086b" ($box.Current.Name -like "*タスクを追加*") "追加欄の名前: $($box.Current.Name)"
    Add-Task "突発1"
    Check "V-086c" ((Find-TaskRow "突発1") -ne $null) "「今日」で追加したタスクが一覧に出る"
    Check "V-087a" ((Row-Joined "突発1") -match "☀ 今日") "一覧の 2 行目に「☀ 今日」の印が付く: $(Row-Joined '突発1')"
    Check "V-087b" ((View-Label "今日") -match "\(1\)") "「今日」の件数が 1: $(View-Label '今日')"
    Check "V-087c" ((Detail-Visible) -and ((Today-On) -eq $true)) "追加後に選択され、詳細ペインの「今日のタスクにする」がオン"
    $null = Shot "H1-today-added"

    # ── 未分類グループで絞り込み(V-085) ──
    $inbox = Find-TreeItem "📥 未分類"
    Select-El $inbox; Start-Sleep -Milliseconds 800
    Check "V-085d" ((Task-Titles) -contains "突発1") "未分類グループを選ぶと、突発1 が入っている"
    Check "V-085e" ((Header-Text) -eq "未分類") "見出しは「未分類」だけ(「未分類 / 未分類」にならない): $(Header-Text)"
    $box = Find-El -Id "QuickAddBox"
    Check "V-085f" ($box.Current.Name -like "*タスクを追加*") "未分類グループでも追加できる"
    Add-Task "未分類2"
    Check "V-085g" ((Task-Titles) -contains "未分類2") "未分類グループで追加できる"
    Check "V-085h" (-not ((Row-Joined "未分類2") -match "☀")) "未分類グループで追加したタスクは今日のタスクではない"
    Check "V-085i" (-not ((Row-Joined "未分類2") -match "未分類 / 未分類")) "行に「未分類 / 未分類」が出ない: $(Row-Joined '未分類2')"
    # セクション別のトグルは未分類では出ない
    Check "V-085j" ((Find-El -Id "SectionToggle" -Timeout 1) -eq $null -or (Find-El -Id "SectionToggle" -Timeout 1).Current.IsOffscreen) "「セクション別」のトグルは未分類では出ない"

    # ── 「すべて」で追加 ──
    Select-View "すべて"; Start-Sleep -Milliseconds 800
    $box = Find-El -Id "QuickAddBox"
    Check "V-086d" ($box.Current.IsEnabled) "「すべて」でも追加欄が使える"
    Add-Task "全体1"
    Check "V-086e" ((Find-TaskRow "全体1") -ne $null) "「すべて」で追加したタスクが出る"
    Check "V-086f" (-not ((Row-Joined "全体1") -match "☀")) "「すべて」で追加したタスクは今日のタスクではない: $(Row-Joined '全体1')"
    Check "V-086g" ((Row-Joined "全体1") -match "未分類") "所属は「未分類」: $(Row-Joined '全体1')"
    Check "V-087d" ((View-Label "今日") -match "\(1\)") "「今日」の件数は 1 のまま(すべてで追加した分は増えない)"

    # ── 期限切れ・フラグ付きでは追加できない ──
    Select-View "期限切れ"; Start-Sleep -Milliseconds 700
    Check "V-086h" (-not (Find-El -Id "QuickAddBox").Current.IsEnabled) "「期限切れ」では追加欄が使えない"
    Select-View "フラグ付き"; Start-Sleep -Milliseconds 700
    Check "V-086i" (-not (Find-El -Id "QuickAddBox").Current.IsEnabled) "「フラグ付き」では追加欄が使えない"

    # ── 詳細ペインのトグル ──
    Select-View "すべて"; Start-Sleep -Milliseconds 700
    Select-Task "全体1"
    Check "V-087e" ((Today-On) -eq $false) "全体1: 詳細の「今日のタスクにする」はオフ"
    Invoke-El (Find-El -Id "TodayToggle"); Start-Sleep -Milliseconds 900
    Check "V-087f" ((Row-Joined "全体1") -match "☀ 今日") "トグルをオンにすると行に「☀ 今日」が付く"
    Check "V-087g" ((View-Label "今日") -match "\(2\)") "「今日」の件数が 2: $(View-Label '今日')"
    Select-View "今日"; Start-Sleep -Milliseconds 800
    Check "V-087h" (((Task-Titles) -contains "全体1") -and ((Task-Titles) -contains "突発1")) "「今日」に 2 件が並ぶ(期限のないタスクも今日のタスクにできる): $((Task-Titles) -join ',')"

    # ── 行のメニュー ──
    Click-El (Find-TaskRow "全体1") -Right; Start-Sleep -Milliseconds 700
    Check "V-087i" ((Find-El -Name "今日のタスクから外す" -Type $CT::MenuItem -Timeout 2) -ne $null) "行のメニューに「今日のタスクから外す」(設定済みのとき)"
    Click-MenuItem "今日のタスクから外す"; Start-Sleep -Milliseconds 900
    Check "V-087j" ((Find-TaskRow "全体1") -eq $null) "外すと「今日」から消える"
    Check "V-087k" ((View-Label "今日") -match "\(1\)") "「今日」の件数が 1 に戻る"

    # ── 未分類グループのメニュー(保護) ──
    Click-El (Find-TreeItem "📥 未分類") -Right; Start-Sleep -Milliseconds 700
    Check "V-085k" ((Find-El -Name "名前を変更" -Type $CT::MenuItem -Timeout 1) -eq $null) "未分類のメニューに「名前を変更」は無い"
    Check "V-085l" ((Find-El -Name "削除" -Type $CT::MenuItem -Timeout 1) -eq $null) "未分類のメニューに「削除」は無い"
    Check "V-085m" ((Find-El -Name "Markdown で出力…" -Type $CT::MenuItem -Timeout 1) -ne $null) "未分類のメニューに Markdown 出力はある"
    $null = Shot "H1-inbox-menu"
    Send-Keys "{ESC}"

    # ── 未分類 → 他のグループへ移動 ──
    Select-El (Find-TreeItem "📥 未分類"); Start-Sleep -Milliseconds 700
    Click-El (Find-TaskRow "未分類2") -Right; Start-Sleep -Milliseconds 700
    Click-MenuItem "別のセクションへ移動…"; Start-Sleep -Milliseconds 800
    $combo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "移動先のセクション" })[0]
    Check "V-085n" ($combo -ne $null) "移動先のダイアログが開く"
    if ($combo) {
        Pick-ComboItem $combo "マイタスク / 未分類"
        Press-Dialog "移動"; Start-Sleep -Milliseconds 1000
        Check "V-085p" ((Find-TaskRow "未分類2") -eq $null) "移動すると未分類から消える"
        Select-Section "未分類" 0; Start-Sleep -Milliseconds 700
        Check "V-085q" ((Task-Titles) -contains "未分類2") "マイタスクの「未分類」セクションに入っている"
    }
    $null = Shot "H1-end"
}
catch { Check "H1-script-error" $false $_.Exception.Message; $null = Shot "H1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-H1.txt")
