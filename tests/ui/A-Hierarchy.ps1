# グループ A: 階層・タスク・サブタスク(V-001〜V-006)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    $ms = Start-TestApp -Name a -Fresh
    Check "V-071" ($ms -le 2500) "起動(新規 DB・Debug ビルド)まで $ms ms"
    Focus-App   # 起動直後にクリックしても、ウィンドウが前面に出ていないと最初のクリックが効かないことがある

    # 初期状態: 最初のグループ「マイタスク」と「未分類」
    $names = Tree-Names
    Check "V-001a" (($names -contains "マイタスク") -and ($names -contains "未分類")) "初回起動のグループ: $($names -join ',')"

    # グループ追加 → 「未分類」セクションが自動生成される
    Add-Group "仕事"
    $names = Tree-Names
    Check "V-001b" (($names -contains "仕事") -and (@($names | Where-Object { $_ -eq "未分類" }).Count -eq 2)) "グループ追加: $($names -join ',')"

    # セクション追加
    Add-Section "仕事" "設計"
    $names = Tree-Names
    Check "A-section-add" ($names -contains "設計") "セクション追加: $($names -join ',')"

    # タスク追加(仕事/設計)
    Select-Section "設計"
    foreach ($t in "要件整理", "画面設計", "レビュー") { Add-Task $t }
    $titles = Task-Titles
    Check "A-task-add" (($titles -join ",") -eq "要件整理,画面設計,レビュー") "タスク追加: $($titles -join ',')"
    $null = Shot "A1-tasks"
}
catch { Check "A-script-error" $false $_.Exception.Message; $null = Shot "A-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-A.txt")
