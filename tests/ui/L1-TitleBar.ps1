# v0.12.0: 独自のタイトルバー(V-100・V-101)。新しいデータ(fresh)で起動して始める。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Win { return (Get-Root) }
function Win-Rect { return (Win).Current.BoundingRectangle }
function Nav-Full-Visible { $e = Find-El -Id "SmartViewList" -Timeout 1; return ($e -ne $null -and -not $e.Current.IsOffscreen) }
function Rail-Visible { return (Find-El -Name "今日" -Type $CT::Button -Timeout 1) -ne $null }
function Burger { return Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 3 }
function Rect-Of($el) { return $el.Current.BoundingRectangle }
function Resize([double]$w, [double]$h) {
    $t = (Win).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1200
}

try {
    $null = Start-TestApp -Name l -Fresh
    Focus-App
    $win = Win-Rect

    # ── 寸法(V-100) ──
    $b = Rect-Of (Burger)
    Check "V-100e" (([int]$b.Width -eq 28) -and ([int]$b.Height -eq 28)) "ハンバーガーは 28 x 28: $([int]$b.Width) x $([int]$b.Height)"
    $views = Find-El -Id "SmartViewList" -Timeout 2
    $firstView = (Rect-Of $views).Y
    Check "V-100f" (($b.Y + $b.Height - $win.Y) -le 40) "ハンバーガーの下端がタイトルバーの高さ(約 32)に収まる: 下端=$([int]($b.Y + $b.Height - $win.Y))"
    # 角丸のボタンが非アクティブ(ホバーなし)でも見える: ボタンの縁の内側と外側で色が違う
    Move-Mouse ([int]($win.X + 900)) ([int]($win.Y + 500))
    $cx = [int]($b.X + $b.Width / 2); $cy = [int]($b.Y + $b.Height / 2)
    $inside = Pixel-At $cx ($cy + 10)
    $outside = Pixel-At ([int]($b.X - 6)) ($cy + 10)
    Check "V-100g" (Pixels-Differ $inside $outside 2) "ハンバーガーは押していなくても、背景(塗り)で形が見える: 中 $($inside -join ',') / 外 $($outside -join ',')"
    $null = Shot "L1-start"

    # ── 左ナビの開閉(広い。V-100h) ──
    Check "V-100h" ((Nav-Full-Visible) -and -not (Rail-Visible)) "既定は左ナビを展開(広い)"
    $pos0 = Rect-Of (Burger)
    Invoke-El (Burger); Start-Sleep -Milliseconds 900
    Check "V-100i" ((Rail-Visible) -and -not (Nav-Full-Visible)) "ハンバーガーでレールに折りたたむ"
    $pos1 = Rect-Of (Burger)
    Check "V-100j" (([Math]::Abs($pos1.X - $pos0.X) -le 1) -and ([Math]::Abs($pos1.Y - $pos0.Y) -le 1)) "折りたたんでもハンバーガーの位置は同じ"
    # レールのアイコンボタンの大きさ・位置
    $rail = @("今日", "期限切れ", "フラグ付き", "すべて") | ForEach-Object { Rect-Of (Find-El -Name $_ -Type $CT::Button -Timeout 2) }
    $setRail = Rect-Of (Find-El -Name "設定(レール)" -Type $CT::Button -Timeout 2)
    Check "V-100k" ((@($rail + $setRail | Where-Object { [int]$_.Width -eq 28 -and [int]$_.Height -eq 28 }).Count -eq 5)) "レールのアイコンボタン(今日〜設定)は 5 つとも 28 x 28: $((@($rail + $setRail) | ForEach-Object { "$([int]$_.Width)x$([int]$_.Height)" }) -join ' ')"
    $centerBurger = $pos1.X + $pos1.Width / 2; $centerRail = $rail[0].X + $rail[0].Width / 2
    Check "V-100l" ([Math]::Abs($centerBurger - $centerRail) -le 2) "ハンバーガーの中心がレールのボタンの中心と同じ縦線上: $([int]$centerBurger) / $([int]$centerRail)"
    # レールのボタンも非アクティブで形が見える(「フラグ付き」は選択されていない)
    $fr = $rail[2]; $fx = [int]($fr.X + $fr.Width / 2); $fy = [int]($fr.Y + $fr.Height / 2)
    $ins = Pixel-At $fx ($fy + 12); $outs = Pixel-At ([int]($fr.X - 6)) ($fy + 12)
    Check "V-100m" (Pixels-Differ $ins $outs 2) "レールのボタン(非選択)も塗りで形が見える: 中 $($ins -join ',') / 外 $($outs -join ',')"
    $null = Shot "L1-rail"
    Invoke-El (Burger); Start-Sleep -Milliseconds 900
    Check "V-100n" ((Nav-Full-Visible) -and -not (Rail-Visible)) "もう一度押すと展開に戻る"

    # ── ドラッグ・最大化(V-100o・p) ──
    $w0 = Win-Rect
    $sx = [int]($w0.X + 700); $sy = [int]($w0.Y + 14)
    Move-Mouse $sx $sy; Start-Sleep -Milliseconds 200
    [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 200
    for ($i = 1; $i -le 10; $i++) { [UiNative]::SetCursorPos($sx + 10 * $i, $sy + 6 * $i) | Out-Null; Start-Sleep -Milliseconds 30 }
    [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 600
    $w1 = Win-Rect
    Check "V-100o" (([Math]::Abs($w1.X - $w0.X) -ge 60) -or ([Math]::Abs($w1.Y - $w0.Y) -ge 30)) "タイトルバーの空き(中央)をドラッグするとウィンドウが動く: ($([int]$w0.X),$([int]$w0.Y)) → ($([int]$w1.X),$([int]$w1.Y))"
    Pin-Window; Start-Sleep -Milliseconds 600
    $w2 = Win-Rect
    # ダブルクリックで最大化
    $dx = [int]($w2.X + 700); $dy = [int]($w2.Y + 14)
    Mouse-Click $dx $dy -Double; Start-Sleep -Milliseconds 1000
    $w3 = Win-Rect
    Check "V-100p" (($w3.Width -gt $w2.Width + 100) -or ($w3.Height -gt $w2.Height + 100) -or ($w3.X -lt $w2.X - 50)) "タイトルバーのダブルクリックで最大化: $([int]$w2.Width)x$([int]$w2.Height) → $([int]$w3.Width)x$([int]$w3.Height)"
    $null = Shot "L1-maximized"
    Mouse-Click ([int]($w3.X + 700)) ([int]($w3.Y + 14)) -Double; Start-Sleep -Milliseconds 1000
    Pin-Window; Start-Sleep -Milliseconds 800

    # ── システムのウィンドウ操作ボタンが使える(V-100q) ──
    $minBtn = Find-El -Id "Minimize" -Timeout 2
    $maxBtn = Find-El -Id "Maximize" -Timeout 2
    if (-not $maxBtn) { $maxBtn = Find-El -Id "Restore" -Timeout 1 }
    $clsBtn = Find-El -Id "Close" -Timeout 2
    Check "V-100q" (($minBtn -ne $null) -and ($maxBtn -ne $null) -and ($clsBtn -ne $null)) "右にシステムのウィンドウ操作ボタン(最小化・最大化・閉じる)がある"
    if ($clsBtn) {
        $cr = Rect-Of $clsBtn; $br = Rect-Of (Burger)
        Check "V-100r" (($cr.X + $cr.Width) -le ($win.X + $win.Width + 20) -and $cr.Y -lt $win.Y + 40) "ウィンドウ操作ボタンは右上、ハンバーガーと重ならない"
    }

    # ── 狭い幅(360): 収まる・ハンバーガーでオーバーレイ(V-100s) ──
    Resize 360 700
    $win = Win-Rect
    $b = Rect-Of (Burger)
    Check "V-100s" (($b.X -ge $win.X) -and ($b.X + $b.Width -le $win.X + $win.Width)) "360 でもハンバーガーが収まる: x=$([int]($b.X - $win.X))"
    $cls = Rect-Of (Find-El -Id "Close" -Timeout 2)
    Check "V-100t" (($b.X + $b.Width) -lt $cls.X) "360 でもハンバーガーと「閉じる」ボタンが重ならない"
    Check "V-100u" (-not (Nav-Full-Visible)) "360 では左ナビは出ていない"
    Invoke-El (Burger); Start-Sleep -Milliseconds 900
    Check "V-100v" (Nav-Full-Visible) "ハンバーガーで左ナビが全面オーバーレイとして開く"
    $null = Shot "L1-360-nav"
    Invoke-El (Burger); Start-Sleep -Milliseconds 900
    Check "V-100w" (-not (Nav-Full-Visible)) "もう一度押すと、オーバーレイが閉じる"
    Resize 1400 900; Pin-Window
}
catch { Check "L1-script-error" $false $_.Exception.Message; $null = Shot "L1-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-L1.txt")
