# v0.18.0〜v0.18.1: 開始日(V-118)・「今日」からの除外(V-128)・開始前の印と注記(V-129)。新しいデータ(fresh)で起動して始める。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
# 注意: このスクリプトは作成しただけで、まだ一度も実行していない(実行して初めて、判定や待ち時間の調整が要るか分かる)。
# カレンダーは今月の日付だけを選ぶため、月末(最後の 4 日)と月初でない日に実施する。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
function Start-Clear { Invoke-El (Find-El -Name "開始日を解除" -Type $CT::Button -Timeout 3); Start-Sleep -Milliseconds 700 }
function Notice-Text { $e = Find-El -Id "DateNoticeText" -Timeout 1; if ($e) { return $e.Current.Name } else { return "" } }
# 補助行(行の中の文字)に、指定の語を含むものがあるか
function Row-Has([string]$title, [string]$part) { return @(Row-Texts $title | Where-Object { $_ -like "*$part*" }).Count -gt 0 }
function Today-Note { $e = Find-El -Id "TodayStartNote" -Timeout 1; if ($e) { return $e.Current.Name } else { return "" } }

try {
    $today = Get-Date
    $dim = [DateTime]::DaysInMonth($today.Year, $today.Month)
    if ($today.Day + 4 -gt $dim) { throw "月末(最後の 4 日)は日付を選べないため、別の日に実施してください" }
    $d = $today.Day

    $null = Start-TestApp -Name r -Fresh
    Focus-App
    Add-Group "G"; Add-Section "G" "S"; Select-Section "S" 0
    foreach ($t in "A", "B", "C", "D") { Add-Task $t }

    # ── データ ──
    # A: 開始日 = 明日、期限 = 3 日後(開始前)/ B: 期限 = 今日(開始日なし)/ C: 今日のタスク + 開始日 = 2 日後、期限 = 3 日後 / D: 開始日 = 今日、期限 = 今日
    Select-Task "A"; Pick-Date "期限の日付" ($d + 3); Pick-Date "開始日の日付" ($d + 1)
    Select-Task "B"; Pick-Date "期限の日付" $d
    Select-Task "C"; Pick-Date "期限の日付" ($d + 3); Pick-Date "開始日の日付" ($d + 2)
    Click-El (Find-El -Name "今日のタスクにする" -Timeout 3); Start-Sleep -Milliseconds 800
    Select-Task "D"; Pick-Date "期限の日付" $d; Pick-Date "開始日の日付" $d

    # ───────── V-118: 開始日の入力・解除・整合 ─────────
    Select-Task "A"
    Check "V-118a" ((Find-El -Name "開始日の日付" -Timeout 2) -ne $null -and (Find-El -Name "開始日を解除" -Type $CT::Button -Timeout 2) -ne $null) "詳細ペインに「開始日」の日付ピッカーと解除ボタンがある"
    # 開始日を期限より後にする(A の期限は d+3 → 開始日を d+4 に)→ 期限が揃い、通知が出る
    Pick-Date "開始日の日付" ($d + 4)
    Check "V-118b" ((Notice-Text) -like "*期限を開始日の日に合わせ*") "開始日を期限より後にすると期限が揃い、通知が出る: $(Notice-Text)"
    # 期限を開始日より前にする(期限を d+1 に)→ 開始日が揃い、通知が出る
    Pick-Date "期限の日付" ($d + 1)
    Check "V-118c" ((Notice-Text) -like "*開始日を期限の日に合わせ*") "期限を開始日より前にすると開始日が揃い、通知が出る: $(Notice-Text)"
    # 解除
    Start-Clear
    Check "V-118d" ((Row-Has "A" "から") -eq $false) "開始日を解除すると、一覧の行の「▶ … から」が消える"
    # 後の確認のため、A を開始前に戻す(期限 d+3、開始日 d+1)
    Pick-Date "期限の日付" ($d + 3); Pick-Date "開始日の日付" ($d + 1)

    # ───────── V-129: 開始前の印と注記 ─────────
    Select-View "すべて"; Start-Sleep -Milliseconds 800
    Check "V-129a" ((Row-Has "A" "▶") -and (Row-Has "A" "から")) "開始日が明日の A に「▶ … から」が出る: $((Row-Texts 'A') -join ' | ')"
    Check "V-129b" ((Row-Has "C" "▶") -and (Row-Has "C" "から")) "開始日が 2 日後の C にも出る"
    Check "V-129c" ((-not (Row-Has "B" "▶")) -and (-not (Row-Has "D" "▶"))) "開始日なし(B)・開始日が今日(D)では出ない"
    Select-Task "A"
    Check "V-129d" ((Today-Note) -like "*表示されません*") "A の詳細ペインに「今日」に出ない理由の注記が出る: $(Today-Note)"
    Select-Task "B"
    Check "V-129e" ((Today-Note) -eq "") "開始日なし(B)には注記が出ない"
    Select-Task "A"; Start-Clear
    Check "V-129f" ((Today-Note) -eq "") "開始日を解除すると注記が消える"
    Pick-Date "開始日の日付" ($d + 1)

    # ───────── V-128: 「今日」から除く ─────────
    Select-View "今日"; Start-Sleep -Milliseconds 900
    $titles = (Task-Titles) -join ","
    Check "V-128a" ($titles -eq "B,D") "「今日」は B(期限が今日)と D(開始日が今日)だけ。A は開始前、C は「今日のタスク」でも開始前なので出ない: $titles"
    Check "V-128b" ((View-Label "今日") -like "*(2)*") "「今日」の件数が 2 件: $(View-Label '今日')"
    $ring = @(Find-Named "進捗リング*")[0]
    Check "V-128c" ($ring -ne $null -and $ring.Current.Name -like "*0*2*") "進捗リングの分母が 2(開始前のタスクを数えない): $($ring.Current.Name)"
    $null = Shot "N4-today"
    # 「すべて」には開始前のタスクも出る(他のビューは開始日の影響を受けない)
    Select-View "すべて"; Start-Sleep -Milliseconds 700
    Check "V-128d" (((Task-Titles) -join ",").Split(",").Count -eq 4) "「すべて」には 4 件とも出る: $((Task-Titles) -join ',')"
}
catch { Check "N4-script-error" $false $_.Exception.Message; $null = Shot "N4-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N4.txt")
