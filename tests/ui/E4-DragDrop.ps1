# グループ E(続き): ドラッグ&ドロップによる添付(V-060)。別ウィンドウ(DragSource.ps1)からアプリの詳細ペインへドラッグする。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$src = Join-Path $script:Scratch "att-src"
$data = Join-Path $script:Scratch "data-e\attachments"
function Stored-Count { return @(Get-ChildItem $data -Recurse -File -ErrorAction SilentlyContinue).Count }

function Drag-From-Source([string[]]$files, [string]$taskTitle) {
    $psExe = "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe"
    $listFile = Join-Path $script:Scratch "drag-files.txt"
    Set-Content -LiteralPath $listFile -Value $files -Encoding UTF8
    $arg = @("-STA", "-NoProfile", "-File", "`"$PSScriptRoot\DragSource.ps1`"", "-ListFile", "`"$listFile`"", "-X", "1560", "-Y", "300")
    $proc = Start-Process $psExe -ArgumentList $arg -PassThru
    try {
        $win = $null
        for ($i = 0; $i -lt 40 -and -not $win; $i++) {
            Start-Sleep -Milliseconds 300
            $win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst($TS::Children, (New-Object $PC ($AE::NameProperty), "DragSource-TodoTest"))
        }
        if (-not $win) { throw "ドラッグ元のウィンドウが開きません" }
        $r = $win.Current.BoundingRectangle
        $from = @([int]($r.X + $r.Width / 2), [int]($r.Y + $r.Height / 2))
        # ドロップ先: 詳細ペインの「添付ファイル」見出しの付近
        $target = Center (Find-El -Name "ファイルを添付")
        [UiNative]::SetCursorPos($from[0], $from[1]) | Out-Null; Start-Sleep -Milliseconds 400
        [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
        for ($i = 0; $i -lt 10; $i++) { [UiNative]::mouse_event(1, -6, 0, 0, 0); Start-Sleep -Milliseconds 30 }
        $cur = [System.Windows.Forms.Cursor]::Position
        for ($i = 1; $i -le 30; $i++) {
            [UiNative]::SetCursorPos([int]($cur.X + ($target[0] - $cur.X) * $i / 30), [int]($cur.Y + ($target[1] - $cur.Y) * $i / 30)) | Out-Null
            Start-Sleep -Milliseconds 40
        }
        [UiNative]::mouse_event(1, 1, 0, 0, 0); Start-Sleep -Milliseconds 100
        [UiNative]::SetCursorPos($target[0], $target[1]) | Out-Null; Start-Sleep -Milliseconds 800
        [UiNative]::mouse_event(4, 0, 0, 0, 0); Start-Sleep -Milliseconds 3000
    }
    finally { if (-not $proc.HasExited) { Stop-Process -Id $proc.Id -Force } }   # 自分で起動したドラッグ元だけ終了する
}

Ensure-ManyFiles   # f01〜f51(無いとドロップしても「ファイルが見つかりません」になる)
try {
    Focus-App
    Select-Section "未分類" 0
    if (-not (Find-TaskRow "P2")) { Add-Task "P2" }
    Select-Task "P2"; Start-Sleep -Milliseconds 1000

    # ── 3 ファイルのドロップ ──
    $before = Stored-Count
    Drag-From-Source @((Join-Path $src "note.txt"), (Join-Path $src "report.pdf"), (Join-Path $src "photo.png")) "P2"
    Focus-App
    Check "V-060i" ((Stored-Count) -eq ($before + 3)) "ドラッグ&ドロップで 3 ファイルが添付される(実体 $before → $(Stored-Count))"
    $null = Shot "E4-dropped"

    # ── 20 ファイルのドロップ(WinRT の StorageItems の取りこぼしを確認) ──
    Add-Task "P3"; Select-Task "P3"; Start-Sleep -Milliseconds 1000
    $before = Stored-Count
    $files = 1..20 | ForEach-Object { Join-Path $src ("many\f{0:00}.txt" -f $_) }
    Drag-From-Source $files "P3"
    Focus-App
    $added = (Stored-Count) - $before
    Check "V-060j" ($added -eq 20) "ドラッグ&ドロップで 20 ファイルを添付: $added 件が添付された"
}
catch { Check "E4-script-error" $false $_.Exception.Message; $null = Shot "E4-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-E4.txt")
