# かんばんのドラッグの取り直し(行き過ぎない座標補正つき)と、再起動後の保持
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\KanbanHelpers.ps1"

try {
    Focus-App
    Select-Section "未分類" 0
    # かんばん表示にする。セクションを選んでいるとき、「セクション別」のトグルはかんばんのときだけ出る(一覧では出ない)
    if (-not (Find-El -Name "セクション別に表示" -Timeout 1)) { Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1500 }
    Set-ToggleState "セクション別に表示" $false   # レーンなしの状態で並べ替えを確かめる

    $headerY = (Center (Column-Header "完了"))[1]
    Drag-Card "K2" ((Column-X "完了") + 100) ($headerY + 200)
    Check "V-013e" ((Card-Column "K2") -eq "完了") "ドラッグで 完了 の列へ移動: $(Card-Column 'K2')"

    # 同じ列内の並べ替え(完了 列の K2 を K4 の上へ)
    $y2 = (Center (Card "K2"))[1]; $y4 = (Center (Card "K4"))[1]
    $before = if ($y2 -lt $y4) { "K2,K4" } else { "K4,K2" }
    $targetY = if ($y2 -lt $y4) { $y4 + 60 } else { $y4 - 20 }
    Drag-Card "K2" ((Center (Card "K4"))[0]) $targetY
    $y2 = (Center (Card "K2"))[1]; $y4 = (Center (Card "K4"))[1]
    $after = if ($y2 -lt $y4) { "K2,K4" } else { "K4,K2" }
    Check "V-014b" ($before -ne $after) "完了列の中で並べ替え: $before → $after"

    # リストへ戻して反映を確認し、再起動して保持を確認
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1200
    Select-Section "未分類" 0
    Check "V-013h" (((Row-Texts "K2") -join " ") -match "完了") "リストにもステータスが反映される: $((Row-Texts 'K2') -join '/')"
    Stop-TestApp; Start-Sleep -Milliseconds 800
    $null = Start-TestApp -Name c
    Select-Section "未分類" 0
    Check "V-013i" ((((Row-Texts "K2") -join " ") -match "完了") -and (((Row-Texts "K1") -join " ") -match "進行中")) "再起動後もステータスが保持される: K1=$((Row-Texts 'K1') -join '/') K2=$((Row-Texts 'K2') -join '/')"
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1500
    $y2 = (Center (Card "K2"))[1]; $y4 = (Center (Card "K4"))[1]
    $afterRestart = if ($y2 -lt $y4) { "K2,K4" } else { "K4,K2" }
    Check "V-014c" ($afterRestart -eq $after) "再起動後もカードの順序が保持される: $afterRestart"
}
catch { Check "C4-script-error" $false $_.Exception.Message; $null = Shot "C4-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-C4.txt")
