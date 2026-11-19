# グループ B の準備: B1〜B3 は、B 用の新しいデータ(fresh)のアプリに、次の 4 件のタスクがある状態から続けて操作する。
# 期限の日付(18・19・25 日)は B1 が設定する(今日 = 19 日の前提。実施日が違うときは B1 の日付を直す)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    $null = Start-TestApp -Name b -Fresh
    Focus-App
    Select-Section "未分類" 0
    foreach ($t in "レポート作成", "会議準備", "買い物", "請求書") { Add-Task $t }
    Check "B0" ((@(Task-Titles)).Count -eq 4) "B 用のデータ(タスク 4 件)を作成した: $((Task-Titles) -join ',')"
}
catch { Check "B0-script-error" $false $_.Exception.Message }
$script:Results | Set-Content (Join-Path $script:Scratch "results-B0.txt")
# アプリは起動したまま(B1 以降が続けて操作する)
