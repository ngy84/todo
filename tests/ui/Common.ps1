# 画面操作テスト共通の操作(階層・タスク・メニュー)。UiHelpers.ps1 を読み込んだ後に使う。

# 右クリックメニューの項目を名前で押す(UIA の Invoke を優先。マウスのホバーに依存しない)
function Click-MenuItem([string]$name) {
    $item = Find-El -Name $name -Type $CT::MenuItem -Timeout 3
    if (-not $item) { throw "メニュー項目 '$name' が見つかりません" }
    Invoke-El $item
}

function Tree-Names {
    $tree = Find-El -Type $CT::Tree -Id "ListControl" -Timeout 2
    return @($tree.FindAll($TS::Descendants, (Cond-Type $CT::TreeItem)) | ForEach-Object { $_.Current.Name })
}

function Find-TreeItem([string]$name, [int]$Index = 0) {
    $tree = Find-El -Id "ListControl" -Timeout 2
    $items = @($tree.FindAll($TS::Descendants, (Cond-Type $CT::TreeItem)) | Where-Object { $_.Current.Name -eq $name })
    if ($items.Count -le $Index) { return $null }
    return $items[$Index]
}

# 入力ダイアログ(グループ名など)に値を入れて OK
function Fill-Prompt([string]$title, [string]$text) {
    $box = Find-El -Name $title -Type $CT::Edit -Timeout 4
    if (-not $box) { throw "入力ダイアログ '$title' が見つかりません" }
    Set-Text $box $text
    Press-Dialog "OK"
    Start-Sleep -Milliseconds 700
}

function Add-Group([string]$name) {
    Invoke-El (Find-El -Id "AddGroupButton")
    Fill-Prompt "グループ名" $name
}

function Add-Section([string]$group, [string]$name) {
    Click-El (Find-TreeItem $group) -Right
    Click-MenuItem "セクションを追加"
    Fill-Prompt "セクション名" $name
}

function Select-Section([string]$name, [int]$Index = 0) {
    $item = Find-TreeItem $name $Index
    if (-not $item) { throw "セクション '$name' が見つかりません" }
    Select-El $item
}

function Add-Task([string]$title) {
    $box = Find-El -Id "QuickAddBox"
    Type-Enter $box $title
}

# タスク一覧のタスク名(表示中のもの)
# タスクの行(ListViewItem)を列挙する。見出し付き(グループ化)の一覧では、行が見出し(GroupItem)の中に入れ子になるため、
# 直下の子ではなく子孫から ListViewItem を探す(見出しは ListViewHeaderItem なので含まれない)。
function Task-Rows {
    $list = Find-El -Id "TaskList" -Timeout 2
    if (-not $list) { return @() }
    $rows = @($list.FindAll($TS::Descendants, (New-Object $PC ($AE::ClassNameProperty), "ListViewItem")))
    if ($rows.Count -eq 0) { $rows = @($list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) }
    return $rows
}

function Task-Titles {
    $names = @()
    foreach ($row in (Task-Rows)) {
        # 行の最初のテキスト = タイトル
        $t = $row.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t) { $names += $t.Current.Name }
    }
    return $names
}

function Find-TaskRow([string]$title) {
    foreach ($row in (Task-Rows)) {
        $t = $row.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t -and $t.Current.Name -eq $title) { return $row }
    }
    return $null
}

function Select-Task([string]$title) {
    $row = Find-TaskRow $title
    if (-not $row) { throw "タスク '$title' が見つかりません" }
    Click-El $row
    Start-Sleep -Milliseconds 600
}

# 画面右の詳細ペインが表示されているか
function Detail-Visible { return (Find-El -Id "TitleBox" -Timeout 1) -ne $null }

# 行に含まれるテキスト(進捗・ステータス名・期限など)
function Row-Texts([string]$title) {
    $row = Find-TaskRow $title
    if (-not $row) { return @() }
    return @($row.FindAll($TS::Descendants, (Cond-Type $CT::Text)) | ForEach-Object { $_.Current.Name })
}

# カレンダー(日付ピッカー)を開いて、表示中の月の日付を選ぶ
function Pick-Date([string]$pickerName, [int]$day) {
    Invoke-El (Find-El -Name $pickerName)
    Start-Sleep -Milliseconds 700
    $items = @(Find-All $CT::DataItem)
    $target = $items | Where-Object { $_.Current.Name -match "^$day(、|$)" } | Select-Object -First 1
    if (-not $target) { throw "カレンダーに ${day} 日が見つかりません" }
    Click-El $target
    Start-Sleep -Milliseconds 800
}

# 行の中のボタン(フラグなど)
function Row-Button([string]$title, [string]$buttonName) {
    $row = Find-TaskRow $title
    return $row.FindFirst($TS::Descendants, (New-Object $PC ($AE::NameProperty), $buttonName))
}

# 左ペインのビュー(今日 / 期限切れ / フラグ付き / すべて)を選ぶ。表示名に件数が付くため前方一致で探す
function Select-View([string]$name) {
    $list = Find-El -Id "SmartViewList"
    $item = $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition) | Where-Object {
        $t = $_.FindFirst($TS::Descendants, (Cond-Type $CT::Text)); $t -and $t.Current.Name.StartsWith($name) } | Select-Object -First 1
    if (-not $item) { throw "ビュー '$name' が見つかりません" }
    Select-El $item
}

function View-Label([string]$name) {
    $list = Find-El -Id "SmartViewList"
    foreach ($i in $list.FindAll($TS::Children, [System.Windows.Automation.Condition]::TrueCondition)) {
        $t = $i.FindFirst($TS::Descendants, (Cond-Type $CT::Text))
        if ($t -and $t.Current.Name.StartsWith($name)) { return $t.Current.Name }
    }
    return ""
}

