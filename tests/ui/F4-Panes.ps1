# グループ F(続き): v0.7.8(M8 8-5)ペインの開閉(V-080)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function List-Width { return (Find-El -Name "タスク一覧" -Type $CT::List -Timeout 2).Current.BoundingRectangle.Width }
function Rail-Visible { return (Find-El -Name "今日" -Type $CT::Button -Timeout 1) -ne $null }   # レールの「今日」ボタン(展開時のビューは一覧の項目)
function Nav-Full-Visible { $e = Find-El -Id "SmartViewList" -Timeout 1; return ($e -ne $null -and -not $e.Current.IsOffscreen) }   # 展開時の左ナビ(ビューの一覧)

try {
    $null = Start-TestApp -Name i -Fresh
    Focus-App
    Select-Section "未分類" 0
    # タスクを追加すると、その(最後に追加した)タスクが選択されて詳細が出る。タスク未選択の状態は、追加の前に確認する
    Check "V-080a" (-not (Detail-Visible)) "タスクを選択していないときは詳細ペインを出さない(中央が広い)"
    $wNone = List-Width
    Add-Task "P1"; Add-Task "P2"

    # ── 詳細ペイン ──
    Select-Task "P1"; Start-Sleep -Milliseconds 800
    Check "V-080b" (Detail-Visible) "タスクを選択すると詳細ペインが表示される"
    $wOpen = List-Width
    Check "V-080c" ($wOpen -lt $wNone) "詳細が出ると一覧は狭くなる: $wNone → $wOpen"

    Invoke-El (Find-El -Name "詳細を閉じる" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-080d" (-not (Detail-Visible)) "「✕」で詳細ペインを閉じられる"
    Check "V-080e" ((List-Width) -gt $wOpen) "閉じると中央(一覧)が広がる: $wOpen → $(List-Width)"
    Check "V-080f" ($null -ne (Find-El -Name "詳細を開く" -Type $CT::Button -Timeout 2)) "ツールバーに「詳細を開く」が出る"

    Select-Task "P2"; Start-Sleep -Milliseconds 800
    Check "V-080g" (-not (Detail-Visible)) "閉じている間は、別のタスクを選択しても自動では開かない"

    Invoke-El (Find-El -Name "詳細を開く" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-080h" (Detail-Visible) "「詳細を開く」で開く"
    Invoke-El (Find-El -Name "詳細を閉じる" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 500
    $row = Find-TaskRow "P1"; Click-El $row -Double; Start-Sleep -Milliseconds 800
    Check "V-080i" (Detail-Visible) "一覧の行のダブルクリックで開く"
    Invoke-El (Find-El -Name "詳細を閉じる" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 500
    $row = Find-TaskRow "P1"; Click-El $row; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 800
    Check "V-080j" (Detail-Visible) "一覧で Enter を押すと開く"

    # ── 左ナビ ──
    Check "V-080k" ((Nav-Full-Visible) -and -not (Rail-Visible)) "既定では左ナビは展開されている"
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-080l" ((Rail-Visible) -and -not (Nav-Full-Visible)) "折りたたむとアイコンのみのレールになる"
    $wRail = List-Width
    Invoke-El (Find-El -Name "今日" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900
    Check "V-080m" ((Header-Text) -like "*今日*") "レールの「今日」でビューを切り替えられる: $(Header-Text)"
    Invoke-El (Find-El -Name "すべて" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900
    Check "V-080n" ((Header-Text) -like "*すべて*") "レールの「すべて」でビューを切り替えられる"

    # 両方の状態が再起動後も保たれる(詳細は開いた状態、ナビは折りたたみ)
    Select-Task "P1"; Start-Sleep -Milliseconds 800   # タスクを選んでいないと詳細ペインは出ないため、選んでから閉じる
    Invoke-El (Find-El -Name "詳細を閉じる" -Type $CT::Button -Timeout 2) 2>$null
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name i; Focus-App; Start-Sleep -Milliseconds 1800
    Check "V-080o" (Rail-Visible) "再起動後も左ナビは折りたたまれたまま"
    Invoke-El (Find-El -Name "すべて" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800   # 左ナビはレールなので、レールのボタンで切り替える
    Select-Task "P1"; Start-Sleep -Milliseconds 800
    Check "V-080p" (-not (Detail-Visible)) "再起動後も詳細ペインは閉じたまま"

    # 展開・開く で元に戻す
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-080q" ((Nav-Full-Visible) -and -not (Rail-Visible)) "「展開」で左ナビが元に戻る"
    Invoke-El (Find-El -Name "詳細を開く" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700

    # ── 狭い幅 ──
    $w = Get-Root; $t = $w.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $r = $w.Current.BoundingRectangle
    $t.Resize(800, [double]$r.Height); Start-Sleep -Milliseconds 1000
    Check "V-080r" (Rail-Visible) "ウィンドウ幅が中(< 900)だと、左ナビはレールになる"
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-080s" (Nav-Full-Visible) "狭くても、ユーザーが展開すると展開したままになる"
    $t.Resize(1400, [double]$r.Height); Start-Sleep -Milliseconds 1000
    Check "V-080t" (Nav-Full-Visible) "幅が戻ると展開のまま(折りたたみ設定は変わらない)"
    $null = Shot "F4-panes"
}
catch { Check "F4-script-error" $false $_.Exception.Message; $null = Shot "F4-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F4.txt")
