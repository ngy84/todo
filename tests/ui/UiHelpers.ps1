<#
  画面操作テスト用のヘルパー(UI Automation + マウス/キー操作)。
  使い方: . tests\ui\UiHelpers.ps1 の後に Start-TestApp -Name <名前> -Fresh ... を呼ぶ。
  - テストは必ず検証用のデータフォルダ(TODO_DATA_DIR)で起動し、本番データを触らない。
  - アプリは $ExePath(既定: scratch の uibin)から起動する。ビルドは別途行う。
  - 起動したプロセスの PID を状態ファイルに保存し、別の PowerShell 呼び出しからも操作できる。
#>
param()

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Windows.Forms, System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class UiNative {
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(int flags, int dx, int dy, int data, int extra);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, int flags, int extra);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
}
"@

$script:Scratch = "C:\Users\u2060\AppData\Local\Temp\claude\2025541ae2135576\1d1bd394-7f20-44cc-896c-aa4a846608a7\scratchpad"
$script:ExePath = Join-Path $Scratch "uibin\ToDo.exe"
$script:StateFile = Join-Path $Scratch "uistate.json"
$script:ShotDir = Join-Path $Scratch "shots"
New-Item -ItemType Directory $script:ShotDir -Force | Out-Null
$script:Results = New-Object System.Collections.Generic.List[string]
# ウィンドウの左端の位置。画面の左端にマウスを置くとクリップボード管理ツール(Clibor)が最前面に出てくるため、左端から離す
$script:WinX = 300

$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
$PC = [System.Windows.Automation.PropertyCondition]

# ───────── アプリの起動・終了 ─────────

function Start-TestApp {
    param([string]$Name = "default", [switch]$Fresh, [string[]]$AppArgs = @(), [int]$WaitSeconds = 30)
    $dataDir = Join-Path $script:Scratch "data-$Name"
    if ($Fresh) { Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue }
    $env:TODO_DATA_DIR = $dataDir
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process $script:ExePath -ArgumentList $AppArgs -PassThru
    $deadline = (Get-Date).AddSeconds($WaitSeconds)
    while ((Get-Date) -lt $deadline) {
        $p.Refresh()
        if ($p.HasExited) { throw "アプリが起動直後に終了しました(exit=$($p.ExitCode))" }
        if ($p.MainWindowHandle -ne [IntPtr]::Zero) { break }
        Start-Sleep -Milliseconds 100
    }
    $startupMs = $sw.ElapsedMilliseconds
    if ($p.MainWindowHandle -eq [IntPtr]::Zero) { throw "ウィンドウが表示されません" }
    @{ pid = $p.Id; dataDir = $dataDir; startupMs = $startupMs } | ConvertTo-Json | Set-Content $script:StateFile
    Start-Sleep -Milliseconds 800
    Pin-Window
    return $startupMs
}

function Get-State { Get-Content $script:StateFile -Raw | ConvertFrom-Json }

function Get-AppProcess {
    $s = Get-State
    $p = Get-Process -Id $s.pid -ErrorAction Stop
    $p.Refresh()
    return $p
}

# テスト用に起動したアプリだけを終了する(実行ファイルのパスが $ExePath のものに限る。ユーザーの ToDo や他のプロセスは触らない)
function Stop-TestApp {
    foreach ($p in @(Get-Process ToDo -ErrorAction SilentlyContinue)) {
        if ($p.Path -eq $script:ExePath) { Stop-Process -Id $p.Id -Force -ErrorAction SilentlyContinue; $p.WaitForExit(5000) | Out-Null }
    }
    [GC]::Collect()
}
function SqliteRelease { [GC]::Collect() }

# ウィンドウを最前面・固定位置にする(他のウィンドウにクリックを奪われないように)
function Pin-Window {
    $p = Get-AppProcess
    [UiNative]::ShowWindow($p.MainWindowHandle, 9) | Out-Null
    [UiNative]::SetWindowPos($p.MainWindowHandle, [IntPtr](-1), $script:WinX, 40, 1500, 950, 0x0040) | Out-Null
    Focus-App
}

