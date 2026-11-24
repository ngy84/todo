using System.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.App.ViewModels;
using ToDo.Core;
using ToDo.Data;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace ToDo.App;

/// <summary>
/// グループ / セクションのメニューからの、CSV のインポート・エクスポートと Markdown 出力(M10-4・M11。D-024)。
/// 外部へは送信しない(ファイルとクリップボードだけ)。
/// </summary>
public sealed partial class MainWindow
{
    private const long MaxCsvBytes = 10 * 1024 * 1024;

    // ───────── メニュー ─────────

    /// <summary>グループ / セクションのメニューに、CSV と Markdown の項目を足す。</summary>
    private void AddExportMenuItems(MenuFlyout menu, NavNode n)
    {
        if (n.IsGroup)
        {
            menu.Items.Add(MenuItem("CSV からタスクを追加…", n, CsvImport_Click));
            menu.Items.Add(MenuItem("CSV のテンプレートを保存…", n, CsvTemplate_Click));
        }
        menu.Items.Add(MenuItem("CSV にエクスポート…", n, CsvExport_Click));
        menu.Items.Add(MenuItem("Markdown で出力…", n, Markdown_Click));
    }

    private static (Guid GroupId, Guid? SectionId) ScopeOf(NavNode n) => n.IsGroup ? (n.Id, null) : (n.GroupId, n.Id);

