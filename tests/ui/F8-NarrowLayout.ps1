# グループ F(続き): v0.7.12(M9 9-5)最低幅 360 DIP とレスポンシブ・レイアウト(V-084)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Win { return (Get-Root) }
function Resize([double]$w, [double]$h) {
    $t = (Win).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1200
}
function Back-Visible { return (Find-El -Name "一覧へ戻る" -Type $CT::Button -Timeout 1) -ne $null }
function Rail-Visible { return (Find-El -Name "今日" -Type $CT::Button -Timeout 1) -ne $null }   # レールの「今日」ボタン(展開時のビューは一覧の項目)
function Menu-Button-Visible { return (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 1) -ne $null }   # タイトルバーのハンバーガー(v0.12.0 で 1 つに統一)
function Settings-Button-Visible { return (Find-El -Name "設定(狭い幅)" -Type $CT::Button -Timeout 1) -ne $null }
function Nav-Full-Visible { $e = Find-El -Id "SmartViewList" -Timeout 1; return ($e -ne $null -and -not $e.Current.IsOffscreen) }   # 展開時の左ナビ(ビューの一覧)

try {
    $null = Start-TestApp -Name m -Fresh
    Focus-App
    Select-Section "未分類" 0
    Add-Task "N1"; Add-Task "N2"

    # ── 最小サイズ ──
    Resize 300 300
    $r = (Win).Current.BoundingRectangle
    Check "V-084a" ([Math]::Abs($r.Width) -ge 360 -and $r.Height -ge 480) "ウィンドウは 360 x 480 DIP(以上)より小さくならない: 実測 $([int]$r.Width) x $([int]$r.Height)(画面の拡大率により px は異なる)"
    $null = Shot "F8-360"

    # ── 狭い(最小幅): レール + 一覧、詳細は全面に重ねる ──
    Check "V-084b" ((Menu-Button-Visible) -and (Settings-Button-Visible) -and (-not (Rail-Visible))) "最小幅では左のバーは出ず、ハンバーガーと設定のボタンだけが表示される"
    Check "V-084c" ((Find-TaskRow "N1") -ne $null) "最小幅でも一覧が表示される"
    Check "V-084d" (-not (Detail-Visible)) "タスクを開く前は詳細は出ない(1 ペイン)"
    $row = Find-TaskRow "N1"; Click-El $row; Start-Sleep -Milliseconds 900
    Check "V-084e" ((Back-Visible) -and (Detail-Visible)) "行をタップすると、詳細が全面に重なり「← 戻る」が出る"
    $null = Shot "F8-360-detail"
    Invoke-El (Find-El -Name "一覧へ戻る" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-084f" ((-not (Back-Visible)) -and (-not (Detail-Visible)) -and ((Find-TaskRow "N1") -ne $null)) "「← 戻る」で一覧へ戻る(選択は維持)"
    # 同じ行をもう一度タップすると再び開く
    Click-El (Find-TaskRow "N1"); Start-Sleep -Milliseconds 900
    Check "V-084g" (Detail-Visible) "戻ったあと、同じ行をタップするとまた詳細が開く"
    Invoke-El (Find-El -Name "一覧へ戻る" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 600

    # 一覧の余白(行以外)をクリックしても、詳細は開かない
    $list = Find-El -Name "タスク一覧" -Type $CT::List -Timeout 2
    $lr = $list.Current.BoundingRectangle
    Mouse-Click ([int]($lr.X + $lr.Width / 2)) ([int]($lr.Y + $lr.Height - 8)); Start-Sleep -Milliseconds 800
    Check "V-084n" ((-not (Back-Visible)) -and (-not (Detail-Visible))) "一覧の余白(行以外)をクリックしても詳細は開かない"

    # ── 左ナビ: 全面オーバーレイ ──
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800
    Check "V-084h" (Nav-Full-Visible) "ハンバーガーで、左ナビが全面オーバーレイとして開く"
    $null = Shot "F8-360-nav"
    Invoke-El (Find-El -Name "今日" -Timeout 2); Start-Sleep -Milliseconds 900
    Check "V-084i" ((-not (Nav-Full-Visible)) -and ((Header-Text) -like "*今日*")) "ビューを選ぶとオーバーレイは閉じ、そのビューが開く: $(Header-Text)"

    # ── ダイアログ ──
    Invoke-El (Find-El -Name "設定(狭い幅)" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 1000
    Check "V-084j" (Dialog-Open) "最小幅でも設定ボタンから設定画面が開く"
    $null = Shot "F8-360-settings"
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 500

    # ── 中(800): レール + 一覧 + 詳細 ──
    Resize 800 800
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    $nodes = Find-TreeItem "未分類" 0
    if ($nodes) { Click-El $nodes; Start-Sleep -Milliseconds 900 }
    Select-Task "N1"; Start-Sleep -Milliseconds 900
    Check "V-084k" ((Detail-Visible) -and (-not (Back-Visible))) "中(800): 詳細は右のペインに並んで表示される(「← 戻る」は出ない)"
    Check "V-084l" (Rail-Visible) "中(800): 左ナビはレール"
    $null = Shot "F8-800"

    # ── 広い(1200) ──
    Resize 1200 800
    Check "V-084m" (Nav-Full-Visible) "広い(1200): 左ナビが展開されている"
    $null = Shot "F8-1200"
}
catch { Check "F8-script-error" $false $_.Exception.Message; $null = Shot "F8-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F8.txt")
