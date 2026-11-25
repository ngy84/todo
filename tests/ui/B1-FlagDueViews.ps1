# グループ B: フラグ・期限・スマートビュー(V-020・V-021・V-042・V-044)。B 用データ(fresh)のアプリに続けて操作する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    Focus-App
    # 開いたままのカレンダーを閉じる
    Send-Keys "{ESC}"
    Select-Section "未分類" 0

    # ── 期限(日付のみ): 昨日 / 今日 / 先の日付 ──
    # 日付は実施日から決める(カレンダーは今月だけを使うため、月初・月末は避ける)
    $today = Get-Date
    if ($today.Day -lt 2 -or $today.Day + 2 -gt [DateTime]::DaysInMonth($today.Year, $today.Month)) { throw "月初(1 日)・月末(最後の 2 日)は日付を選べないため、別の日に実施してください" }
    $yDay = $today.Day - 1; $fDay = $today.Day + 2
    Select-Task "レポート作成"; Pick-Date "期限の日付" $yDay          # 昨日(期限切れ)
    Select-Task "会議準備";     Pick-Date "期限の日付" $today.Day    # 今日
    Select-Task "買い物";       Pick-Date "期限の日付" $fDay         # 未来
    $t = Row-Texts "レポート作成"
    Check "V-020a" (@($t | Where-Object { $_ -like "*$($today.Month)/$yDay(*" }).Count -gt 0) "期限のみ設定が一覧に表示される: $($t -join '/')"
    Check "V-021a" ((View-Label "期限切れ") -like "*(1)*") "期限切れビューの件数が 1 件: $(View-Label '期限切れ')"
    Check "V-044a" ((View-Label "今日") -like "*(1)*") "今日ビューの件数が 1 件: $(View-Label '今日')"

    # 期限切れビュー
    Select-View "期限切れ"
    Check "V-021b" ((Task-Titles) -join "," -eq "レポート作成") "期限切れビューには期限を過ぎた未完了のみ: $((Task-Titles) -join ',')"
    Check "V-044b" ((Header-Text) -eq "期限切れ") "ヘッダーがビュー名になる: $(Header-Text)"
    # 今日ビュー
    Select-View "今日"
    Check "V-044c" ((Task-Titles) -join "," -eq "会議準備") "今日ビューには今日が期限のタスクのみ: $((Task-Titles) -join ',')"
    # すべてビュー: 期限順(昨日 → 今日 → 未来 → 期限なし)
    Select-View "すべて"
    $titles = (Task-Titles) -join ","
    Check "V-044d" ($titles -eq "レポート作成,会議準備,買い物,請求書") "すべてビューは期限順(期限なしは末尾): $titles"
    # 横断ビューでは所属(グループ / 未分類)が行に表示される
    $texts = Row-Texts "会議準備"
    Check "V-044e" (@($texts | Where-Object { $_ -like "*マイタスク / 未分類*" }).Count -gt 0) "横断ビューの行に所属が表示される: $($texts -join '/')"

    # ── フラグ ──
    Select-Section "未分類" 0
    Click-El (Row-Button "会議準備" "フラグ")
    Start-Sleep -Milliseconds 700
    # フラグのボタンの ⚑ / ⚐ は UI オートメーションの文字として読めないため、「フラグ付き」ビューの件数で確かめる
    Check "V-042a" ((View-Label "フラグ付き") -like "*(1)*") "行のフラグをワンクリックで切り替え(フラグ付きビューの件数が 1 になる): $(View-Label 'フラグ付き')"
    Select-View "フラグ付き"
    Check "V-042b" ((Task-Titles) -join "," -eq "会議準備") "フラグ付きビューにだけ表示される: $((Task-Titles) -join ',')"
    # 詳細ペインのフラグ切替でも解除できる
    Select-Task "会議準備"
    Click-El (Find-El -Id "FlagToggle")
    Start-Sleep -Milliseconds 800
    Check "V-042c" ((Task-Titles).Count -eq 0) "詳細ペインからフラグを外すとビューから消える"

    # ── 通知のみ(期限なし)・期限のみ・両方・なし(V-020) ──
    Select-Section "未分類" 0
    Select-Task "請求書"
    Invoke-El (Find-El -Name "通知のクイック設定"); Start-Sleep -Milliseconds 400
    Click-MenuItem "明日の朝(9:00)"
    Start-Sleep -Milliseconds 800
    $t = Row-Texts "請求書"
    Check "V-020b" (@($t | Where-Object { $_ -like "*🔔*" }).Count -gt 0) "通知のみ(期限なし)が設定できる: $($t -join '/')"
    Check "V-020c" (@(Row-Texts "請求書" | Where-Object { $_ -like "*📅*" }).Count -eq 0) "通知だけで期限は設定されない"
    $null = Shot "B1-final"
}
catch { Check "B1-script-error" $false $_.Exception.Message; $null = Shot "B1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-B1.txt")
