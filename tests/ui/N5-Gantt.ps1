# v0.18.10: ガントチャートの画面(閲覧)。V-120(切替・バー・日付なし・選択)・V-121(日 / 週 / 月・今日へ・狭い幅)。新しいデータ(fresh)で起動して始める。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
# 注意: このスクリプトは作成しただけで、まだ一度も実行していない(実行して初めて、判定や待ち時間の調整が要るか分かる)。
# カレンダーは今月の日付だけを選ぶため、月末(最後の 5 日)は避けて実施する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Resize([double]$w, [double]$h) {
    $t = (Get-Root).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1300
}
function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
function Gantt-Visible { return (Find-Named "ガントチャート").Count -gt 0 }
function Bar([string]$title) { return @(Find-Named "$title、*")[0] }
function Toggle-On([string]$name) { $e = Find-El -Name $name -Type $CT::Button -Timeout 2; if (-not $e) { $e = Find-El -Name $name -Timeout 2 }; return Get-Toggle $e }

try {
    $today = Get-Date
    if ($today.Day + 4 -gt [DateTime]::DaysInMonth($today.Year, $today.Month)) { throw "月末(最後の 4 日)は日付を選べないため、別の日に実施してください" }
    $d = $today.Day

    $null = Start-TestApp -Name g -Fresh
    Focus-App
    Add-Group "G"; Add-Section "G" "S"; Select-Section "S" 0
    foreach ($t in "A", "B", "C", "D", "E") { Add-Task $t }
    Select-Task "A"; Pick-Date "期限の日付" ($d + 3); Pick-Date "開始日の日付" $d          # 開始日 〜 期限
    Select-Task "B"; Pick-Date "期限の日付" ($d + 1)                                       # 期限だけ(◆)
    Select-Task "C"; Pick-Date "開始日の日付" ($d + 2)                                      # 開始日だけ(▶)
    # D は日付なし。E は日付ありで完了にする
    Select-Task "E"; Pick-Date "期限の日付" ($d + 4); Pick-Date "開始日の日付" ($d + 1)
    Click-El ((Find-TaskRow "E").FindFirst($TS::Descendants, (Cond-Name "完了"))); Start-Sleep -Milliseconds 800

    # ───────── V-120: 切替・バー・日付なし ─────────
    $toggle = Find-El -Name "ガントチャート表示" -Timeout 3
    Check "V-120a" ($toggle -ne $null) "グループ / セクションを選ぶと「ガント」の切替が出る"
    Click-El $toggle; Start-Sleep -Milliseconds 1500
    Check "V-120b" (Gantt-Visible) "「ガント」に切り替わり、ガントチャートが表示される"
    Check "V-120c" ((Header-Text) -like "*ガント*") "見出しが「… — ガント」になる: $(Header-Text)"
    Check "V-120d" ((Find-El -Id "TaskList" -Timeout 1) -eq $null) "一覧は隠れる"
    Check "V-120e" ((Bar "A") -ne $null -and (Bar "B") -ne $null -and (Bar "C") -ne $null) "A(期間)・B(◆)・C(▶)のバーが読み上げの名前つきで出る: $((Bar 'A').Current.Name)"
    Check "V-120f" ((Bar "E") -ne $null -and (Bar "E").Current.Name -like "*完了*") "完了した E のバーが出て、完了と読み上げられる: $((Bar 'E').Current.Name)"
    Check "V-120g" ((Bar "D") -eq $null) "日付なしの D はバーにならない"
    $undated = Find-El -Name "日付なしのタスク" -Timeout 2
    Check "V-120h" ($undated -ne $null -and $undated.Current.Name -ne "") "下部に「日付なし」が出る"
    $null = Shot "N5-gantt"

    # 選択 → 詳細ペイン
    Click-El (Bar "B"); Start-Sleep -Milliseconds 900
    Check "V-120i" ((Get-Value (Find-El -Id "TitleBox" -Timeout 2)) -eq "B") "バーをクリックすると、そのタスクが選ばれて詳細ペインに出る"
    # ↓ キーで次の行へ
    Send-Keys "{DOWN}"; Start-Sleep -Milliseconds 700
    Check "V-120j" ((Get-Value (Find-El -Id "TitleBox" -Timeout 2)) -ne "B") "↓ キーで次の行のタスクへ移る(選択が変わる)"

    # ───────── V-121: 日 / 週 / 月・今日へ・狭い幅 ─────────
    foreach ($s in "日", "月", "週") {
        $b = Find-El -Name "${s}の表示" -Timeout 2
        if ($b) { Click-El $b; Start-Sleep -Milliseconds 900 }
        Check "V-121$s" ((Bar "A") -ne $null) "「$s」の段階に切り替えてもバーが描かれる"
    }
    Click-El (Find-El -Name "今日へ" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 700
    Check "V-121d" ((Bar "A") -ne $null) "「今日へ」を押しても表示が崩れない(今日の近くのバーが見える)"
    Resize 400 700
    Check "V-121e" ((Gantt-Visible) -and (Bar "A") -ne $null) "幅 360 DIP 級でもガントが使える(タスクの列は畳まれ、バーが出る)"
    $null = Shot "N5-gantt-narrow"
    Resize 1500 950

    # ───────── かんばんとの排他・一覧に戻る ─────────
    Click-El (Find-El -Name "かんばん表示" -Timeout 2); Start-Sleep -Milliseconds 1200
    Check "V-120k" ((-not (Gantt-Visible)) -and ((Header-Text) -like "*かんばん*")) "かんばんを選ぶとガントは隠れる(同時に選べない): $(Header-Text)"
    Click-El (Find-El -Name "ガントチャート表示" -Timeout 2); Start-Sleep -Milliseconds 1200
    Check "V-120l" ((Gantt-Visible) -and (-not (Toggle-On "かんばん表示"))) "ガントを選ぶとかんばんの選択が外れる"
    Click-El (Find-El -Name "ガントチャート表示" -Timeout 2); Start-Sleep -Milliseconds 1000
    Check "V-120m" ((-not (Gantt-Visible)) -and (Find-El -Id "TaskList" -Timeout 2) -ne $null) "ガントをもう一度押すと一覧に戻る"
    # スマートビューでは切替が出ない
    Select-View "すべて"; Start-Sleep -Milliseconds 800
    Check "V-120n" ((Find-El -Name "ガントチャート表示" -Timeout 1) -eq $null) "「すべて」などのスマートビューでは「ガント」の切替が出ない"
}
catch { Check "N5-script-error" $false $_.Exception.Message; $null = Shot "N5-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N5.txt")
