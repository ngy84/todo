# Small WinForms window used as a drag source by the UI tests (ASCII only: Windows PowerShell 5.1 reads
# BOM-less UTF-8 as ANSI). Dragging the label starts a FileDrop drag with the paths listed in ListFile
# (UTF-8, one path per line). Start with:  powershell.exe -STA -NoProfile -File DragSource.ps1 -ListFile files.txt
# Do not start it with -WindowStyle Hidden (the form would stay hidden).
param([string]$ListFile, [int]$X = 1560, [int]$Y = 300, [string]$Title = "DragSource-TodoTest")

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$paths = @(Get-Content -LiteralPath $ListFile -Encoding UTF8 | Where-Object { $_ })

$form = New-Object System.Windows.Forms.Form
$form.Text = $Title
$form.StartPosition = "Manual"
$form.Location = New-Object System.Drawing.Point($X, $Y)
$form.Size = New-Object System.Drawing.Size(320, 140)
$form.TopMost = $true

$label = New-Object System.Windows.Forms.Label
$label.Dock = "Fill"
$label.Text = "DRAG FROM HERE ($($paths.Count) files)"
$label.TextAlign = "MiddleCenter"
$label.BackColor = [System.Drawing.Color]::LightYellow
$form.Controls.Add($label)

$label.Add_MouseDown({
    $list = New-Object System.Collections.Specialized.StringCollection
    $list.AddRange([string[]]$paths)
    $data = New-Object System.Windows.Forms.DataObject
    $data.SetFileDropList($list)
    [void]$label.DoDragDrop($data, [System.Windows.Forms.DragDropEffects]::Copy)
})

[System.Windows.Forms.Application]::Run($form)
