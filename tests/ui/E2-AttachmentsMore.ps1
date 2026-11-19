# グループ E(続き): 画像の貼り付け・検索・エクスプローラー表示・上限・削除・ファイル選択(V-060・V-065・V-066・V-043)
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$src = Join-Path $script:Scratch "att-src"
$data = Join-Path $script:Scratch "data-e\attachments"

function Paste-Files([string[]]$names) {
    Set-ClipboardFiles ($names | ForEach-Object { Join-Path $src $_ })
    Start-Sleep -Milliseconds 400
    Invoke-El (Find-El -Name "クリップボードから添付")
    Start-Sleep -Milliseconds 2200
}

function Attachment-Names {
    $list = Find-El -Name "添付ファイル一覧" -Timeout 2
    if (-not $list) { return @() }
    $out = @()
    foreach ($row in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $texts = @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -ne "📄" })
        if ($texts.Count -gt 0) { $out += $texts[0] }
    }
    return $out
}

function Stored-Count { return @(Get-ChildItem $data -Recurse -File -ErrorAction SilentlyContinue).Count }

try {
    Focus-App
    Select-Section "未分類" 0
    Select-Task "A1"; Start-Sleep -Milliseconds 1000

    # ── 画像の貼り付け(クリップボードの画像)(V-060) ──
    Set-ClipboardImage (Join-Path $src "photo.png")
    Start-Sleep -Milliseconds 500
    Invoke-El (Find-El -Name "クリップボードから添付"); Start-Sleep -Milliseconds 2000
    $names = Attachment-Names
    Check "V-060d" (@($names | Where-Object { $_ -like "貼り付け画像-*.png" }).Count -eq 1) "クリップボードの画像を『貼り付け画像-日時.png』として添付できる: $($names -join ',')"
    Check "V-060e" ((Stored-Count) -eq 6) "データフォルダに保存される: $(Stored-Count) 件"

    # ── 添付ファイル名での検索 ──
    $search = Find-El -Id "SearchBox"
    Set-Text $search "report"; Start-Sleep -Milliseconds 1500
    Check "V-043e" ((Task-Titles) -join "," -eq "A1") "添付ファイル名(report.pdf)で検索できる: $((Task-Titles) -join ',')"
    Set-Text $search ""; Start-Sleep -Milliseconds 1200

    # ── エクスプローラーで表示 ──
    $before = @([System.Windows.Automation.AutomationElement]::RootElement.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.NativeWindowHandle })
    $list = Find-El -Name "添付ファイル一覧"
    $row = $list.FindFirst($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)
    Invoke-El ($row.FindFirst($TS::Descendants, (Cond-Name "添付の操作"))); Start-Sleep -Milliseconds 600
    Click-MenuItem "エクスプローラーで表示"
    Start-Sleep -Milliseconds 3500
    $new = @([System.Windows.Automation.AutomationElement]::RootElement.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object { $_.Current.NativeWindowHandle -notin $before -and $_.Current.ClassName -eq "CabinetWClass" })
    Check "V-062c" ($new.Count -ge 1) "『エクスプローラーで表示』でフォルダが開く: $((@($new | ForEach-Object { $_.Current.Name })) -join ',')"
    foreach ($w in $new) { try { $w.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close() } catch {} }   # 自分で開いた窓だけ閉じる
    Focus-App

    # ── 上限: 100MB 超のファイル ──
    $big = Join-Path $src "big.bin"
    if (-not (Test-Path $big)) { fsutil file createnew $big 105906176 | Out-Null }      # 101MB
    $countBefore = (Attachment-Names).Count
    Paste-Files "big.bin"
    Check "V-065a" (Visible-Contains "大きすぎます") "100MB を超えるファイルは拒否され、メッセージが出る"
    Press-Dialog "OK"; Start-Sleep -Milliseconds 600
    Check "V-065b" (((Attachment-Names).Count -eq $countBefore) -and ((Stored-Count) -eq 6)) "拒否されたファイルは保存されない: $((Attachment-Names).Count) 件 / 実体 $(Stored-Count) 件"

    # ── 上限: 1 タスク 50 ファイル ──
    Select-Section "未分類" 0
    Add-Task "A2"; Select-Task "A2"; Start-Sleep -Milliseconds 1000
    $many = New-Object System.Collections.Generic.List[string]
    $manyDir = Join-Path $src "many"; New-Item -ItemType Directory $manyDir -Force | Out-Null
    foreach ($i in 1..51) { $p = Join-Path $manyDir ("f{0:00}.txt" -f $i); Set-Content $p "x" ; $many.Add("many\" + ("f{0:00}.txt" -f $i)) }
    Paste-Files $many.ToArray()
    Check "V-065c" ((Visible-Contains "50 ファイルまで")) "51 個目は拒否され、『50 ファイルまで』と案内される"
    if (Visible-Contains "50 ファイルまで") { Press-Dialog "OK" }
    Start-Sleep -Milliseconds 800
    Check "V-065d" (@(Get-ChildItem $data -Recurse -File | Where-Object { $_.Name -like "f*.txt" }).Count -eq 50) "50 個までは添付される(実体 50 件)"

    # ── 添付の削除(「…」メニュー → 削除 → 確認) ──
    Select-Task "A1"; Start-Sleep -Milliseconds 1000
    $names = Attachment-Names
    $list = Find-El -Name "添付ファイル一覧"
    $row = $list.FindFirst($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)
    $removedName = (@($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -ne "📄" }))[0]
    Invoke-El ($row.FindFirst($TS::Descendants, (Cond-Name "添付の操作"))); Start-Sleep -Milliseconds 600
    Click-MenuItem "削除"; Start-Sleep -Milliseconds 800
    Check "V-066a" (Visible-Contains "元のファイルは削除されません") "添付の削除は確認ダイアログが出て、元のファイルは削除されないと案内される"
    Press-Dialog "削除"; Start-Sleep -Milliseconds 1200
    Check "V-066b" (((Attachment-Names) -notcontains $removedName) -and ((Stored-Count) -eq 50 + 5)) "削除すると一覧とデータフォルダの実体から消える: 実体 $(Stored-Count) 件"

    # ── タスク削除で添付ファイルも削除される ──
    $beforeDelete = Stored-Count
    Click-El (Find-TaskRow "A1") -Right
    Click-MenuItem "削除"; Press-Dialog "削除"; Start-Sleep -Milliseconds 1500
    $afterDelete = Stored-Count
    Check "V-066c" (($afterDelete -eq 50) -and ($beforeDelete - $afterDelete -eq 5)) "タスクを削除すると、そのタスクの添付ファイル(5 件)も削除される: $beforeDelete → $afterDelete"
    $null = Shot "E2-final"
}
catch { Check "E2-script-error" $false $_.Exception.Message; $null = Shot "E2-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-E2.txt")