    private async void CsvImport_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { IsGroup: true } g) await Safe(() => ImportCsvAsync(g));
    }

    private async void CsvTemplate_Click(object sender, RoutedEventArgs e) =>
        await Safe(async () =>
        {
            var path = await PickSavePathAsync("todo-template", "CSV", ".csv");
            if (path == null) return;
            await File.WriteAllBytesAsync(path, WithBom(TaskCsv.Template()));
            await ShowMessageAsync($"CSV のテンプレートを保存しました。\n{path}");
        });

    private async void CsvExport_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } n) await Safe(() => ExportCsvAsync(n));
    }

    private async void Markdown_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } n) await Safe(() => ExportMarkdownAsync(n));
    }

    // ───────── ファイル選択 ─────────

    /// <summary>Excel で開いても文字化けしないよう、BOM つき UTF-8 にする。</summary>
    private static byte[] WithBom(string text) => new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(text)).ToArray();

    private async Task<string?> PickSavePathAsync(string suggestedName, string typeName, string extension)
    {
        var picker = new FileSavePicker { SuggestedFileName = suggestedName };
        picker.FileTypeChoices.Add(typeName, new List<string> { extension });
        // 未パッケージのアプリでは、ピッカーにウィンドウを関連付ける必要がある
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return cleaned.Length == 0 ? "todo" : cleaned;
    }

    // ───────── CSV のインポート ─────────

    private async Task ImportCsvAsync(NavNode group)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".csv");
        picker.FileTypeFilter.Add(".txt");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSingleFileAsync();
        if (file == null) return;

        var info = new FileInfo(file.Path);
        if (info.Length > MaxCsvBytes) { await ShowMessageAsync("ファイルが大きすぎます(10 MB まで)。"); return; }
        var text = Csv.Decode(await File.ReadAllBytesAsync(file.Path));
        var preview = TaskCsv.Parse(text);

        if (!preview.CanImport)
        {
            await ShowMessageAsync(preview.FatalError ?? ErrorSummary(preview, "取り込めるタスクがありません。"));
            return;
        }

        var known = new HashSet<string>(group.Children.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
        var newSections = group.IsInbox ? new List<string>() : preview.Rows
            .Select(r => string.IsNullOrWhiteSpace(r.Task.Section) ? StatusRulesDefault : r.Task.Section.Trim())
            .Where(s => !known.Contains(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var panel = new StackPanel { Spacing = 8, MinWidth = 320 };
        panel.Children.Add(new TextBlock
        {
            Text = $"「{group.Name}」に {preview.Rows.Count} 件のタスクを追加します。" + (newSections.Count > 0 ? $"\n新しく作るセクション: {string.Join("、", newSections.Take(10))}" + (newSections.Count > 10 ? $" ほか {newSections.Count - 10} 件" : "") : ""),
            TextWrapping = TextWrapping.Wrap,
        });
        var sample = string.Join("\n", preview.Rows.Take(5).Select(r => "・" + r.Task.Title)) + (preview.Rows.Count > 5 ? $"\n…ほか {preview.Rows.Count - 5} 件" : "");
        panel.Children.Add(new TextBlock { Text = sample, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        if (preview.Errors.Count > 0 || preview.OmittedRows > 0)
            panel.Children.Add(new TextBlock { Text = ErrorSummary(preview, ""), TextWrapping = TextWrapping.Wrap, Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Firebrick) });

        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "CSV からタスクを追加", Content = new ScrollViewer { Content = new Border { Child = panel, Padding = new Thickness(0, 0, 16, 0) }, MaxHeight = 420 },
            PrimaryButtonText = "追加", CloseButtonText = "キャンセル", DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;

        var result = await VM.ImportCsvAsync(group.Id, preview.Rows);
        var msg = $"{result.Created} 件のタスクを追加しました。";
        if (result.SectionsCreated > 0) msg += $"\n新しいセクション {result.SectionsCreated} 件を作成しました。";
        if (result.UnknownStatuses > 0) msg += $"\nステータス名が見つからず「未着手」にしたタスク: {result.UnknownStatuses} 件";
        if (preview.Errors.Count > 0) msg += $"\nエラーのためスキップした行: {preview.Errors.Count} 件";
        await ShowMessageAsync(msg);
    }

    private const string StatusRulesDefault = StatusRules.DefaultSectionName;

    /// <summary>エラー行(最大 10 件)と、上限を超えて読まなかった行数の案内。</summary>
    private static string ErrorSummary(CsvImportPreview p, string lead)
    {
        var sb = new StringBuilder(lead);
        if (p.Errors.Count > 0)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append($"エラーのためスキップする行({p.Errors.Count} 件):");
            foreach (var e in p.Errors.Take(10)) sb.Append($"\n行 {e.Line}: {e.Message}");
            if (p.Errors.Count > 10) sb.Append($"\n…ほか {p.Errors.Count - 10} 件");
        }
        if (p.OmittedRows > 0)
            sb.Append($"\n上限({TaskCsv.MaxRows} 行)を超えた {p.OmittedRows} 行は取り込みません。");
        return sb.ToString().TrimStart('\n');
    }

    // ───────── CSV のエクスポート ─────────

    private async Task ExportCsvAsync(NavNode node)
    {
        var (groupId, sectionId) = ScopeOf(node);
        var path = await PickSavePathAsync(SafeFileName($"{node.Name}-{DateTime.Now:yyyyMMdd}"), "CSV", ".csv");
        if (path == null) return;
        var rows = await VM.GetCsvTasksAsync(groupId, sectionId);
        await File.WriteAllBytesAsync(path, WithBom(TaskCsv.Write(rows)));
        await ShowMessageAsync($"{rows.Count} 件のタスクをエクスポートしました。\n{path}");
    }

    // ───────── Markdown 出力 ─────────

    private async Task ExportMarkdownAsync(NavNode node)
    {
        var (groupId, sectionId) = ScopeOf(node);

        var done = new CheckBox { Content = "完了済みのタスクを含める", IsChecked = true };
        var memo = new CheckBox { Content = "メモを含める", IsChecked = true };
        var due = new CheckBox { Content = "期限・タグを含める", IsChecked = true };
        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = node.IsGroup ? $"グループ「{node.Name}」を出力します。" : $"セクション「{node.Name}」を出力します。", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(done);
        panel.Children.Add(memo);
        panel.Children.Add(due);

        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "Markdown で出力", Content = panel, PrimaryButtonText = "ファイルに保存…", SecondaryButtonText = "クリップボードにコピー",
            CloseButtonText = "キャンセル", DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        var choice = await dlg.ShowAsync();
        if (choice == ContentDialogResult.None) return;

        var options = new MarkdownOptions(done.IsChecked == true, memo.IsChecked == true, due.IsChecked == true);
        var group = await VM.GetMarkdownGroupAsync(groupId, sectionId);
        var text = MarkdownExporter.Write(group, options);
        var count = group.Sections.Sum(s => s.Tasks.Count(t => options.IncludeDone || !t.IsDone));

        if (choice == ContentDialogResult.Secondary)
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
            await ShowMessageAsync($"{count} 件のタスクを Markdown にして、クリップボードにコピーしました。");
            return;
        }

        var path = await PickSavePathAsync(SafeFileName(node.Name), "Markdown", ".md");
        if (path == null) return;
        await File.WriteAllTextAsync(path, text, new UTF8Encoding(false));
        await ShowMessageAsync($"{count} 件のタスクを Markdown で保存しました。\n{path}");
    }
}
