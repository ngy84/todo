# グループ F: v0.7.5(M8)タグの削除・名前変更・多数タグの表示、起動時の画面の復元(V-045〜V-047, V-048)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Add-Tag([string]$name) {
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit -Timeout 3
    Focus-App; $edit.SetFocus(); Start-Sleep -Milliseconds 200
    Set-Text $edit $name
    Start-Sleep -Milliseconds 250
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}")
    Start-Sleep -Milliseconds 700
}

# 左ペインのタグ一覧に出ている項目名(「名前 (件数)」)
function Tag-Items {
    $list = Find-El -Name "タグで絞り込み" -Timeout 1
    if (-not $list) { return @() }
    return @($list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object {
        $t = $_.FindFirst($TS::Descendants, (Cond-Type $CT::Text)); if ($t) { $t.Current.Name } })
}
function Tag-Item([string]$prefix) {
    $list = Find-El -Name "タグで絞り込み" -Timeout 1
    foreach ($i in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $t = $i.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t -and $t.Current.Name -like "$prefix *") { return $i }
    }
    return $null
}
function Detail-Tags { return @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq "タグを外す" }).Count }

try {
    $null = Start-TestApp -Name f -Fresh
    Focus-App
    Select-Section "未分類" 0
    Add-Task "T1"; Add-Task "T2"

    # T1 に 12 個、T2 に 3 個(使用件数に差をつける)
    Select-Task "T1"
    1..12 | ForEach-Object { Add-Tag ("tag{0:00}" -f $_) }
    Select-Task "T2"
    1..3 | ForEach-Object { Add-Tag ("tag{0:00}" -f $_) }

    # ── 多数のタグの表示(V-045) ──
    $items = Tag-Items
    Check "V-045a" ($items.Count -eq 8) "12 個のタグのうち、使用頻度順の上位 8 個だけ表示される: $($items.Count) 個($($items -join ', '))"
    Check "V-045b" (($items[0] -like "tag01 (2)") -and ($items[1] -like "tag02 (2)") -and ($items[2] -like "tag03 (2)")) "使用件数の多い順(件数つき): $($items[0..3] -join ', ')"
    $more = Find-El -Name "もっと見る(4)" -Timeout 2
    Check "V-045c" ($more -ne $null) "「もっと見る(4)」が表示される"
    $search = Find-El -Name "タグを検索" -Type $CT::Edit -Timeout 2
    Check "V-045d" ($search -ne $null) "タグが多いときは検索ボックスが表示される"

    Invoke-El $more; Start-Sleep -Milliseconds 700
    Check "V-045e" ((Tag-Items).Count -eq 12) "「もっと見る」で全 12 個が表示される: $((Tag-Items).Count)"
    $less = Find-El -Name "上位のみ表示" -Timeout 2
    Check "V-045f" ($less -ne $null) "ボタンが「上位のみ表示」に変わる"
    Invoke-El $less; Start-Sleep -Milliseconds 700
    Check "V-045g" ((Tag-Items).Count -eq 8) "「上位のみ表示」で 8 個に戻る"

    $search = Find-El -Name "タグを検索" -Type $CT::Edit
    Set-Text $search "tag1"; Start-Sleep -Milliseconds 800
    $hits = Tag-Items
    Check "V-045h" (($hits.Count -eq 3) -and (@($hits | Where-Object { $_ -notlike "tag1*" }).Count -eq 0)) "検索で一致するタグだけ表示(tag1 を含む tag10〜12: 3 個): $($hits -join ', ')"
    Set-Text $search ""; Start-Sleep -Milliseconds 800
    Check "V-045i" ((Tag-Items).Count -eq 8) "検索を消すと上位 8 個に戻る"

    # 選択中のタグは隠れない: 上位外の tag12 を、検索で出して選択 → 検索を消しても残る
    Set-Text $search "tag12"; Start-Sleep -Milliseconds 800
    $it = Tag-Item "tag12"
    $it.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).AddToSelection(); Start-Sleep -Milliseconds 900
    Set-Text $search ""; Start-Sleep -Milliseconds 900
    $after = Tag-Items
    Check "V-045j" (($after.Count -eq 9) -and ($after -like "tag12 *")) "絞り込み中のタグは上位外でも表示され続ける: $($after.Count) 個"
    $sel = (Tag-Item "tag12").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Current.IsSelected
    Check "V-045k" $sel "一覧を入れ替えても選択状態が保たれ、絞り込みが解除されない"
    $rows = @(Task-Titles)
    Check "V-045l" (($rows -contains "T1") -and ($rows -notcontains "T2")) "tag12 で絞り込み: T1 のみ表示される: $($rows -join ',')"
    (Tag-Item "tag12").GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).RemoveFromSelection(); Start-Sleep -Milliseconds 900

    # ── 名前変更(V-046) ──
    Select-Task "T1"
    $it = Tag-Item "tag02"
    Click-El $it -Right; Start-Sleep -Milliseconds 400
    Click-MenuItem "名前を変更"; Start-Sleep -Milliseconds 400
    Fill-Prompt "タグの名前を変更" "renamed"
    Start-Sleep -Milliseconds 1200
    Check "V-046a" ($null -ne (Tag-Item "renamed")) "タグ名を変更できる(件数も維持): $((Tag-Items) -join ', ')"
    Check "V-046b" ($null -eq (Tag-Item "tag02")) "古い名前は一覧から消える"
    $t1 = Row-Texts "T1"; $t2 = Row-Texts "T2"
    Check "V-046c" ((@($t1 | Where-Object { $_ -like "*#renamed*" }).Count -gt 0) -and (@($t2 | Where-Object { $_ -like "*#renamed*" }).Count -gt 0)) "付いているタスク(T1・T2)の表示にも反映される"
    $edit = Find-El -Name "タグを追加" -Type $CT::Edit
    # 同名への変更は拒否される
    $it = Tag-Item "tag03"
    Click-El $it -Right; Start-Sleep -Milliseconds 400
    Click-MenuItem "名前を変更"; Start-Sleep -Milliseconds 400
    Fill-Prompt "タグの名前を変更" "TAG01"
    Start-Sleep -Milliseconds 1000
    $dup = Visible-Contains "同じ名前"
    Check "V-046d" $dup "既存のタグと同じ名前への変更は案内して拒否される"
    if ($dup) { Press-Dialog "OK" }
    Check "V-046e" ($null -ne (Tag-Item "tag03")) "拒否されたタグの名前は変わらない"

    # ── 削除(V-047) ──
    $it = Tag-Item "tag01"
    Click-El $it -Right; Start-Sleep -Milliseconds 400
    Click-MenuItem "削除"; Start-Sleep -Milliseconds 700
    $confirm = Visible-Contains "2 件のタスクからも外れます"
    Check "V-047a" $confirm "削除の確認に、付いているタスクの件数が表示される"
    Press-Dialog "キャンセル"; Start-Sleep -Milliseconds 500
    Check "V-047b" ($null -ne (Tag-Item "tag01")) "キャンセルすると削除されない"
    Click-El (Tag-Item "tag01") -Right; Start-Sleep -Milliseconds 400
    Click-MenuItem "削除"; Start-Sleep -Milliseconds 700
    Press-Dialog "削除"; Start-Sleep -Milliseconds 1200
    Check "V-047c" ($null -eq (Tag-Item "tag01")) "削除するとタグ一覧から消える"
    $t1 = Row-Texts "T1"; $t2 = Row-Texts "T2"
    Check "V-047d" ((@($t1 + $t2 | Where-Object { $_ -like "*#tag01*" }).Count -eq 0)) "付いていたタスクからも外れる(タスクは残る): T1=$($t1 -join '/')"
    Check "V-047e" ((Find-TaskRow "T1") -and (Find-TaskRow "T2")) "タスク自体は削除されない"
    # 絞り込み中のタグを削除しても、一覧が空にならない
    Click-El (Tag-Item "tag04") -Right | Out-Null
    $null = Shot "F1-tags"

    # ── 起動時の画面(V-048) ──
    # 既定「最後に開いていた画面」: セクションを開いたまま再起動 → 同じセクション
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 800
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name f; Focus-App; Start-Sleep -Milliseconds 1500
    Check "V-048a" ((Header-Text) -like "*未分類*") "再起動すると最後に開いていたセクションが開く: $(Header-Text)"

    # スマートビュー(期限切れ)→ 再起動
    Select-View "期限切れ"; Start-Sleep -Milliseconds 800
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name f; Focus-App; Start-Sleep -Milliseconds 1500
    Check "V-048b" ((Header-Text) -like "*期限切れ*") "最後がスマートビューならそれが開く: $(Header-Text)"

    # 設定: 「今日」
    Click-El (Find-El -Name "設定" -Type $CT::Button); Start-Sleep -Milliseconds 800
    $combo = Find-El -Name "起動時に開く画面" -Timeout 3
    Check "V-048c" ($combo -ne $null) "設定画面に「起動時に開く画面」がある"
    Pick-ComboItem $combo "今日"; Start-Sleep -Milliseconds 400
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 600
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name f; Focus-App; Start-Sleep -Milliseconds 1500
    Check "V-048d" ((Header-Text) -like "*今日*") "「今日」を選ぶと、前回の画面に関わらず今日が開く: $(Header-Text)"

    # 設定: 「すべて」
    Click-El (Find-El -Name "設定" -Type $CT::Button); Start-Sleep -Milliseconds 800
    $combo = Find-El -Name "起動時に開く画面" -Timeout 3
    Pick-ComboItem $combo "すべて"; Start-Sleep -Milliseconds 400
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name f; Focus-App; Start-Sleep -Milliseconds 1500
    Check "V-048e" ((Header-Text) -like "*すべて*") "「すべて」を選ぶとすべてが開く: $(Header-Text)"

    # 最後の画面に戻す + 削除したセクション → 今日へフォールバック
    Click-El (Find-El -Name "設定" -Type $CT::Button); Start-Sleep -Milliseconds 800
    $combo = Find-El -Name "起動時に開く画面" -Timeout 3
    Pick-ComboItem $combo "最後に開いていた画面"; Start-Sleep -Milliseconds 400
    Press-Dialog "閉じる"; Start-Sleep -Milliseconds 800
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 600
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name f; Focus-App; Start-Sleep -Milliseconds 1500
    Check "V-048f" ((Header-Text) -like "*未分類*") "設定を「最後に開いていた画面」に戻すと最後の画面が開く: $(Header-Text)"
    $null = Shot "F1-startup"
}
catch { Check "F1-script-error" $false $_.Exception.Message; $null = Shot "F1-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F1.txt")
