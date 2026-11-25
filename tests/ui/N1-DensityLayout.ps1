# v0.17.0〜v0.17.2: 画面の密度(V-125)・一覧の行の段分け(V-126)・チェックボックス/フラグの幅(V-127)。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。新しいデータ(fresh)で起動して始める。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Resize([double]$w, [double]$h) {
    $t = (Get-Root).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1300
}
function Open-Settings { Invoke-El (Find-El -Name "設定" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 900 }
function Close-Settings { Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800 }
function Row-Rect([string]$title) { return (Find-TaskRow $title).Current.BoundingRectangle }
function Add-Tag([string]$name) {
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit -Timeout 3
    Focus-App; $edit.SetFocus(); Start-Sleep -Milliseconds 200
    Set-Text $edit $name; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 900
}
# 行の中で、指定の文字を含む補助行(TextBlock)を探す
function Sub-Line([string]$title, [string]$part) {
    foreach ($n in (Row-Texts $title)) { if ($n -like "*$part*") { return $n } }
    return $null
}

try {
    # ───────── 準備 ─────────
    $null = Start-TestApp -Name n -Fresh
    Focus-App
    Add-Group "G1"; Add-Section "G1" "S1"; Select-Section "S1" 0
    Add-Task "T1"; Add-Task "T2"
    Select-Task "T1"
    # 期限・通知は明日(カレンダーは今月だけを使うため、月末は避ける)
    $tomorrow = (Get-Date).AddDays(1)
    if ($tomorrow.Month -ne (Get-Date).Month) { throw "月末は明日の日付を選べないため、別の日に実施してください" }
    Pick-Date "期限の日付" $tomorrow.Day
    Pick-Date "通知の日付" $tomorrow.Day
    Add-Tag "急ぎ"
    Start-Sleep -Milliseconds 600
    Select-View "すべて"; Start-Sleep -Milliseconds 800
    Resize 1500 950   # 広い

    # ───────── V-126: 段分け ─────────
    # 広い: 期限・タグ・通知が同じ 1 本の補助行にある
    $wide = Sub-Line "T1" "#急ぎ"
    Check "V-126a" ($wide -and $wide -like "*📅*" -and $wide -like "*🔔*" -and $wide -like "*G1 / S1*") "広い: 1 本の補助行にセクション・期限・タグ・通知がある: $wide"
    $null = Shot "N1-wide"

    Resize 800 900   # 中
    $tags = Sub-Line "T1" "#急ぎ"; $due = Sub-Line "T1" "📅"
    Check "V-126b" ($tags -and $due -and ($tags -ne $due)) "中: タグ・通知は期限とは別の段になる: [$due] / [$tags]"
    Check "V-126c" ($due -like "*G1 / S1*" -and $tags -like "*🔔*" -and $tags -notlike "*📅*") "中: 1 段目にセクション・期限(グループ名つき)、2 段目にタグ・通知: [$due] / [$tags]"
    $null = Shot "N1-medium"

    Resize 500 900   # 狭い(< 700)
    $d3 = Sub-Line "T1" "📅"; $t3 = Sub-Line "T1" "#急ぎ"
    $loc = $null; foreach ($n in (Row-Texts "T1")) { if ($n -eq "S1") { $loc = $n } }
    Check "V-126d" ($loc -eq "S1") "狭い: 1 段目はセクション名のみ(グループ名なし): $loc"
    Check "V-126e" ($d3 -and $t3 -and ($d3 -ne $t3) -and $d3 -notlike "*#急ぎ*" -and $d3 -notlike "*G1*" -and $t3 -like "*🔔*") "狭い: 2 段目に期限、3 段目にタグ・通知: [$d3] / [$t3]"
    $rowT2 = Row-Texts "T2"
    $emptyOk = @($rowT2 | Where-Object { $_ -ne "" }).Count
    Check "V-126f" ($emptyOk -le 3) "狭い: 期限・タグのないタスクに余分な段が出ない(テキスト $emptyOk 件: $($rowT2 -join ' | '))"
    $null = Shot "N1-narrow"
    # 見出し: セクション選択時はセクション名のみ
    Invoke-El (Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 800
    $node = Find-TreeItem "S1" 0; if ($node) { Click-El $node; Start-Sleep -Milliseconds 1000 }
    Check "V-126g" ((Header-Text) -eq "S1") "狭い: 画面の見出しがセクション名のみ: $(Header-Text)"
    Resize 1500 950
    Check "V-126h" ((Header-Text) -eq "G1 / S1") "広い: 見出しは「グループ / セクション」に戻る: $(Header-Text)"
    $null = Shot "N1-wide-again"

    # ───────── V-127: チェックボックス・フラグの幅 ─────────
    Select-Section "S1" 0; Start-Sleep -Milliseconds 700
    $row = Find-TaskRow "T1"; $rr = $row.Current.BoundingRectangle
    $chk = $row.FindFirst($TS::Descendants, (Cond-Name "完了"))
    $flag = $row.FindFirst($TS::Descendants, (Cond-Name "フラグ"))
    $title = $row.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
    $cw = $chk.Current.BoundingRectangle.Width; $fw = $flag.Current.BoundingRectangle.Width
    $tl = $title.Current.BoundingRectangle.X - $rr.X
    Check "V-127a" ($cw -le 28) "チェックボックスの幅が 28 以下: $cw"
    Check "V-127b" ($fw -le 32) "フラグのボタンの幅が 32 以下: $fw"
    Check "V-127c" ($tl -le 75) "行の左端からタイトルまで 75 以下: $tl"
    # クリックで動作する
    Click-El $chk; Start-Sleep -Milliseconds 800
    $isDone = Get-Toggle ((Find-TaskRow "T1").FindFirst($TS::Descendants, (Cond-Name "完了")))
    Check "V-127d" ($isDone -eq $true) "チェックボックスをクリックして完了(オン)にできる: $isDone"
    $null = Shot "N1-row"
    Click-El (Find-TaskRow "T1").FindFirst($TS::Descendants, (Cond-Name "完了")); Start-Sleep -Milliseconds 600   # 元に戻す
    Click-El (Row-Button "T1" "フラグ"); Start-Sleep -Milliseconds 700
    Check "V-127e" ((View-Label "フラグ付き") -like "*(1)*") "フラグをクリックして切り替えられる: $(View-Label 'フラグ付き')"

    # ───────── V-125: 画面の密度 ─────────
    $std = @{ Row = (Row-Rect "T2").Height; Add = (Find-El -Id "QuickAddBox").Current.BoundingRectangle.Height; Search = (Find-El -Id "SearchBox").Current.BoundingRectangle.Height }
    Open-Settings
    $combo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "画面の密度" })[0]
    Check "V-125a" ($combo -ne $null) "設定に「画面の密度」の選択がある"
    Check "V-125b" ((Combo-Selected $combo) -like "*標準*") "既定は「標準」: $(Combo-Selected $combo)"
    Pick-ComboItem $combo "コンパクト"
    $null = Shot "N1-settings-density"
    Close-Settings
    Check "V-125c" ((Row-Rect "T2").Height -eq $std.Row) "変更しただけでは(再起動するまで)見た目は変わらない: 行 $((Row-Rect 'T2').Height)"
    Stop-TestApp; Start-Sleep -Seconds 2
    $null = Start-TestApp -Name n; Focus-App
    Select-Section "S1" 0; Start-Sleep -Milliseconds 900
    $cmp = @{ Row = (Row-Rect "T2").Height; Add = (Find-El -Id "QuickAddBox").Current.BoundingRectangle.Height; Search = (Find-El -Id "SearchBox").Current.BoundingRectangle.Height }
    Check "V-125d" (($cmp.Add -lt $std.Add) -or ($cmp.Search -lt $std.Search) -or ($cmp.Row -lt $std.Row)) "再起動後、コントロールが小さくなる: 行 $($std.Row)→$($cmp.Row) / 追加欄 $($std.Add)→$($cmp.Add) / 検索 $($std.Search)→$($cmp.Search)"
    $null = Shot "N1-compact"
    Open-Settings
    $combo = @(Find-All $CT::ComboBox | Where-Object { $_.Current.Name -eq "画面の密度" })[0]
    Check "V-125e" ((Combo-Selected $combo) -like "*コンパクト*") "再起動後も選択が保たれている: $(Combo-Selected $combo)"
    Pick-ComboItem $combo "標準"; Close-Settings
    Stop-TestApp; Start-Sleep -Seconds 2
    $null = Start-TestApp -Name n; Focus-App
    Select-Section "S1" 0; Start-Sleep -Milliseconds 900
    $back = (Find-El -Id "QuickAddBox").Current.BoundingRectangle.Height
    Check "V-125f" ($back -eq $std.Add) "標準に戻して再起動すると元の大きさに戻る: $($std.Add)→$back"
    Resize 400 700
    Check "V-125g" ((Find-El -Id "QuickAddBox" -Timeout 2) -ne $null -and (Find-TaskRow "T1") -ne $null) "狭い幅でも一覧・追加欄が使える"
}
catch { Check "N1-script-error" $false $_.Exception.Message; $null = Shot "N1-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N1.txt")

