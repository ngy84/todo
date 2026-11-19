# グループ E(続き): ファイル選択ダイアログによる添付(V-060)。ピッカーは PickerHost.exe(別プロセス)のウィンドウとして開く。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$src = Join-Path $script:Scratch "att-src"
$data = Join-Path $script:Scratch "data-e\attachments"
function Stored-Count { return @(Get-ChildItem $data -Recurse -File -ErrorAction SilentlyContinue).Count }

# PickerHost.exe が持つ「開く」ダイアログ(開いている順ではなく、新しいものを後ろにして返す)
function Picker-Dialogs {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    $found = @()
    foreach ($w in $root.FindAll($TS::Descendants, (Cond-Name "開く"))) {
        if ($w.Current.ClassName -ne "#32770") { continue }
        $pp = Get-Process -Id $w.Current.ProcessId -ErrorAction SilentlyContinue
        if ($pp -and $pp.ProcessName -eq "PickerHost") { $found += $w }
    }
    return $found
}

try {
    Focus-App
    # 前回の中断で残ったピッカーがあればキャンセルする
    foreach ($d in (Picker-Dialogs)) { $c = $d.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.AndCondition((Cond-Name "キャンセル"), (Cond-Type $CT::Button)))); if ($c) { Invoke-El $c } }
    Start-Sleep -Milliseconds 800

    Select-Section "未分類" 0
    if (-not (Find-TaskRow "P1")) { Add-Task "P1" }
    Select-Task "P1"; Start-Sleep -Milliseconds 1000
    $before = Stored-Count

    Invoke-El (Find-El -Name "ファイルを添付"); Start-Sleep -Milliseconds 2500
    $dialogs = Picker-Dialogs
    Check "V-060f" ($dialogs.Count -eq 1) "『＋ 追加…』でファイル選択ダイアログが 1 つ開く(PickerHost): $($dialogs.Count) 個"
    if ($dialogs.Count -ge 1) {
        $picker = $dialogs[0]
        $edit = @($picker.FindAll($TS::Descendants, (Cond-Type $CT::Edit)) | Where-Object { $_.Current.Name -like "ファイル名*" })[0]
        Set-Text $edit (Join-Path $src "note.txt")
        Start-Sleep -Milliseconds 500
        $open = $picker.FindFirst($TS::Descendants, (New-Object System.Windows.Automation.AndCondition((Cond-Name "開く(O)"), (Cond-Type $CT::Button))))
        if ($open) { Invoke-El $open }
        else { $edit.SetFocus(); Start-Sleep -Milliseconds 300; [System.Windows.Forms.SendKeys]::SendWait("{ENTER}") }   # 「開く」ボタンが UI オートメーションで見つからない環境では、Enter で確定する
        Start-Sleep -Milliseconds 3000
    }
    Focus-App
    Check "V-060g" ((Stored-Count) -eq ($before + 1)) "選んだファイルが添付される(実体 $before → $(Stored-Count))"
    Check "V-060h" ((Picker-Dialogs).Count -eq 0) "ダイアログが閉じる"
}
catch { Check "E3-script-error" $false $_.Exception.Message; $null = Shot "E3-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-E3.txt")
