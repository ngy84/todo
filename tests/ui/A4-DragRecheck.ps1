# V-006b の取り直し: ドラッグ並べ替えの直後の読み取りを、更新が落ち着くまで待って判定する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Wait-Titles([string]$expected, [double]$Timeout = 4) {
    $deadline = (Get-Date).AddSeconds($Timeout)
    do {
        $titles = (Task-Titles) -join ","
        if ($titles -eq $expected) { return $titles }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)
    return $titles
}

try {
    Focus-App
    Select-Section "未分類" 0
    foreach ($t in "D1", "D2", "D3") { Add-Task $t }
    $existing = (Task-Titles) -join ","
    # 要件整理 が先頭にいる前提(上の A3 で移動済み)
    $first = Center (Find-TaskRow "D1"); $last = Center (Find-TaskRow "D3")
    [UiNative]::SetCursorPos($first[0] + 150, $first[1]) | Out-Null; Start-Sleep -Milliseconds 400
    [UiNative]::mouse_event(2, 0, 0, 0, 0); Start-Sleep -Milliseconds 300
    $dy = ($last[1] + 30) - $first[1]
    for ($i = 0; $i -lt 30; $i++) { [UiNative]::mouse_event(1, 0, [int]($dy / 30), 0, 0); Start-Sleep -Milliseconds 40 }
    Start-Sleep -Milliseconds 500; [UiNative]::mouse_event(4, 0, 0, 0, 0)
    $expected = ($existing -replace "D1,D2,D3", "D2,D3,D1")
    $actual = Wait-Titles $expected
    Check "V-006b" ($actual -eq $expected) "ドラッグ並べ替え: $existing → $actual"
}
catch { Check "A4-script-error" $false $_.Exception.Message; $null = Shot "A4-error" }
