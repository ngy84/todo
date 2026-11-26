# v0.18.12: ガントの全配色(V-123: 6 配色 × ライト / ダーク)、二重起動(V-058)、閉じるボタンでのトレイ格納(V-057 の一部)。
# 新しいデータ(fresh)で起動して始める。画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
# テスト用のプロセス(scratchpad\uibin\ToDo.exe)だけを扱う。ユーザー自身の ToDo は止めない。
# カレンダーは今月の日付だけを選ぶため、月末(最後の 4 日)と月初(1 〜 2 日)は避けて実施する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
function Bar([string]$title) { return @(Find-Named "$title、*")[0] }
function Open-Settings { Invoke-El (Find-El -Name "設定" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 900 }
function Set-Theme([string]$mode, [string]$preset) {
    Open-Settings
    if ($mode) { Pick-ComboItem (@(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "テーマ" })[0]) $mode }
    if ($preset) { Pick-ComboItem (@(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "配色" })[0]) $preset }
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 900
}
function Luma($px) { return 0.299 * $px[0] + 0.587 * $px[1] + 0.114 * $px[2] }
function Test-Procs { return @(Get-Process ToDo -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*\scratchpad\uibin\*" }) }

try {
    $today = Get-Date
    if ($today.Day + 4 -gt [DateTime]::DaysInMonth($today.Year, $today.Month) -or $today.Day -lt 3) { throw "月末(最後の 4 日)・月初(1 〜 2 日)は日付を選べないため、別の日に実施してください" }
    $d = $today.Day

    $null = Start-TestApp -Name g8 -Fresh
    Focus-App
    Add-Group "G"; Add-Section "G" "S"; Select-Section "S" 0
    foreach ($t in "Late", "Span") { Add-Task $t }
    Select-Task "Late"; Pick-Date "期限の日付" ($d - 1); Pick-Date "開始日の日付" ($d - 2)     # 期限切れ(赤)
    Select-Task "Span"; Pick-Date "期限の日付" ($d + 4); Pick-Date "開始日の日付" ($d + 1)      # 未着手のバー
    Click-El (Find-El -Name "ガントチャート表示" -Timeout 3); Start-Sleep -Milliseconds 1500
    Click-El (Find-El -Name "日の表示" -Timeout 2); Start-Sleep -Milliseconds 700
    Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 900

    # ───────── V-123: 全配色 × ライト / ダーク ─────────
    foreach ($mode in "ライト", "ダーク") {
        Set-Theme $mode "スタンダード"
        foreach ($name in "スタンダード", "ウォーム", "クール", "ミント", "ラベンダー", "スレート") {
            if ($name -ne "スタンダード") { Set-Theme $null $name }
            Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 500
            $late = (Bar "Late").Current.BoundingRectangle
            $span = (Bar "Span").Current.BoundingRectangle
            $y1 = [int]($late.Y + $late.Height / 2); $y2 = [int]($span.Y + $span.Height / 2)
            $bg = Pixel-At ([int]($span.X + $span.Width + 120)) $y2                # バーの外の空き(週末でない側を選ぶため複数点の明るい方を採らない: 近い方で比べる)
            $fill = Pixel-At ([int]($span.X + 20)) $y2
            $cap = Pixel-At ([int]($late.X + $late.Width - 6)) $y1
            $lateFill = Pixel-At ([int]($late.X + 6)) $y1
            $bgOk = if ($mode -eq "ダーク") { (Luma $bg) -lt 110 } else { (Luma $bg) -gt 150 }
            Check "V-123-$mode-$name" ($bgOk -and (Pixels-Differ $bg $fill 25) -and (Pixels-Differ $lateFill $cap 40)) "$mode/${name}: 背景 $($bg -join ',') / バー $($fill -join ',') / 期限切れの赤 $($cap -join ',') (バーの左 $($lateFill -join ','))"
            if ($name -in "ウォーム", "スレート") { $null = Shot "N8-gantt-$mode-$name" }
        }
    }
    Set-Theme "ライト" "スタンダード"

    # ───────── V-058 二重起動 / V-057 閉じるでトレイへ格納 ─────────
    $before = Test-Procs
    $p2 = Start-Process $script:ExePath -PassThru            # 同じデータフォルダ(環境変数のまま)で、もう 1 つ起動する
    Start-Sleep -Seconds 5
    $after = Test-Procs
    Check "V-058a" ($after.Count -eq $before.Count) "二重起動しても、プロセスは増えない(後から起動した方は終了する): $($before.Count) → $($after.Count)"
    Check "V-058b" ((Get-Root).Current.BoundingRectangle.Width -gt 100) "既存のウィンドウが表示されている"

    $win = (Get-Root).GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $win.Close(); Start-Sleep -Seconds 2
    $alive = Test-Procs
    $hidden = $true
    try { $w2 = (Get-Root).Current.BoundingRectangle; $hidden = ($w2.IsEmpty -or $w2.Width -lt 50) } catch { $hidden = $true }
    $p = Get-AppProcess; $p.Refresh()
    Check "V-057a" ($alive.Count -ge 1) "閉じるボタンでもプロセスは残る(常駐)"
    Check "V-057b" ($p.MainWindowHandle -eq [IntPtr]::Zero -or $hidden) "閉じるボタンでウィンドウは隠れる(タスクバーからも消える)"

    $null = Start-Process $script:ExePath -PassThru           # トレイ格納中にもう一度起動すると、ウィンドウが前面に戻る
    Start-Sleep -Seconds 4
    $p = Get-AppProcess; $p.Refresh()
    Check "V-058c" ($p.MainWindowHandle -ne [IntPtr]::Zero -and (Test-Procs).Count -eq $alive.Count) "トレイ格納中にもう一度起動すると、既存のウィンドウが前面に出る(プロセスは増えない)"
    $null = Shot "N8-restored"
}
catch { Check "N8-script-error" $false ($_.Exception.Message + " @ " + (($_.ScriptStackTrace -split "`n")[0..1] -join " | ")) ; $null = Shot "N8-error" }
finally { Test-Procs | Stop-Process -Force -ErrorAction SilentlyContinue }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N8.txt")
