# v0.8.0〜v0.12.0 の画面操作テスト: 起動直後の画面(スモーク)。タイトルバー(V-100)・未分類(V-085)・左ペイン。
# 画面操作テストはユーザーの指示があったときにのみ実行する(CLAUDE.md)。
. "$PSScriptRoot\UiHelpers.ps1"
. "$PSScriptRoot\Common.ps1"

try {
    $null = Start-TestApp -Name h -Fresh
    Focus-App
    $win = (Get-Root).Current.BoundingRectangle
    $null = Shot "H0-start"

    # ── タイトルバー(V-100) ──
    $burger = Find-El -Name "ナビゲーションの開閉" -Type $CT::Button -Timeout 3
    Check "V-100a" ($burger -ne $null) "タイトルバーにハンバーガー「ナビゲーションの開閉」がある"
    if ($burger) {
        $r = $burger.Current.BoundingRectangle
        Check "V-100b" (($r.Y - $win.Y) -lt 60 -and ($r.X - $win.X) -lt 80) "ハンバーガーが左上にある: ($([int]($r.X-$win.X)),$([int]($r.Y-$win.Y)))"
        Check "V-100c" ([Math]::Abs($r.Width - $r.Height) -le 3) "ハンバーガーは正方形: $([int]$r.Width) x $([int]$r.Height) px"
    }
    # 旧ハンバーガーが無い
    Check "V-100d" ((Find-El -Name "ナビゲーションを折りたたむ" -Type $CT::Button -Timeout 1) -eq $null) "旧「ナビゲーションを折りたたむ」ボタンは無い"

    # ── 左ペイン: 未分類(V-085) ──
    $names = Tree-Names
    Check "V-085a" ($names.Count -ge 2 -and $names[0] -like "*未分類*" -and $names[0] -like "*📥*") "ツリーの先頭が「📥 未分類」: $($names -join ' | ')"
    Check "V-085b" (($names | Where-Object { $_ -eq "未分類" }).Count -eq 1) "セクション「未分類」はマイタスクの下の 1 つだけ(未分類グループの内部セクションは出ない)"
    Check "V-085c" ($names -contains "マイタスク") "既定のグループ「マイタスク」がある"
    $null = Shot "H0-tree"
}
catch { Check "H0-script-error" $false $_.Exception.Message; $null = Shot "H0-error" }
$script:Results | Set-Content (Join-Path $script:Scratch "results-H0.txt")
# アプリは起動したまま(H1 以降が続けて操作する)
