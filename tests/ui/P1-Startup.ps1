# V-071 起動時間。Release ビルドの ToDo.exe を、新しいデータと既存データで数回起動し、ウィンドウが出るまでの時間を測る。
# 使い方: pwsh -STA -File tests\ui\P1-Startup.ps1 [Release の ToDo.exe のパス]。画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
param([string]$Exe = (Join-Path $PSScriptRoot "..\..\src\ToDo.App\bin\x64\Release\net8.0-windows10.0.19041.0\ToDo.exe"))
. "$PSScriptRoot\UiHelpers.ps1"
$script:ExePath = (Resolve-Path $Exe).Path
$fresh = @(); $existing = @()
try {
    for ($i = 0; $i -lt 3; $i++) { $fresh += Start-TestApp -Name p1 -Fresh; Stop-TestApp; Start-Sleep -Seconds 2 }
    for ($i = 0; $i -lt 5; $i++) { $existing += Start-TestApp -Name p1; Stop-TestApp; Start-Sleep -Seconds 2 }
    Check "V-071a" (($fresh | Measure-Object -Maximum).Maximum -lt 2000) "Release・新規 DB: 起動まで $($fresh -join ', ') ms(目標 2000 ms 以内)"
    Check "V-071b" (($existing | Measure-Object -Maximum).Maximum -lt 2000) "Release・既存データ: 起動まで $($existing -join ', ') ms(目標 2000 ms 以内)"
}
catch { Check "P1-script-error" $false $_.Exception.Message }
finally { Get-Process ToDo -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$(Split-Path $script:ExePath)*" } | Stop-Process -Force -ErrorAction SilentlyContinue }
