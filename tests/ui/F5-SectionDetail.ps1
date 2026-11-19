# グループ F(続き): v0.7.9(M9 9-1・9-2)「セクション別」の統一と共有、詳細ペインの並び・メモ・通知の横並び(V-081)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Top-Of([string]$name, $type) {
    $el = Find-El -Name $name -Type $type -Timeout 2
    if (-not $el) { return $null }
    return $el.Current.BoundingRectangle.Y
}
function Toggle-State($el) { return $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState }

try {
    $null = Start-TestApp -Name j -Fresh
    Focus-App
    Add-Group "G1"; Add-Section "G1" "仕事"
    Select-Section "未分類" 0; Add-Task "U1"
    Select-Section "仕事" 0;   Add-Task "W1"

    # ── 9-1: 「セクション別」の統一と共有 ──
    $g1 = Find-TreeItem "G1"; Click-El $g1; Start-Sleep -Milliseconds 1200
    $toggle = Find-El -Name "セクション別に表示" -Type $CT::Button -Timeout 2
    Check "V-081a" ($toggle -ne $null -and $toggle.Current.ClassName -like "*Toggle*" -or $toggle -ne $null) "グループ選択中の一覧に「セクション別」トグルがある"
    Check "V-081b" ((Toggle-State $toggle) -eq [System.Windows.Automation.ToggleState]::On) "既定は ON(セクションの見出しで分けて表示): 見出し=$((Find-El -Name '仕事 (1)' -Timeout 1) -ne $null)"
    Check "V-081c" ((Find-El -Name "見出し付き" -Timeout 0.5) -eq $null) "「見出し付き」という表現はもう出ない"

    Invoke-El $toggle; Start-Sleep -Milliseconds 1000
    Check "V-081d" ((Find-El -Name "仕事 (1)" -Timeout 1) -eq $null) "OFF にすると見出しが消えて 1 つの一覧になる"

    # かんばんに切り替えても状態が共有される(OFF のまま = レーンなし)
    Invoke-El (Find-El -Name "かんばん表示" -Timeout 2); Start-Sleep -Milliseconds 1500
    $toggle = Find-El -Name "セクション別に表示" -Type $CT::Button -Timeout 2
    Check "V-081e" ($toggle -ne $null -and (Toggle-State $toggle) -eq [System.Windows.Automation.ToggleState]::Off) "かんばんでも同じトグルが表示され、状態(OFF)が一覧と共有される"
    Invoke-El $toggle; Start-Sleep -Milliseconds 1200
    $null = Shot "F5-kanban-lanes"
    Invoke-El (Find-El -Name "かんばん表示" -Timeout 2); Start-Sleep -Milliseconds 1200   # 一覧へ戻す
    Check "V-081f" ((Find-El -Name "仕事 (1)" -Timeout 2) -ne $null) "かんばんで ON にした状態が一覧にも反映される(見出しが出る)"

    # 再起動後も状態が保たれる(OFF にして再起動)
    $toggle = Find-El -Name "セクション別に表示" -Type $CT::Button -Timeout 2; Invoke-El $toggle; Start-Sleep -Milliseconds 800
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name j; Focus-App; Start-Sleep -Milliseconds 1800
    $toggle = Find-El -Name "セクション別に表示" -Type $CT::Button -Timeout 2
    Check "V-081g" ($toggle -ne $null -and (Toggle-State $toggle) -eq [System.Windows.Automation.ToggleState]::Off) "再起動後も「セクション別」の状態が保たれる"

    # ── 9-2: 詳細ペインの並び ──
    Select-Section "未分類" 0; Select-Task "U1"; Start-Sleep -Milliseconds 1000
    $order = @(
        @{ N = "タイトル";            Y = (Top-Of "タイトル" $CT::Edit) },
        @{ N = "サブタスク";          Y = (Top-Of "サブタスクを追加" $CT::Edit) },
        @{ N = "ステータス";          Y = (Top-Of "ステータス" $CT::ComboBox) },
        @{ N = "期限";                Y = (Top-Of "期限の日付" $CT::Button) },
        @{ N = "通知";                Y = (Top-Of "通知の日付" $CT::Button) },
        @{ N = "繰り返し";            Y = (Top-Of "繰り返しを設定" $CT::Button) },
        @{ N = "タグ";                Y = (Top-Of "タグを追加" $CT::Edit) },
        @{ N = "添付";                Y = (Top-Of "ファイルを添付" $CT::Button) },
        @{ N = "メモ";                Y = (Top-Of "メモ" $CT::Edit) }
    )
    $ys = @($order | ForEach-Object { $_.Y })
    $missing = @($order | Where-Object { $null -eq $_.Y } | ForEach-Object { $_.N })
    $sorted = $true; for ($i = 1; $i -lt $ys.Count; $i++) { if ($null -ne $ys[$i] -and $null -ne $ys[$i-1] -and $ys[$i] -le $ys[$i-1]) { $sorted = $false } }
    Check "V-081h" ($sorted -and $missing.Count -eq 0) "詳細ペインの並び: タイトル → サブタスク → ステータス → 期限 → 通知 → 繰り返し → タグ → 添付 → メモ(欠け: $($missing -join ','))"
    Check "V-081i" ($null -eq (Find-El -Name "説明" -Type $CT::Edit -Timeout 0.5)) "旧称「説明」は出ない(「メモ」)"

    # 通知の日付と時刻が同じ行にあり、日付が幅いっぱいでない
    $d = Find-El -Name "通知の日付" -Type $CT::Button -Timeout 2
    $t = Find-El -Name "通知の時刻" -Timeout 2
    $dr = $d.Current.BoundingRectangle; $tr = $t.Current.BoundingRectangle
    Check "V-081j" ([Math]::Abs($dr.Y - $tr.Y) -lt 12 -and $tr.X -gt $dr.X) "通知の日付と時刻が横並び: 日付 Y=$([int]$dr.Y) 時刻 Y=$([int]$tr.Y)"
    Check "V-081k" ($dr.Width -lt 240) "日付は幅いっぱいではない: 幅 $([int]$dr.Width)"
    $null = Shot "F5-detail"
}
catch { Check "F5-script-error" $false $_.Exception.Message; $null = Shot "F5-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F5.txt")