function Header-Text { return (Find-El -Id "SectionTitle").Current.Name }

# コンボボックスを開いて項目を選ぶ(項目名は部分一致)
function Pick-ComboItem($combo, [string]$itemName) {
    Click-El $combo
    Start-Sleep -Milliseconds 500
    $item = $null
    foreach ($e in (Find-All $CT::ListItem)) {
        if ($e.Current.Name -like "*$itemName*" -or $e.FindFirst($TS::Descendants, (Cond-Name $itemName))) { $item = $e; break }
        foreach ($t in $e.FindAll($TS::Descendants, (Cond-Type $CT::Text))) { if ($t.Current.Name -like "*$itemName*") { $item = $e; break } }
        if ($item) { break }
    }
    if (-not $item) { throw "コンボの項目 '$itemName' が見つかりません" }
    Click-El $item
    Start-Sleep -Milliseconds 800
}

# 画面外にあるものを含めず、現在表示中のダイアログ/本文にある文言(部分一致)の有無
function Visible-Contains([string]$part) {
    return (@(Get-VisibleTexts | Where-Object { $_ -like "*$part*" })).Count -gt 0
}

# ダイアログの数値入力欄(NumberBox)。内部の入力欄の名前は「間隔 最小1 最大999」のように補足が付くため前方一致で探す
function Num-Edit([string]$label) {
    return @(Find-All $CT::Edit | Where-Object { $_.Current.Name -like "$label*" })[0]
}

# クリップボードにファイルを載せる(Windows PowerShell 5.1 の STA で実行し、OLE にフラッシュして終了後も残す)
function Set-ClipboardFiles([string[]]$paths) {
    $list = ($paths | ForEach-Object { "'" + $_.Replace("'", "''") + "'" }) -join ","
    $cmd = "Add-Type -AssemblyName System.Windows.Forms; `$c = New-Object System.Collections.Specialized.StringCollection; `$c.AddRange(@($list)); [System.Windows.Forms.Clipboard]::SetFileDropList(`$c)"
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -Command $cmd
}

# クリップボードに画像を載せる
function Set-ClipboardImage([string]$pngPath) {
    $cmd = "Add-Type -AssemblyName System.Windows.Forms, System.Drawing; `$i = [System.Drawing.Image]::FromFile('$pngPath'); [System.Windows.Forms.Clipboard]::SetDataObject((New-Object System.Windows.Forms.DataObject([System.Windows.Forms.DataFormats]::Bitmap, `$i)), `$true)"
    & "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -STA -Command $cmd
}

# トグルボタン(「セクション別」など)を、指定の状態(ON / OFF)にする。既定の状態が変わっても動くように、押す前に現在の状態を読む
function Set-ToggleState([string]$name, [bool]$on) {
    $el = Find-El -Name $name -Timeout 3
    $state = $el.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Current.ToggleState
    $isOn = $state -eq [System.Windows.Automation.ToggleState]::On
    if ($isOn -ne $on) { Click-El $el; Start-Sleep -Milliseconds 1200 }
}

# 添付のテストに使うファイル(att-src\many\f01.txt〜f51.txt。51 件で上限 50 件の案内を確かめる)が無ければ作る
function Ensure-ManyFiles {
    $many = Join-Path $script:Scratch "att-src\many"
    New-Item -ItemType Directory -Force $many | Out-Null
    foreach ($i in 1..51) {
        $f = Join-Path $many ("f{0:00}.txt" -f $i)
        if (-not (Test-Path $f)) { Set-Content -LiteralPath $f -Value "テスト用のファイル $i" -Encoding utf8 }
    }
}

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

# 画面の外(スクロールが必要な場所)にある要素は UI オートメーションの要素として出てこない。縦スクロールバーの「大きく進む」で下へ送りながら探す
function Find-Id-Scrolling([string]$id, [string]$scrollerId = "DetailScroll") {
    # スクロールバーが隠れていても使える ScrollPattern で、いちばん下まで送る
    $sc = Find-El -Id $scrollerId -Timeout 0.5
    $pattern = $null
    if ($sc -and $sc.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref]$pattern)) {
        $e0 = Find-El -Id $id -Timeout 0.5
        if (-not $e0 -or $e0.Current.IsOffscreen) { try { $pattern.SetScrollPercent(-1, 100) } catch {}; Start-Sleep -Milliseconds 500 }
    }
    for ($i = 0; $i -lt 8; $i++) {
        $e = Find-El -Id $id -Timeout 0.5
        if ($e -and -not $e.Current.IsOffscreen) { return $e }
        $more = @(Find-All $CT::Button | Where-Object { $_.Current.Name -eq "垂直方向に大きく進む" -and -not $_.Current.IsOffscreen })
        if ($more.Count -eq 0) { break }
        foreach ($m in $more) { try { Invoke-El $m } catch {} }
        Start-Sleep -Milliseconds 400
    }
    return $null
}

# コンボボックスで選ばれている項目の名前。開いて、選択中の項目(IsSelected)を読み、Esc で閉じる
function Combo-Selected($combo) {
    Click-El $combo; Start-Sleep -Milliseconds 500
    $names = @()
    foreach ($e in (Find-All $CT::ListItem)) {
        $p = $null
        if ($e.TryGetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$p) -and $p.Current.IsSelected) { $names += $e.Current.Name }
    }
    [System.Windows.Forms.SendKeys]::SendWait("{ESC}"); Start-Sleep -Milliseconds 400
    return ($names -join ",")
}
