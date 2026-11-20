# かんばんの取り直し(列幅の調整後): 3 列が収まる・完了列へのドラッグ・リストへの反映・再起動後の保持
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"
. "$PSScriptRoot\KanbanHelpers.ps1"

try {
    Stop-TestApp; Start-Sleep -Milliseconds 800   # 前のスクリプトのアプリが残っていると、起動しても単一起動で終了する
    $null = Start-TestApp -Name c
    Select-Section "未分類" 0
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1500
    Set-ToggleState "セクション別に表示" $false   # 「セクション別」の既定は ON(一覧とかんばんで共有)。カードの所属表示を見るため OFF にする
    $null = Shot "C3-board"

    # 3 列すべてがボードの表示領域(中央ペイン)に収まる
    $paneRight = ((Find-El -Id "SearchBox").Current.BoundingRectangle.Right)
    $done = Column-Header "完了"
    $addButton = Find-El -Name "列(ステータス)を追加" -Timeout 2
    Check "V-013j" (($done -ne $null) -and ((Center $done)[0] + 100 -le $paneRight)) "3 列目(完了)が表示領域に収まる(右端 $([int]$paneRight))"
    Check "V-013k" ($addButton -ne $null) "『＋ 列を追加』ボタンが表示される"

    $texts = @((Card "K2").FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
    Check "V-016c" (($texts -contains "未分類") -and ($texts -notcontains "マイタスク / 未分類")) "カードの所属表示はセクション名のみ: $($texts -join ' / ')"

    $headerY = (Center (Column-Header "完了"))[1]
    Drag-Card "K2" ((Column-X "完了") + 80) ($headerY + 160)
    Check "V-013e" ((Card-Column "K2") -eq "完了") "ドラッグで 完了 の列へ移動: $(Card-Column 'K2')"

    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1200
    Select-Section "未分類" 0
    $k2 = Row-Texts "K2"
    Check "V-013h" (($k2 -join " ") -match "完了") "リストにもステータスが反映される: K2=$($k2 -join '/')"
    Stop-TestApp; Start-Sleep -Milliseconds 800
    Stop-TestApp; Start-Sleep -Milliseconds 800   # 前のスクリプトのアプリが残っていると、起動しても単一起動で終了する
    $null = Start-TestApp -Name c
    Select-Section "未分類" 0
    Check "V-013i" (((Row-Texts "K2") -join " ") -match "完了") "再起動後もステータスが保持される"
}
catch { Check "C3-script-error" $false $_.Exception.Message; $null = Shot "C3-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-C3.txt")