function Focus-App {
    $p = Get-AppProcess
    [UiNative]::keybd_event(0x12, 0, 0, 0); [UiNative]::keybd_event(0x12, 0, 2, 0)
    [UiNative]::SetForegroundWindow($p.MainWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 250
}

# ───────── 要素の検索 ─────────

function Get-Root {
    $p = Get-AppProcess
    return $AE::FromHandle($p.MainWindowHandle)
}

function Cond-Name([string]$name) { New-Object $PC ($AE::NameProperty), $name }
function Cond-Id([string]$id) { New-Object $PC ($AE::AutomationIdProperty), $id }
function Cond-Type($type) { New-Object $PC ($AE::ControlTypeProperty), $type }

# 名前または AutomationId で要素を探す(最大 $Timeout 秒待つ)。見つからなければ $null
function Find-El {
    param([string]$Name, [string]$Id, $Type, [double]$Timeout = 3, $Scope = $null)
    $deadline = (Get-Date).AddSeconds($Timeout)
    do {
        $root = if ($Scope) { $Scope } else { Get-Root }
        $cond = if ($Id) { Cond-Id $Id } else { Cond-Name $Name }
        $found = $root.FindAll($TS::Descendants, $cond)
        foreach ($e in $found) {
            if ($Type -and $e.Current.ControlType -ne $Type) { continue }
            if (-not $e.Current.IsOffscreen) { return $e }
        }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    return $null
}

function Find-All {
    param($Type, $Scope = $null)
    $root = if ($Scope) { $Scope } else { Get-Root }
    return @($root.FindAll($TS::Descendants, (Cond-Type $Type)) | Where-Object { -not $_.Current.IsOffscreen })
}

# 画面に見えているテキストをすべて返す(検証用)
function Get-VisibleTexts {
    param($Scope = $null)
    $root = if ($Scope) { $Scope } else { Get-Root }
    return @($root.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | Where-Object { -not $_.Current.IsOffscreen } | ForEach-Object { $_.Current.Name } | Where-Object { $_ })
}

function Has-Text([string]$text, [double]$Timeout = 2) {
    $deadline = (Get-Date).AddSeconds($Timeout)
    do {
        if ((Get-VisibleTexts) -contains $text) { return $true }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    return $false
}

function Has-TextLike([string]$pattern, [double]$Timeout = 2) {
    $deadline = (Get-Date).AddSeconds($Timeout)
    do {
        if ((Get-VisibleTexts | Where-Object { $_ -like $pattern }).Count -gt 0) { return $true }
        Start-Sleep -Milliseconds 150
    } while ((Get-Date) -lt $deadline)
    return $false
}

# ───────── 操作 ─────────

function Center($el) {
    $r = $el.Current.BoundingRectangle
    return @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
}

# マウスを実際の移動として動かす(絶対座標の mouse_event)。SetCursorPos はカーソルを動かすだけでポインターのイベントを
# 発生させないため、ホバー(PointerEntered / PointerMoved / PointerExited)を確かめるときはこちらを使う。
function Move-Mouse([int]$x, [int]$y) {
    $w = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Width
    $h = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds.Height
    $ax = [int][Math]::Round($x * 65535.0 / ($w - 1)); $ay = [int][Math]::Round($y * 65535.0 / ($h - 1))
    [UiNative]::mouse_event(0x8001, $ax, $ay, 0, 0)     # MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE
    Start-Sleep -Milliseconds 120
}
# 現在位置から目的地まで、少しずつ動かす(窓の外へ出る動きなどを再現する)
function Move-Mouse-Smooth([int]$x, [int]$y, [int]$steps = 12) {
    $cur = [System.Windows.Forms.Cursor]::Position
    for ($i = 1; $i -le $steps; $i++) {
        Move-Mouse ([int]($cur.X + ($x - $cur.X) * $i / $steps)) ([int]($cur.Y + ($y - $cur.Y) * $i / $steps))
    }
}
# 画面の 1 画素の色(RGB)。要素の見た目(「…」が出ているか)を画素の差で判定するときに使う
function Pixel-At([int]$x, [int]$y) {
    Add-Type -AssemblyName System.Drawing
    $bmp = New-Object System.Drawing.Bitmap 1, 1
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($x, $y, 0, 0, (New-Object System.Drawing.Size 1, 1))
    $c = $bmp.GetPixel(0, 0); $g.Dispose(); $bmp.Dispose()
    return @($c.R, $c.G, $c.B)
}
# 2 点の色が違うか(各チャンネルの差の最大が しきい値 より大きい)
function Pixels-Differ($a, $b, [int]$threshold = 10) {
    $d = 0; for ($i = 0; $i -lt 3; $i++) { $d = [Math]::Max($d, [Math]::Abs($a[$i] - $b[$i])) }
    return $d -gt $threshold
}

function Mouse-Click([int]$x, [int]$y, [switch]$Right, [switch]$Double) {
    [UiNative]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 250
    $down = if ($Right) { 8 } else { 2 }; $up = if ($Right) { 16 } else { 4 }
    $times = if ($Double) { 2 } else { 1 }
    for ($i = 0; $i -lt $times; $i++) {
        [UiNative]::mouse_event($down, 0, 0, 0, 0); Start-Sleep -Milliseconds 100
        [UiNative]::mouse_event($up, 0, 0, 0, 0); Start-Sleep -Milliseconds 100
    }
    Start-Sleep -Milliseconds 500
}

function Click-El($el, [switch]$Right, [switch]$Double) {
    if (-not $el) { throw "Click-El: 要素が null" }
    $c = Center $el
    Mouse-Click $c[0] $c[1] -Right:$Right -Double:$Double
}

# InvokePattern があればそれ、無ければクリック
function Invoke-El($el) {
    if (-not $el) { throw "Invoke-El: 要素が null" }
    $pattern = $null
    if ($el.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
        $pattern.Invoke(); Start-Sleep -Milliseconds 500
    } else { Click-El $el }
}

function Set-Text($el, [string]$text) {
    if (-not $el) { throw "Set-Text: 要素が null" }
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    $pattern.SetValue($text)
}

function Get-Value($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern)
    return $pattern.Current.Value
}

function Select-El($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select(); Start-Sleep -Milliseconds 500
}

function Get-Toggle($el) {
    $pattern = $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
    return $pattern.Current.ToggleState -eq [System.Windows.Automation.ToggleState]::On
}

# テキスト入力欄に値を入れて Enter を押す(クイック追加欄など)
function Type-Enter($el, [string]$text) {
    Set-Text $el $text
    Focus-App
    $el.SetFocus()
    Start-Sleep -Milliseconds 150
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Start-Sleep -Milliseconds 700
}

function Send-Keys([string]$keys) {
    Focus-App
    [System.Windows.Forms.SendKeys]::SendWait($keys)
    Start-Sleep -Milliseconds 500
}

# 開いているダイアログのボタンを名前で押す
function Press-Dialog([string]$button) {
    Start-Sleep -Milliseconds 350   # ダイアログの表示アニメーションが終わる前にクリックすると、ボタンの位置がずれて効かないことがある
    $b = Find-El -Name $button -Type $CT::Button -Timeout 4
    if (-not $b) { throw "ダイアログのボタン '$button' が見つかりません" }
    Click-El $b
}

# ダイアログが開いている間のみ存在する要素の確認
function Dialog-Open { return (Find-El -Name "キャンセル" -Type $CT::Button -Timeout 0.5) -ne $null -or (Find-El -Name "閉じる" -Type $CT::Button -Timeout 0.5) -ne $null -or (Find-El -Name "OK" -Type $CT::Button -Timeout 0.5) -ne $null }

# ───────── 記録 ─────────

# スクリーンショットはアプリのウィンドウ領域だけを保存する(他のウィンドウの内容を写さない)
function Shot([string]$name) {
    $p = Get-AppProcess
    $r = $AE::FromHandle($p.MainWindowHandle).Current.BoundingRectangle
    $x = [Math]::Max(0, [int]$r.X); $y = [Math]::Max(0, [int]$r.Y)
    $w = [int]$r.Width; $h = [int]$r.Height
    if ($w -le 0 -or $h -le 0) { $x = 0; $y = 0; $w = 1920; $h = 1200 }
    $b = New-Object System.Drawing.Bitmap $w, $h
    [System.Drawing.Graphics]::FromImage($b).CopyFromScreen($x, $y, 0, 0, $b.Size)
    $path = Join-Path $script:ShotDir "$name.png"
    $b.Save($path); $b.Dispose()
    return $path
}

function Check([string]$id, [bool]$ok, [string]$note = "") {
    $line = "{0}: {1} {2}" -f $id, $(if ($ok) { "PASS" } else { "FAIL" }), $note
    $script:Results.Add($line)
    Write-Output $line
}

function Dump-Tree {
    param([int]$Max = 80, $Scope = $null)
    $root = if ($Scope) { $Scope } else { Get-Root }
    $i = 0
    foreach ($e in $root.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) {
        if ($e.Current.IsOffscreen) { continue }
        "[{0}] {1} | id={2} | {3}" -f $e.Current.ControlType.ProgrammaticName.Replace("ControlType.", ""), $e.Current.Name, $e.Current.AutomationId, $e.Current.BoundingRectangle
        if (++$i -ge $Max) { break }
    }
}
