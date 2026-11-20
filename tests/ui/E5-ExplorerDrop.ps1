# グループ E(続き): 実際の Explorer から複数ファイルをドラッグ&ドロップ(V-060)。開いた Explorer の窓だけを閉じる。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$src = Join-Path $script:Scratch "att-src\many"
$data = Join-Path $script:Scratch "data-e\attachments"
function Stored-Count { return @(Get-ChildItem $data -Recurse -File -ErrorAction SilentlyContinue).Count }

function Open-Explorer([string]$folder) {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $before = @($root.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.NativeWindowHandle })
    Start-Process explorer.exe -ArgumentList "`"$folder`""
    for ($i = 0; $i -lt 30; $i++) {
        Start-Sleep -Milliseconds 400
        $w = @($root.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.ClassName -eq "CabinetWClass" -and $_.Current.NativeWindowHandle -notin $before })[0]
        if ($w) { return $w }
    }
    throw "Explorer の窓が開きません"
}

Ensure-ManyFiles   # f01〜f51(無いとドロップしても「ファイルが見つかりません」になる)
try {
    Focus-App
    Select-Section "未分類" 0
    Add-Task "X1"; Select-Task "X1"; Start-Sleep -Milliseconds 1000
    $before = Stored-Count

    $win = Open-Explorer $src
    try {
        # 窓を右側の空き領域へ移動(アプリの窓は最前面に固定されているため、重ならない位置に置く)
        $t = $win.GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
        $t.Move(-1500, 120); $t.Resize(700, 700)   # アプリの窓(左端 300)と重ならないよう、左のモニター(X < 0)に置く
        Start-Sleep -Milliseconds 1200
        # 一覧の項目をすべて選択
        $items = @($win.FindAll($TS::Descendants, (Cond-Type $CT::ListItem)) | Where-Object { -not $_.Current.IsOffscreen })
        Check "V-060k-pre" ($items.Count -ge 10) "Explorer に項目が表示されている: $($items.Count) 件(表示分)"
        $first = $items[0]
        $first.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        $first.SetFocus(); Start-Sleep -Milliseconds 300
        [System.Windows.Forms.SendKeys]::SendWait("^a"); Start-Sleep -Milliseconds 600

        # 先頭の項目からアプリの詳細ペインへドラッグ
        $fr = $first.Current.BoundingRectangle   # 行の中央は空白のことがあるため、アイコン/名前の上(左寄り)を掴む
        $from = @([int]($fr.X + 45), [int]($fr.Y + $fr.Height / 2))
        $target = Center (Find-El -Name "ファイルを添付")
        [UiNative]::SetCursorPos($from[0], $from[1]) | Out-Null; Start-Sleep -Milliseconds 400
        [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
        for ($i = 0; $i -lt 12; $i++) { [UiNative]::mouse_event(1, -6, 0, 0, 0); Start-Sleep -Milliseconds 30 }
        $cur = [System.Windows.Forms.Cursor]::Position
        for ($i = 1; $i -le 30; $i++) {
            [UiNative]::SetCursorPos([int]($cur.X + ($target[0] - $cur.X) * $i / 30), [int]($cur.Y + ($target[1] - $cur.Y) * $i / 30)) | Out-Null
            Start-Sleep -Milliseconds 40
        }
        [UiNative]::mouse_event(1, 1, 0, 0, 0); Start-Sleep -Milliseconds 100
        [UiNative]::SetCursorPos($target[0], $target[1]) | Out-Null; Start-Sleep -Milliseconds 800
        [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 5000
    }
    finally { try { $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }   # 自分で開いた窓だけ閉じる

    Focus-App
    $added = (Stored-Count) - $before
    $msg = Visible-Contains "ファイルまで"
    Check "V-060k" (($added -eq 50) -and $msg) "Explorer から 51 ファイルをドロップ: $added 件が添付され、51 個目は上限として案内される(案内=$msg)"
    if ($msg) { Press-Dialog "OK" }
    $null = Shot "E5-after"
}
catch { Check "E5-script-error" $false $_.Exception.Message; $null = Shot "E5-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-E5.txt")
