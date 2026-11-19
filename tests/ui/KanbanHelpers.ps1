# かんばんのテスト用ヘルパー(C2・C3 で共用)。UiHelpers.ps1 と Common.ps1 を読み込んだ後に使う。
function Card([string]$title) {
    # カードは Border(名前 = タスク名)。同名のテキストと区別するため Group/Custom/Pane の要素を探す
    $root = Get-Root
    foreach ($e in $root.FindAll($TS::Descendants, (Cond-Name $title))) {
        if ($e.Current.IsOffscreen) { continue }
        $type = $e.Current.ControlType
        if ($type -ne $CT::Text -and $type -ne $CT::ListItem) { return $e }
    }
    return $null
}

function Column-Header([string]$name) {
    # 列ヘッダー: 列の見出しテキスト。カード内のテキストと区別するため、y が最も小さいものを採る
    $root = Get-Root
    $cands = @($root.FindAll($TS::Descendants, (Cond-Name $name)) | Where-Object { -not $_.Current.IsOffscreen -and $_.Current.ControlType -eq $CT::Text })
    return $cands | Sort-Object { $_.Current.BoundingRectangle.Y } | Select-Object -First 1
}

# 列の x 範囲の中心(ヘッダーの x を基準にする)
function Column-X([string]$name) { return (Center (Column-Header $name))[0] - 20 }

function Drag-Card([string]$title, [int]$targetX, [int]$targetY) {
    $c = Center (Card $title)
    [UiNative]::SetCursorPos($c[0], $c[1]) | Out-Null; Start-Sleep -Milliseconds 400
    [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
    # ドラッグの開始は相対移動で行う(WinUI がドラッグ操作として認識するため)
    for ($i = 0; $i -lt 12; $i++) { [UiNative]::mouse_event(1, 6, 3, 0, 0); Start-Sleep -Milliseconds 30 }
    # 相対移動はポインター加速で行き過ぎるため、以降は絶対座標で目的地へ近づける
    $cur = [System.Windows.Forms.Cursor]::Position
    for ($i = 1; $i -le 25; $i++) {
        $x = [int]($cur.X + ($targetX - $cur.X) * $i / 25); $y = [int]($cur.Y + ($targetY - $cur.Y) * $i / 25)
        [UiNative]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 40
    }
    # 最終位置で移動イベントを確実に発生させる
    [UiNative]::mouse_event(1, 1, 0, 0, 0); Start-Sleep -Milliseconds 80
    [UiNative]::SetCursorPos($targetX, $targetY) | Out-Null; Start-Sleep -Milliseconds 700
    [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 1500
}

function Card-Column([string]$title) {
    $cx = (Center (Card $title))[0]
    $best = $null; $bestDist = [double]::MaxValue
    foreach ($n in "未着手", "進行中", "完了") {
        $h = Column-Header $n
        if (-not $h) { continue }
        $d = [Math]::Abs((Center $h)[0] - $cx)
        # ヘッダーはカードより左寄り(色の点の右)なので、カード中心との差が最小の列を採る
        if ($d -lt $bestDist) { $bestDist = $d; $best = $n }
    }
    return $best
}
