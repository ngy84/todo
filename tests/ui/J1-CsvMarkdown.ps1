# v0.10.0(M10-4・M11): CSV のインポート / エクスポート・Markdown 出力(V-093〜V-096)。新しいデータ(fresh)で起動して始める。-STA で実行する(クリップボードを読むため)。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$dir = Join-Path $script:Scratch "csv-test"
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $dir -Force | Out-Null

function Group-Menu([string]$group, [string]$item) {
    Click-El (Find-TreeItem $group) -Right; Start-Sleep -Milliseconds 700
    Click-MenuItem $item; Start-Sleep -Milliseconds 900
}
function Clip-Text { return [System.Windows.Forms.Clipboard]::GetText() }

try {
    $null = Start-TestApp -Name j -Fresh
    Focus-App
    $g = "マイタスク"

    # ── メニュー(V-096) ──
    Click-El (Find-TreeItem $g) -Right; Start-Sleep -Milliseconds 700
    foreach ($m in "CSV からタスクを追加…", "CSV のテンプレートを保存…", "CSV にエクスポート…", "Markdown で出力…") {
        Check "V-096-$m" ((Find-El -Name $m -Type $CT::MenuItem -Timeout 1) -ne $null) "グループのメニューに「$m」"
    }
    $null = Shot "J1-group-menu"
    Send-Keys "{ESC}"; Start-Sleep -Milliseconds 400
    Click-El (Find-TreeItem "未分類" 0) -Right; Start-Sleep -Milliseconds 700
    Check "V-096-sec1" ((Find-El -Name "CSV にエクスポート…" -Type $CT::MenuItem -Timeout 1) -ne $null) "セクションのメニューに「CSV にエクスポート…」"
    Check "V-096-sec2" ((Find-El -Name "Markdown で出力…" -Type $CT::MenuItem -Timeout 1) -ne $null) "セクションのメニューに「Markdown で出力…」"
    Check "V-096-sec3" ((Find-El -Name "CSV からタスクを追加…" -Type $CT::MenuItem -Timeout 1) -eq $null) "セクションのメニューに「CSV からタスクを追加…」は無い(グループのみ)"
    Send-Keys "{ESC}"; Start-Sleep -Milliseconds 400

    # ── CSV の取り込み(V-093): UTF-8(BOM つき) ──
    $csv = @'
タイトル,セクション,ステータス,期限,通知,タグ,フラグ,今日のタスク,メモ,サブタスク
レポート作成,設計,進行中,2026-12-01 17:00,2026-12-01 09:00,重要;報告,1,1,"メモ1行目
2行目",構成|下書き
買い物,,,,,,,,,
,設計,,,,,,,,
不正期限,,,明日,,,,,,
議事録,実装,完了,,,,,,,
'@
    $inFile = Join-Path $dir "in-utf8.csv"
    [IO.File]::WriteAllText($inFile, $csv, (New-Object System.Text.UTF8Encoding($true)))
    Group-Menu $g "CSV からタスクを追加…"
    Picker-Confirm $inFile
    Start-Sleep -Milliseconds 1200
    Check "V-093a" (Visible-Contains "3 件のタスクを追加します") "プレビュー: 追加するのは 3 件(エラー 2 行を除く)"
    Check "V-093b" (Visible-Contains "新しく作るセクション: 設計、実装") "プレビュー: 新しく作るセクション(設計・実装。買い物の空欄は既存の「未分類」)"
    Check "V-093c" (Visible-Contains "行 5: タイトルが空です") "プレビュー: エラー行 5(タイトルなし)"
    Check "V-093d" (Visible-Contains "行 6: 期限「明日」") "プレビュー: エラー行 6(期限が読めない)。引用符内の改行があっても行番号が合う"
    $null = Shot "J1-import-preview"
    Press-Dialog "追加"; Start-Sleep -Milliseconds 1500
    Check "V-093e" ((Visible-Contains "3 件のタスクを追加しました") -and (Visible-Contains "新しいセクション 2 件") -and (Visible-Contains "スキップした行: 2 件")) "完了の案内: 3 件・新しいセクション 2 件・スキップ 2 行"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 800
    Check "V-093f" (((Find-TreeItem "設計") -ne $null) -and ((Find-TreeItem "実装") -ne $null)) "ツリーに新しいセクション(設計・実装)が増える"
    Select-Section "設計"; Start-Sleep -Milliseconds 800
    Check "V-093g" ((Task-Titles) -contains "レポート作成") "設計セクションに レポート作成 が入る"
    $row = (Row-Texts "レポート作成") -join " "
    Check "V-093h" (($row -match "☀ 今日") -and ($row -match "進行中") -and ($row -match "12/1") -and ($row -match "#重要") -and ($row -match "🔔")) "行に 今日の印・ステータス・期限・タグ・通知が出る: $row"
    Select-Task "レポート作成"
    $subs = @((Find-El -Id "SubtaskList").FindAll($TS::Descendants, (Cond-Type $CT::Edit)) | ForEach-Object { Get-Value $_ })
    Check "V-093i" (($subs -contains "構成") -and ($subs -contains "下書き")) "サブタスク(構成・下書き)が入る: $($subs -join ',')"
    $desc = Find-Id-Scrolling "DescBox"; $descText = if ($desc) { Get-Value $desc } else { "" }
    Check "V-093j" ($descText -match "メモ1行目[\r\n]+2行目") "メモ(改行つき)が入る: $($descText -replace '[\r\n]+','/')"
    Select-Section "実装"; Start-Sleep -Milliseconds 700
    Check "V-093k" (((Row-Texts "議事録") -join " ") -match "完了") "ステータス「完了」のタスクは完了で入る"
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 700
    Check "V-093l" ((Task-Titles) -contains "買い物") "セクション空欄の 買い物 は「未分類」セクションに入る"
    $null = Shot "J1-imported"

    # ── Shift_JIS の CSV ──
    [System.Text.Encoding]::RegisterProvider([System.Text.CodePagesEncodingProvider]::Instance)
    $sjis = Join-Path $dir "in-sjis.csv"
    [IO.File]::WriteAllBytes($sjis, [System.Text.Encoding]::GetEncoding(932).GetBytes("タイトル,セクション`r`n日本語のタスク,仕事`r`n"))
    Group-Menu $g "CSV からタスクを追加…"
    Picker-Confirm $sjis; Start-Sleep -Milliseconds 1200
    Check "V-093m" (Visible-Contains "1 件のタスクを追加します") "Shift_JIS の CSV も読める(プレビュー 1 件)"
    Press-Dialog "追加"; Start-Sleep -Milliseconds 1200; Press-Dialog "OK"; Start-Sleep -Milliseconds 700
    Select-Section "仕事"; Start-Sleep -Milliseconds 700
    Check "V-093n" ((Task-Titles) -contains "日本語のタスク") "Shift_JIS の日本語が文字化けせずに取り込まれる: $((Task-Titles) -join ',')"

    # ── 異常な CSV ──
    $bad = Join-Path $dir "in-bad.csv"
    [IO.File]::WriteAllText($bad, "セクション,期限`r`n仕事,2026-01-01`r`n", (New-Object System.Text.UTF8Encoding($true)))
    Group-Menu $g "CSV からタスクを追加…"
    Picker-Confirm $bad; Start-Sleep -Milliseconds 1200
    Check "V-093o" (Visible-Contains "「タイトル」の列がありません") "「タイトル」の列が無い CSV は、取り込めない旨を案内する"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600

    # ── CSV のエクスポート(V-094) ──
    $out = Join-Path $dir "out.csv"
    Group-Menu $g "CSV にエクスポート…"
    Picker-Confirm $out; Start-Sleep -Milliseconds 1500
    Check "V-094a" (Test-Path $out) "エクスポートのファイルができる"
    Check "V-094b" (Visible-Contains "件のタスクをエクスポートしました") "完了の案内が出る"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    $bytes = [IO.File]::ReadAllBytes($out)
    Check "V-094c" ($bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) "BOM つき UTF-8(Excel で文字化けしない)"
    $text = [IO.File]::ReadAllText($out)
    Check "V-094d" ($text -like "タイトル,セクション,ステータス,期限,通知,タグ,フラグ,今日のタスク,メモ,サブタスク*") "見出し行が取り込みと同じ書式"
    Check "V-094e" (($text -match "レポート作成,設計,進行中,2026-12-01 17:00,2026-12-01 09:00,重要;報告,1,1,") -and ($text -match "構成\|下書き") -and ($text -match "議事録,実装,完了")) "全項目が書き出される(今日のタスク・サブタスク・完了も)"
    Check "V-094f" ($text -match 'メモ1行目\r?\n2行目') "メモの改行は引用符で囲まれて保たれる"

    # 往復: 書き出した CSV を別グループへ取り込む
    Add-Group "往復先"
    Group-Menu "往復先" "CSV からタスクを追加…"
    Picker-Confirm $out; Start-Sleep -Milliseconds 1200
    Check "V-094g" (Visible-Contains "4 件のタスクを追加します") "書き出した CSV をそのまま別グループへ取り込める(4 件)"
    Press-Dialog "追加"; Start-Sleep -Milliseconds 1500; Press-Dialog "OK"; Start-Sleep -Milliseconds 800
    Select-Section "設計" 1; Start-Sleep -Milliseconds 700
    Check "V-094h" ((Task-Titles) -contains "レポート作成") "往復先の設計セクションに レポート作成 が入る"

    # テンプレート
    $tpl = Join-Path $dir "template.csv"
    Group-Menu $g "CSV のテンプレートを保存…"
    Picker-Confirm $tpl; Start-Sleep -Milliseconds 1200
    Check "V-094i" ((Test-Path $tpl) -and (Visible-Contains "テンプレートを保存しました")) "テンプレートを保存でき、案内が出る"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    Check "V-094j" (([IO.File]::ReadAllText($tpl) -split "`n").Count -ge 3) "テンプレートは見出し + 例の行"

    # セクションのエクスポート
    $secOut = Join-Path $dir "section.csv"
    Click-El (Find-TreeItem "設計" 0) -Right; Start-Sleep -Milliseconds 700
    Click-MenuItem "CSV にエクスポート…"; Start-Sleep -Milliseconds 900
    Picker-Confirm $secOut; Start-Sleep -Milliseconds 1200; Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    $sec = [IO.File]::ReadAllText($secOut)
    Check "V-094k" (($sec -match "レポート作成") -and -not ($sec -match "議事録")) "セクションのエクスポートは、そのセクションのタスクだけ"

    # ── Markdown(V-095) ──
    Group-Menu $g "Markdown で出力…"
    Check "V-095a" ((Find-El -Name "完了済みのタスクを含める" -Type $CT::CheckBox -Timeout 2) -ne $null) "Markdown のダイアログにオプション(完了済み・メモ・期限とタグ)がある"
    $null = Shot "J1-markdown-dialog"
    Press-Dialog "クリップボードにコピー"; Start-Sleep -Milliseconds 1000
    Check "V-095b" (Visible-Contains "クリップボードにコピーしました") "コピーの案内が出る"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    $md = Clip-Text
    Check "V-095c" (($md -match "(?m)^# マイタスク") -and ($md -match "(?m)^## 設計") -and ($md -match "(?m)^## 実装")) "グループ・セクションの見出し"
    Check "V-095d" ($md -match "- \[ \] ⚑? ?☀ レポート作成 📅 2026-12-01 17:00 #重要 #報告") "タスク行(今日の印・期限・タグ): $(($md -split "`n" | Where-Object { $_ -match 'レポート作成' }) -join '|')"
    Check "V-095e" (($md -match "(?m)^  - \[ \] 構成") -and ($md -match "(?m)^  > メモ1行目") -and ($md -match "(?m)^  > 2行目")) "サブタスク(入れ子)とメモ(引用)"
    Check "V-095f" ($md -match "- \[x\] 議事録") "完了済みは - [x]"

    # オプションを外す
    Group-Menu $g "Markdown で出力…"
    foreach ($o in "完了済みのタスクを含める", "メモを含める", "期限・タグを含める") { Set-ToggleState $o $false }
    Press-Dialog "クリップボードにコピー"; Start-Sleep -Milliseconds 1000; Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    $md2 = Clip-Text
    Check "V-095g" (-not ($md2 -match "議事録") -and -not ($md2 -match "メモ1行目") -and -not ($md2 -match "📅") -and -not ($md2 -match "#重要") -and ($md2 -match "レポート作成")) "オプションを外すと、完了済み・メモ・期限・タグが出ない"

    # ファイルに保存
    $mdFile = Join-Path $dir "out.md"
    Group-Menu $g "Markdown で出力…"
    Press-Dialog "ファイルに保存…"; Start-Sleep -Milliseconds 900
    Picker-Confirm $mdFile; Start-Sleep -Milliseconds 1200
    Check "V-095h" ((Test-Path $mdFile) -and ([IO.File]::ReadAllText($mdFile) -match "# マイタスク")) "Markdown をファイルに保存できる(.md)"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600

    # 未分類グループの出力
    Add-Task "x"
    Click-El (Find-TreeItem "📥 未分類") -Right; Start-Sleep -Milliseconds 700
    Click-MenuItem "Markdown で出力…"; Start-Sleep -Milliseconds 900
    Press-Dialog "クリップボードにコピー"; Start-Sleep -Milliseconds 1000; Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    $md3 = Clip-Text
    Check "V-095i" (($md3 -match "(?m)^# 未分類") -and -not ($md3 -match "(?m)^## ")) "未分類グループは、セクションの見出しなし"
    $null = Shot "J1-end"
}
catch { Check "J1-script-error" $false $_.Exception.Message; $null = Shot "J1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-J1.txt")
