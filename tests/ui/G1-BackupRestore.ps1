# グループ G: バックアップ / 復元(設定画面。V-073)。ファイル選択は PickerHost.exe(別プロセス)のダイアログとして開く。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

$zip = Join-Path $script:Scratch "backup-test.zip"

# PickerHost.exe が持つファイル選択ダイアログ(#32770)。「開く」「名前を付けて保存」のどちらも
function Picker-Window {
    $root = [System.Windows.Automation.AutomationElement]::RootElement
    for ($i = 0; $i -lt 20; $i++) {
        # 保存/開くダイアログは最上位、またはアプリの窓の子(所有ウィンドウ)として現れる。名前で判定する
        foreach ($w in $root.FindAll($TS::Subtree, (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, "#32770")))) {
            if ($w.Current.Name -in @("名前を付けて保存", "開く")) { return $w }
        }
        Start-Sleep -Milliseconds 400
    }
    return $null
}

# ファイル名を入力して Enter で確定する
function Picker-Confirm([string]$path) {
    $picker = Picker-Window
    if (-not $picker) { throw "ファイル選択ダイアログが開きません" }
    # UIA の SetValue はこのダイアログでタイムアウトするため、Alt+N でファイル名欄へ移り、クリップボード経由で貼り付ける
    try { $picker.SetFocus() } catch {}
    Start-Sleep -Milliseconds 400
    [System.Windows.Forms.Clipboard]::SetText($path)
    [System.Windows.Forms.SendKeys]::SendWait("%n"); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("^a"); Start-Sleep -Milliseconds 200
    [System.Windows.Forms.SendKeys]::SendWait("^v"); Start-Sleep -Milliseconds 500
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 2500
}

function Open-Settings { Click-El (Find-El -Name "設定" -Type $CT::Button); Start-Sleep -Milliseconds 1000 }
# 設定画面の下の方にあるボタンは、見えていないと UI オートメーションの要素として出てこない。縦スクロールバーの「大きく進む」で下へ送って探す
function Find-Btn-Scrolling([string]$name) {
    for ($i = 0; $i -lt 8; $i++) {
        $b = @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq $name })[0]
        if ($b) { return $b }
        $more = Find-El -Name "垂直方向に大きく進む" -Timeout 0.5
        if (-not $more) { break }
        try { Invoke-El $more } catch {}
        Start-Sleep -Milliseconds 400
    }
    return $null
}
function Click-Backup-Button([string]$name) {
    $b = Find-Btn-Scrolling $name
    if (-not $b) { throw "ボタンが見つかりません: $name" }
    $b.SetFocus(); Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 1500
}

try {
    Remove-Item $zip -ErrorAction SilentlyContinue
    $null = Start-TestApp -Name p -Fresh
    Focus-App
    Select-Section "未分類" 0
    foreach ($t in "BK1", "BK2", "BK3") { Add-Task $t }

    # ── バックアップの作成 ──
    Open-Settings
    Click-Backup-Button "バックアップを作成"
    Check "V-073a" ((Picker-Window) -ne $null) "「バックアップを作成」で、設定画面が閉じて保存先を選ぶダイアログが開く"
    Picker-Confirm $zip
    Check "V-073b" (Test-Path $zip) "ZIP が作成される: $(if (Test-Path $zip) { [int]((Get-Item $zip).Length / 1024) } else { 0 }) KB"
    $done = Visible-Contains "バックアップを作成しました"
    Check "V-073c" $done "作成後に「バックアップを作成しました」と案内される"
    if ($done) { Press-Dialog "OK"; Start-Sleep -Milliseconds 600 }

    # ── 変更してから復元 ──
    Add-Task "BK4"
    Check "V-073d" ((Find-TaskRow "BK4") -ne $null) "バックアップ後にタスクを追加した(BK4)"
    Open-Settings
    Click-Backup-Button "バックアップから復元"
    Picker-Confirm $zip
    $confirm = Visible-Contains "バックアップから復元しますか"
    Check "V-073e" $confirm "復元の前に確認ダイアログ(置き換わる旨)が出る"
    if ($confirm) { Press-Dialog "復元する"; Start-Sleep -Milliseconds 3000 }
    $ok = Visible-Contains "復元しました"
    Check "V-073f" $ok "復元後に「復元しました」と案内される"
    if ($ok) { Press-Dialog "OK"; Start-Sleep -Milliseconds 1000 }
    Select-Section "未分類" 0; Start-Sleep -Milliseconds 800
    $titles = @(Task-Titles)
    Check "V-073g" (($titles -contains "BK1") -and ($titles -contains "BK3") -and ($titles -notcontains "BK4")) "バックアップ時点の状態に戻る(BK4 は消える): $($titles -join ',')"

    # 復元前の状態は自動バックアップされる(データフォルダ配下)
    $backups = @(Get-ChildItem (Join-Path $script:Scratch "data-p") -Recurse -Filter "*.zip" -ErrorAction SilentlyContinue)
    Check "V-073h" ($backups.Count -ge 1) "復元の直前の状態が自動でバックアップされる: $($backups.Count) 件"
    $null = Shot "G1-restored"
}
catch { Check "G1-script-error" $false $_.Exception.Message; $null = Shot "G1-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-G1.txt")
