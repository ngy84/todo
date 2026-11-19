# グループ C(続き): かんばん(V-013〜V-016)。C1 で起動したアプリ(K1〜K3)に続けて操作する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

. "$PSScriptRoot\KanbanHelpers.ps1"


try {
    Focus-App
    Select-Section "未分類" 0

    # 準備: S2 セクション(K4)と、K3 にフラグ・タグ・期限・サブタスクを設定してカード表示を確認できるようにする
    Add-Section "マイタスク" "S2"
    Select-Section "S2"; Add-Task "K4"
    Select-Section "未分類" 0
    Select-Task "K3"; Start-Sleep -Milliseconds 800
    Click-El (Row-Button "K3" "フラグ"); Start-Sleep -Milliseconds 700
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit; Focus-App; $edit.SetFocus(); Set-Text $edit "急ぎ"; Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 1000
    Pick-Date "期限の日付" 19
    Type-Enter (Find-El -Id "SubtaskAddBox") "確認"

    # ── かんばん表示 ──
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1500
    Check "V-013a" ((Header-Text) -eq "マイタスク — かんばん") "かんばん表示に切り替わる: $(Header-Text)"
    $headers = @("未着手", "進行中", "完了") | ForEach-Object { Column-Header $_ }
    Check "V-013b" (@($headers | Where-Object { $_ }).Count -eq 3) "ステータスが列(未着手/進行中/完了)になる"
    $null = Shot "C2-board"
    Check "V-016a" (((Card "K1") -ne $null) -and ((Card "K2") -ne $null) -and ((Card "K3") -ne $null) -and ((Card "K4") -ne $null)) "グループ内の全セクションのタスクがカードになる"
    Check "V-013c" ((Card-Column "K1") -eq "未着手") "K1 は 未着手 の列: $(Card-Column 'K1')"

    # カードの表示項目(タグ・期限・サブタスク進捗)
    $k3 = Card "K3"
    $texts = @($k3.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
    Check "V-016b" (@($texts | Where-Object { $_ -like "*#急ぎ*" }).Count -gt 0 -and ($texts -contains "0/1") -and (@($texts | Where-Object { $_ -like "*11/19*" }).Count -gt 0)) "カードにタグ・期限・サブタスク進捗が表示される: $($texts -join ' / ')"

    # ── カードのドラッグ(列間移動) ──
    $targetX = Column-X "進行中"
    $headerY = (Center (Column-Header "進行中"))[1]
    Drag-Card "K1" ($targetX + 60) ($headerY + 130)
    Check "V-013d" ((Card-Column "K1") -eq "進行中") "ドラッグで 進行中 の列へ移動: $(Card-Column 'K1')"
    Drag-Card "K2" ((Column-X "完了") + 60) ($headerY + 130)
    Check "V-013e" ((Card-Column "K2") -eq "完了") "ドラッグで 完了 の列へ移動: $(Card-Column 'K2')"

    # ── 同じ列内の並べ替え(K3 を K4 の下へ) ──
    $y3 = (Center (Card "K3"))[1]; $y4 = (Center (Card "K4"))[1]
    $order0 = if ($y3 -lt $y4) { "K3,K4" } else { "K4,K3" }
    $target = if ($y3 -lt $y4) { $y4 + 70 } else { $y3 - 70 }
    $colX = (Center (Card "K3"))[0]
    Drag-Card "K3" $colX $target
    $y3 = (Center (Card "K3"))[1]; $y4 = (Center (Card "K4"))[1]
    $order1 = if ($y3 -lt $y4) { "K3,K4" } else { "K4,K3" }
    # 注: 相対移動のドラッグはポインター加速でずれることがある。同じ列内の並べ替えは C4-KanbanDrag.ps1(絶対座標)で確かめる(V-014b)
    Check "V-014a" ($order0 -ne $order1) "同じ列内でカードを並べ替えられる: $order0 → $order1"
    $null = Shot "C2-after-drag"

    # ── キーボード向けの代替: 右クリックメニューの『ステータスを変更』 ──
    Click-El (Card "K4") -Right
    $sub = Find-El -Name "ステータスを変更" -Type $CT::MenuItem -Timeout 3
    Check "V-013f" ($sub -ne $null) "カードの右クリックメニューに『ステータスを変更』がある"
    if ($sub) {
        Invoke-El $sub; Start-Sleep -Milliseconds 600
        Click-MenuItem "完了"
        Start-Sleep -Milliseconds 1200
        Check "V-013g" ((Card-Column "K4") -eq "完了") "メニューからステータスを変更できる: $(Card-Column 'K4')"
    }

    # ── セクション別レーン ──
    Set-ToggleState "セクション別に表示" $true     # 既定は ON(一覧とかんばんで共有)。OFF にされていても ON にする
    Check "V-015a" ((Has-TextLike "未分類*(*)" 3) -and (Has-TextLike "S2*(*)" 3)) "セクションごとのレーンが表示される"
    $null = Shot "C2-swimlane"
    Set-ToggleState "セクション別に表示" $false
    Check "V-015b" (-not (Has-TextLike "S2*(*)" 1)) "「セクション別」を OFF にするとレーンが消える"
    Set-ToggleState "セクション別に表示" $true

    # ── リストへ戻して、状態が一覧に反映されていること + 再起動後の保持(V-013) ──
    Click-El (Find-El -Name "かんばん表示"); Start-Sleep -Milliseconds 1200
    Select-Section "未分類" 0
    $k1 = Row-Texts "K1"; $k2 = Row-Texts "K2"
    Check "V-013h" ((($k1 -join " ") -match "進行中") -and (($k2 -join " ") -match "完了")) "リストにもステータスが反映される: K1=$($k1 -join '/') K2=$($k2 -join '/')"
    Stop-TestApp; Start-Sleep -Milliseconds 800
    $null = Start-TestApp -Name c
    Select-Section "未分類" 0
    $k1 = Row-Texts "K1"; $k2 = Row-Texts "K2"
    Check "V-013i" ((($k1 -join " ") -match "進行中") -and (($k2 -join " ") -match "完了")) "再起動後もステータスが保持される: K1=$($k1 -join '/') K2=$($k2 -join '/')"
}
catch { Check "C2-script-error" $false $_.Exception.Message; $null = Shot "C2-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-C2.txt")
