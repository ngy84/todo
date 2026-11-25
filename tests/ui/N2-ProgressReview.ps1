# v0.13.0〜v0.16.0: 今日の進捗リング・棒(V-107)、ふりかえりとヒートマップ(V-111)、日付での絞り込み(V-116)、リングのクリック(V-117)。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。新しいデータ(fresh)で起動して始める。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

function Resize([double]$w, [double]$h) {
    $t = (Get-Root).GetCurrentPattern([System.Windows.Automation.TransformPattern]::Pattern)
    $t.Resize($w, $h); Start-Sleep -Milliseconds 1300
}
# 名前が -like に合う要素(表示中)をすべて返す
function Find-Named([string]$pattern) {
    $all = (Get-Root).FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
    return @($all | Where-Object { $_.Current.Name -like $pattern -and -not $_.Current.IsOffscreen })
}
function Done-Check([string]$title) { return (Find-TaskRow $title).FindFirst($TS::Descendants, (Cond-Name "完了")) }
function Banner-Visible { return (Find-El -Name "日付での絞り込みを解除" -Type $CT::Button -Timeout 1) -ne $null }

try {
    $null = Start-TestApp -Name p -Fresh
    Focus-App

    # ───────── V-107: 今日の進捗 ─────────
    Select-View "今日"; Start-Sleep -Milliseconds 800
    foreach ($t in "A", "B", "C") { Add-Task $t }
    Start-Sleep -Milliseconds 800
    $panel = Find-Named "今日の消化状況*"
    Check "V-107a" ($panel.Count -ge 1) "「今日」に今日の消化状況が出る: $($panel[0].Current.Name)"
    $ring = @(Find-Named "進捗リング*")[0]
    Check "V-107b" ($ring -and $ring.Current.Name -like "*0*3*") "リングの表示が 0 / 3: $($ring.Current.Name)"
    Click-El (Done-Check "A"); Start-Sleep -Milliseconds 1000
    $ring = @(Find-Named "進捗リング*")[0]
    Check "V-107c" ($ring -and $ring.Current.Name -like "*1*3*") "1 件完了するとすぐ 1 / 3 になる: $($ring.Current.Name)"
    $bars = Find-Named "*完了 * 件*"
    Check "V-107d" ($bars.Count -ge 7) "直近 7 日の棒(ツールバー)が 7 本ある: $($bars.Count)"
    $todayBar = @($bars | Where-Object { $_.Current.Name -like "*(今日)*" })[0]
    Check "V-107e" ($todayBar -and $todayBar.Current.Name -like "*完了 1 件*") "今日の棒が 1 件: $($todayBar.Current.Name)"
    $null = Shot "N2-today"
    Select-View "すべて"; Start-Sleep -Milliseconds 800
    Check "V-107f" ((Find-Named "進捗リング*").Count -eq 0) "他のビュー(すべて)ではリングが出ない"
    Select-View "今日"; Start-Sleep -Milliseconds 800
    Resize 400 800
    $ring360 = @(Find-Named "進捗リング*")[0]
    $barsNarrow = Find-Named "*完了 * 件*"
    Check "V-107g" ($ring360 -ne $null -and $barsNarrow.Count -ge 7) "幅 360 でもリングと 7 本の棒が表示される: 棒 $($barsNarrow.Count)"
    $null = Shot "N2-today-360"
    Resize 1500 950

    # ───────── V-117: リングのクリック(今日) ─────────
    $ring = @(Find-Named "進捗リング*")[0]
    Click-El $ring; Start-Sleep -Milliseconds 900
    $titles = (Task-Titles) -join ","
    Check "V-117a" ($titles -eq "B,C") "リングのクリックで未完了だけの表示になる: $titles"
    Click-El (@(Find-Named "進捗リング*")[0]); Start-Sleep -Milliseconds 900
    $titles = (Task-Titles) -join ","
    Check "V-117b" ($titles -like "*A*" -and $titles -like "*B*") "もう一度クリックで元に戻る: $titles"

    # ───────── V-116: 棒のクリックでの絞り込み ─────────
    $bar = @(Find-Named "*(今日)*クリックで*")[0]
    Click-El $bar; Start-Sleep -Milliseconds 1000
    Check "V-116a" (Banner-Visible) "完了のある棒をクリックするとバナー(解除)が出る"
    Check "V-116b" ((Task-Titles) -join "," -eq "A") "その日に完了したタスクだけの一覧になる: $((Task-Titles) -join ',')"
    Check "V-116c" ((Header-Text) -like "*完了したタスク*") "日付つきの見出し: $(Header-Text)"
    Check "V-116d" (-not (Find-El -Id "QuickAddBox" -Timeout 1).Current.IsEnabled) "絞り込み中は追加欄が使えない"
    Invoke-El (Find-El -Name "日付での絞り込みを解除" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 1000
    Check "V-116e" ((-not (Banner-Visible)) -and ((Header-Text) -like "*今日*")) "「解除」で「今日」に戻る: $(Header-Text)"
    # 他のビューを選ぶと外れる
    Click-El (@(Find-Named "*(今日)*クリックで*")[0]); Start-Sleep -Milliseconds 900
    Select-View "すべて"; Start-Sleep -Milliseconds 900
    Check "V-116f" ((-not (Banner-Visible)) -and ((Header-Text) -eq "すべて")) "他のビューを選ぶと絞り込みが外れる: $(Header-Text)"

    # ───────── V-111: ふりかえり ─────────
    Select-View "ふりかえり"; Start-Sleep -Milliseconds 1200
    Check "V-111a" ((Header-Text) -eq "ふりかえり") "「ふりかえり」を開く: $(Header-Text)"
    $maps = Find-Named "*のヒートマップ*"
    Check "V-111b" ($maps.Count -ge 2) "ヒートマップが 2 つ(完了数・予定作業数): $(($maps | ForEach-Object { $_.Current.Name }) -join ' / ')"
    $cell = @(Find-Named "*完了 1 件*クリックで*")
    Check "V-111c" ($cell.Count -ge 1) "件数のあるマスがある(今日の完了 1 件): $($cell.Count)"
    Check "V-111d" ((Find-Named "進捗リング*").Count -ge 1) "ふりかえりにも進捗リングがある"
    $null = Shot "N2-review"
    Resize 400 800
    $null = Shot "N2-review-360"
    Check "V-114a" ((Find-Named "*のヒートマップ*").Count -ge 2) "幅 360 でもヒートマップが表示される"
    Resize 1500 950

    # ───────── V-116(マス)・V-117(ふりかえりのリング) ─────────
    $cell = @(Find-Named "*完了 1 件*クリックで*")[0]
    Click-El $cell; Start-Sleep -Milliseconds 1100
    Check "V-116g" ((Banner-Visible) -and ((Task-Titles) -join "," -eq "A")) "ヒートマップのマスのクリックで、その日の一覧になる: $((Task-Titles) -join ',') / $(Header-Text)"
    Invoke-El (Find-El -Name "日付での絞り込みを解除" -Type $CT::Button -Timeout 2); Start-Sleep -Milliseconds 1000
    Check "V-116h" ((Header-Text) -eq "ふりかえり") "「解除」でふりかえりに戻る: $(Header-Text)"
    Click-El (@(Find-Named "進捗リング*")[0]); Start-Sleep -Milliseconds 1000
    Check "V-117c" ((Header-Text) -like "*今日*") "ふりかえりでリングをクリックすると「今日」が開く: $(Header-Text)"
}
catch { Check "N2-script-error" $false $_.Exception.Message; $null = Shot "N2-error" }
finally { Stop-TestApp }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N2.txt")
