# グループ F(続き): v0.7.7(M8 8-6)ショートカットのカスタマイズ(V-079)
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Open-Settings { Click-El (Find-El -Name "設定" -Type $CT::Button); Start-Sleep -Milliseconds 900 }
function Close-Settings { Press-Dialog "閉じる"; Start-Sleep -Milliseconds 700 }
# 設定画面の下の方にあるボタンは画面外(オフスクリーン)になる。フォーカスすると画面内へスクロールされるので、
# フォーカスして Enter で「キーを押してください」の状態にしてから、割り当てるキーを送る
function Find-Btn([string]$name) {
    # 画面外(ダイアログのスクロールの先)のボタンも UI オートメーションの要素としては存在するので、ScrollItemPattern で見える位置へ送る
    $b = @((Get-Root).FindAll($TS::Descendants, (Cond-Type $CT::Button)) | Where-Object { $_.Current.Name -eq $name })[0]
    if ($b) {
        $sp = $null
        if ($b.TryGetCurrentPattern([System.Windows.Automation.ScrollItemPattern]::Pattern, [ref]$sp)) { try { $sp.ScrollIntoView(); Start-Sleep -Milliseconds 300 } catch {} }
    }
    return $b
}
# ダイアログの内容が長くて見えていないボタンは、UI オートメーションの要素として出てこない。縦スクロールバーの「大きく進む」で下へ送って探す
function Find-Btn-Scrolling([string]$name) {
    for ($i = 0; $i -lt 8; $i++) {
        $b = Find-Btn $name
        if ($b) { return $b }
        $more = Find-El -Name "垂直方向に大きく進む" -Timeout 0.5
        if (-not $more) { break }
        try { Invoke-El $more } catch {}
        Start-Sleep -Milliseconds 400
    }
    return $null
}
function Capture([string]$label, [string]$currentChord, [string]$keys) {
    $b = Find-Btn-Scrolling ($label + "のキー: " + $currentChord)
    if (-not $b) { throw "ボタンが見つかりません: $label $currentChord" }
    $b.SetFocus(); Start-Sleep -Milliseconds 500
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 500
    [System.Windows.Forms.SendKeys]::SendWait($keys); Start-Sleep -Milliseconds 800
}
function Focused-Name { return ([System.Windows.Automation.AutomationElement]::FocusedElement).Current.Name }

try {
    $null = Start-TestApp -Name h -Fresh
    Focus-App
    Select-Section "未分類" 0
    Add-Task "S1"; Select-Task "S1"

    # ── 設定画面の一覧 ──
    Open-Settings
    $rows = @("新しいタスク(追加欄へ移動)", "検索", "添付の貼り付け(入力欄以外)", "タスクを削除(一覧にフォーカス)", "完了/未完了の切替(一覧にフォーカス)", "検索語を消去(検索欄にフォーカス)")
    # 設定画面が縦に長い(テーマの選択などが増えた)ため、スクロールしながら集める(画面外の要素は UI オートメーションに出てこない)
    $names = @((Get-Root).FindAll($TS::Descendants, (Cond-Type $CT::Button)) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like "*のキー: *" } | Select-Object -Unique)
    Check "V-079a" ($names.Count -eq 6) "設定画面に 6 つのコマンドと現在のキーが表示される: $($names -join ' / ')"

    # ── 変更 ──
    Capture "新しいタスク(追加欄へ移動)" "Ctrl+N" "^+n"
    Check "V-079b" ($null -ne (Find-El -Name "新しいタスク(追加欄へ移動)のキー: Ctrl+Shift+N" -Type $CT::Button -Timeout 2)) "キーのボタンを押して Ctrl+Shift+N を押すと割り当てが変わる"
    Close-Settings

    Focus-App; Select-Task "S1"; Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait("^+n"); Start-Sleep -Milliseconds 600
    Check "V-079c" ((Focused-Name) -like "*タスクを追加*") "新しい割り当て(Ctrl+Shift+N)で追加欄へ移動する: $(Focused-Name)"
    Select-Task "S1"; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("^n"); Start-Sleep -Milliseconds 600
    Check "V-079d" ((Focused-Name) -notlike "*タスクを追加*") "古い割り当て(Ctrl+N)では動かない"

    # ── 検証: 予約キー・場所に合わないキー・重複 ──
    Open-Settings
    Capture "完了/未完了の切替(一覧にフォーカス)" "Space" "^c"
    $e1 = Visible-Contains "標準操作"
    Check "V-079e" $e1 "予約キー(Ctrl+C)は割り当てできず理由が表示される"
    Check "V-079f" ($null -ne (Find-El -Name "完了/未完了の切替(一覧にフォーカス)のキー: Space" -Type $CT::Button -Timeout 2)) "拒否された割り当ては変わらない"
    Capture "完了/未完了の切替(一覧にフォーカス)" "Space" "x"
    Check "V-079g" (Visible-Contains "Ctrl または Alt") "一覧の操作と重なる文字キーは拒否される"
    Capture "検索" "Ctrl+F" "^+n"
    Check "V-079h" (Visible-Contains "新しいタスク") "他のコマンドで使用中のキーは拒否され、使用中のコマンド名が表示される"

    # ── 既定に戻す ──
    $reset = Find-El -Name "新しいタスク(追加欄へ移動)を既定のキーに戻す" -Type $CT::Button -Timeout 2
    Invoke-El $reset; Start-Sleep -Milliseconds 600
    Check "V-079i" ($null -ne (Find-El -Name "新しいタスク(追加欄へ移動)のキー: Ctrl+N" -Type $CT::Button -Timeout 2)) "「既定」で元のキーに戻る"

    # ── 一覧のキー(Delete → Ctrl+D)と永続化 ──
    Capture "タスクを削除(一覧にフォーカス)" "Delete" "^d"
    Close-Settings
    Stop-TestApp; Start-Sleep -Milliseconds 500
    $null = Start-TestApp -Name h; Focus-App; Start-Sleep -Milliseconds 1500
    Select-Section "未分類" 0; Select-Task "S1"; Start-Sleep -Milliseconds 400
    $row = Find-TaskRow "S1"; Click-El $row; Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait("{DELETE}"); Start-Sleep -Milliseconds 600
    Check "V-079j" (-not (Dialog-Open)) "再起動後も設定が保たれ、既定の Delete では削除確認が出ない"
    [System.Windows.Forms.SendKeys]::SendWait("^d"); Start-Sleep -Milliseconds 700
    $confirm = Visible-Contains "削除"
    Check "V-079k" $confirm "割り当てた Ctrl+D で削除の確認が出る"
    if ($confirm) { Press-Dialog "キャンセル" }

    # ── すべて既定に戻す ──
    Open-Settings
    $all = Find-Btn-Scrolling "すべて既定に戻す"
    if (-not $all) { throw "「すべて既定に戻す」が見つかりません" }
    $all.SetFocus(); Start-Sleep -Milliseconds 400
    [System.Windows.Forms.SendKeys]::SendWait("{ENTER}"); Start-Sleep -Milliseconds 800
    $names = @(Find-All $CT::Button | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like "*のキー: *" })
    Check "V-079l" (($names -contains "タスクを削除(一覧にフォーカス)のキー: Delete") -and ($names -contains "新しいタスク(追加欄へ移動)のキー: Ctrl+N")) "「すべて既定に戻す」で全コマンドが既定に戻る"
    $null = Shot "F3-shortcuts"
    Close-Settings
}
catch { Check "F3-script-error" $false $_.Exception.Message; $null = Shot "F3-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-F3.txt")
