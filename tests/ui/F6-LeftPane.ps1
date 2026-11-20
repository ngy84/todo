# グループ F(続き): v0.7.10(M9 9-3)左ペインの操作性(V-082)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Nav-Full-Visible { $e = Find-El -Id "SmartViewList" -Timeout 1; return ($e -ne $null -and -not $e.Current.IsOffscreen) }   # 展開時の左ナビ(ビューの一覧)

function Rect-Of([string]$name) {
    $el = Find-El -Name $name -Type $CT::Button -Timeout 2
    if (-not $el) { return $null }
    return $el.Current.BoundingRectangle
}

try {
    $null = Start-TestApp -Name k -Fresh
    Focus-App
    Select-Section "未分類" 0
    $win = (Get-Root).Current.BoundingRectangle

    # ── 展開時 ──
    $toggleFull = Rect-Of "ナビゲーションの開閉"
    $settingsFull = Rect-Of "設定"
    Check "V-082a" ($toggleFull -ne $null -and $toggleFull.Y - $win.Y -lt 90) "展開時: 開閉トグルが左ペインの上部にある: Y=$([int]($toggleFull.Y - $win.Y))"
    Check "V-082b" ($settingsFull -ne $null -and ($win.Y + $win.Height) - ($settingsFull.Y + $settingsFull.Height) -lt 40) "展開時: 設定ボタンが一番下にある"

    # ── 折りたたみ時 ──
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800
    $toggleRail = Rect-Of "ナビゲーションの開閉"
    $settingsRail = Rect-Of "設定(レール)"
    Check "V-082c" ($toggleRail -ne $null -and [Math]::Abs($toggleRail.X - $toggleFull.X) -le 6 -and [Math]::Abs($toggleRail.Y - $toggleFull.Y) -le 6) "開閉トグルの位置が展開時と折りたたみ時で同じ(クリックし直さず同じ場所を押せる): 展開 ($([int]$toggleFull.X),$([int]$toggleFull.Y)) / 折りたたみ ($([int]$toggleRail.X),$([int]$toggleRail.Y))"
    Check "V-082d" ($settingsRail -ne $null -and ($win.Y + $win.Height) - ($settingsRail.Y + $settingsRail.Height) -lt 40) "折りたたみ時も設定ボタンが一番下にある"

    # 同じ場所をもう一度押すと展開に戻る
    $cx = [int]($toggleRail.X + $toggleRail.Width / 2); $cy = [int]($toggleRail.Y + $toggleRail.Height / 2)
    Mouse-Click $cx $cy; Start-Sleep -Milliseconds 800
    Check "V-082e" (Nav-Full-Visible) "同じ位置のクリックで展開に戻る"

    # ── レールの並び・設定 ──
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800
    $ys = @("今日", "期限切れ", "フラグ付き", "すべて") | ForEach-Object { (Rect-Of $_).Y }
    $sorted = $true; for ($i = 1; $i -lt $ys.Count; $i++) { if ($ys[$i] -le $ys[$i-1]) { $sorted = $false } }
    Check "V-082f" $sorted "レールの並びが展開時と同じ(今日 → 期限切れ → フラグ付き → すべて)"
    Invoke-El (Find-El -Name "期限切れ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900
    Check "V-082g" ((Header-Text) -like "*期限切れ*") "レールからビューを切り替えられる: $(Header-Text)"
    $null = Shot "F6-rail"

    Invoke-El (Find-El -Name "設定(レール)" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900
    Check "V-082h" (Dialog-Open) "レールの設定ボタンで設定画面が開く"
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 500

    # ── 展開時のアイコン(目視用のスクリーンショット) ──
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800
    $null = Shot "F6-expanded-icons"
    Check "V-082i" ($true) "展開時に各項目のテキストの左にアイコン(今日・期限切れ・フラグ付き・すべて・設定、見出しのタグ・グループ)が表示される: スクリーンショット F6-expanded-icons を目視"
}
catch { Check "F6-script-error" $false $_.Exception.Message; $null = Shot "F6-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F6.txt")
