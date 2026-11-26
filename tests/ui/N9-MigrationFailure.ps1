# v0.18.12: DB マイグレーション失敗時(V-077)。壊れた todo.db(Groups テーブルが先にある)で起動し、
# クラッシュせずエラーのメッセージが出ること・退避バックアップ(todo.db.bak)が残ること・OK で終了コード 1 で終わることを確認する。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。検証用のデータフォルダだけを使う。
. "$PSScriptRoot\UiHelpers.ps1"

$dir = Join-Path $script:Scratch "data-mig"
Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $dir -Force | Out-Null
$py = (Get-Command python -ErrorAction SilentlyContinue).Source
if (-not $py) { throw "python が必要です(壊れた DB の作成に使う)" }
$db = Join-Path $dir "todo.db"
$mk = Join-Path $script:Scratch "make-broken-db.py"
@"
import sqlite3, sys
c = sqlite3.connect(sys.argv[1])
c.execute("create table Groups (Id text primary key, junk text)")
c.execute("create table __EFMigrationsHistory (MigrationId text primary key, ProductVersion text)")
c.execute("insert into __EFMigrationsHistory values ('00000000000000_Fake', '8.0.0')")
c.commit(); c.close()
"@ | Set-Content $mk -Encoding UTF8
& $py -I $mk $db
if (-not (Test-Path $db)) { throw "壊れた DB を作れませんでした" }

$p = $null
try {
    $env:TODO_DATA_DIR = $dir
    $p = Start-Process $script:ExePath -PassThru
    $box = $null
    $deadline = (Get-Date).AddSeconds(20)
    while ((Get-Date) -lt $deadline -and -not $box) {
        Start-Sleep -Milliseconds 400
        $p.Refresh()
        if ($p.HasExited) { break }
        $cond = New-Object $PC ($AE::ProcessIdProperty), $p.Id
        $box = $AE::RootElement.FindFirst($TS::Children, $cond)
    }
    Check "V-077a" ($box -ne $null -and -not $p.HasExited) "マイグレーションに失敗しても、クラッシュせずにエラーのウィンドウが出る(exit=$(if ($p.HasExited) { $p.ExitCode } else { '実行中' }))"
    if ($box) {
        $texts = @($box.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition) | ForEach-Object { $_.Current.Name }) -join " | "
        Check "V-077b" ($texts -like "*データベースを開けませんでした*" -and $texts -like "*todo.db.bak*") "メッセージにバックアップ(todo.db.bak)のことが書かれている"
    }
    Check "V-077c" (Test-Path "$db.bak") "更新の前に、既存の DB が todo.db.bak に退避されている"
    Check "V-077d" ((Get-Item "$db.bak").Length -eq (Get-Item $db).Length) "todo.db は壊れたまま(上書きされていない)で、バックアップと同じ内容"
    if ($box) {
        $ok = $box.FindFirst($TS::Descendants, (Cond-Name "OK"))      # メッセージボックスの OK(Pane として見える)
        if ($ok) { Click-El $ok }
        $null = $p.WaitForExit(8000)
        Check "V-077e" ($p.HasExited -and $p.ExitCode -eq 1) "OK を押すとアプリが終了する(終了コード 1): $(if ($p.HasExited) { $p.ExitCode } else { '実行中' })"
    }
}
catch { Check "N9-script-error" $false $_.Exception.Message }
finally { if ($p -and -not $p.HasExited) { $p | Stop-Process -Force -ErrorAction SilentlyContinue } }
$script:Results | Set-Content (Join-Path $script:Scratch "results-N9.txt")
