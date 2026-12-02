using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ToDo.App.ViewModels;
using ToDo.Core;
using ToDo.Data;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace ToDo.App;

/// <summary>
/// 複数選択と一括操作(M10。D-024)。一覧(Ctrl / Shift + クリック、Ctrl+A)で 2 件以上を選ぶと、詳細ペインに一括操作が出る。
/// 元に戻す(Undo)は無い。削除は確認ダイアログ。クイック追加欄に複数行を貼り付けると、複数のタスクを追加できる。
/// </summary>
public sealed partial class MainWindow
{
    // ───────── 一括操作パネル ─────────

    /// <summary>複数選択中は、詳細の代わりに一括操作パネルを出す。</summary>
    private void UpdateBulkPanel()
    {
        BulkPanel.Visibility = VM.IsBulk ? Visibility.Visible : Visibility.Collapsed;
        BulkTitleText.Text = VM.BulkText;
    }

    private async void BulkComplete_Click(object sender, RoutedEventArgs e) => await BulkCompleteAsync();
    private async void BulkReopen_Click(object sender, RoutedEventArgs e) => await BulkRunAsync(() => VM.BulkReopenAsync());
    private async void BulkTodayOn_Click(object sender, RoutedEventArgs e) => await BulkRunAsync(() => VM.BulkTodayAsync(true));
    private async void BulkTodayOff_Click(object sender, RoutedEventArgs e) => await BulkRunAsync(() => VM.BulkTodayAsync(false));
    private async void BulkFlagOn_Click(object sender, RoutedEventArgs e) => await BulkRunAsync(() => VM.BulkFlagAsync(true));
    private async void BulkFlagOff_Click(object sender, RoutedEventArgs e) => await BulkRunAsync(() => VM.BulkFlagAsync(false));
    private async void BulkMove_Click(object sender, RoutedEventArgs e) => await BulkMoveAsync();
    private async void BulkDue_Click(object sender, RoutedEventArgs e) => await BulkDueAsync();
    private async void BulkDelete_Click(object sender, RoutedEventArgs e) => await BulkDeleteAsync();
    private void BulkClear_Click(object sender, RoutedEventArgs e) => ClearSelection();

    private void ClearSelection()
    {
        TaskList.SelectedItems.Clear();
        VM.ClearSelectionState();
    }

    private async Task BulkRunAsync(Func<Task<BulkResult>> action)
    {
        if (!VM.IsBulk) return;
        await Safe(async () => await action());
    }

    /// <summary>選択全体を完了にする。繰り返しタスクの次回分を作った件数は結果で案内する。</summary>
    private async Task BulkCompleteAsync(bool toggle = false)
    {
        if (!VM.IsBulk) return;
        BulkResult? result = null;
        var ok = await Safe(async () => result = toggle ? await VM.BulkToggleDoneAsync() : await VM.BulkCompleteAsync());
        if (ok && result is { NextGenerated: > 0 } r)
            await ShowMessageAsync($"{r.Changed} 件を完了にしました。繰り返しタスクの次回分を {r.NextGenerated} 件作成しました。");
    }

    private async Task BulkDeleteAsync()
    {
        if (!VM.IsBulk) return;
        var n = VM.SelectedCount;
        if (!await ConfirmAsync($"選択した {n} 件のタスクと、そのサブタスク・添付ファイルを削除します。元に戻すことはできません。")) return;
        await Safe(async () => await VM.BulkDeleteAsync());
    }

    private async Task BulkMoveAsync()
    {
        if (!VM.IsBulk) return;
        var items = VM.AllSections().ToList();
        if (items.Count == 0) { await ShowMessageAsync("移動先のセクションがありません。"); return; }

        var combo = new ComboBox { ItemsSource = items.Select(i => i.Label).ToList(), SelectedIndex = 0, MinWidth = 280 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(combo, "移動先のセクション");
        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = $"選択した {VM.SelectedCount} 件の移動先", Content = combo, PrimaryButtonText = "移動", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary || combo.SelectedIndex < 0) return;
        var target = items[combo.SelectedIndex].SectionId;
        await Safe(async () => await VM.BulkMoveAsync(target));
    }

    /// <summary>選択全体の期限を変更する(日付、任意で時刻。または期限を解除)。繰り返しタスクは解除できないので、その件数を案内する。</summary>
    private async Task BulkDueAsync()
    {
        if (!VM.IsBulk) return;
        var picker = new CalendarDatePicker { Date = DateTimeOffset.Now.Date, MinWidth = 200, Header = "期限", FirstDayOfWeek = UiSettings.WeekStartForPicker };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(picker, "新しい期限の日付");
        var withTime = new CheckBox { Content = "時刻も指定する" };
        var time = new TimePicker { Time = new TimeSpan(18, 0, 0), IsEnabled = false, MinuteIncrement = 5 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(time, "新しい期限の時刻");
        withTime.Checked += (_, _) => time.IsEnabled = true;
        withTime.Unchecked += (_, _) => time.IsEnabled = false;
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(picker);
        panel.Children.Add(withTime);
        panel.Children.Add(time);
        panel.Children.Add(new TextBlock
        {
            Text = "開始日が新しい期限より後のタスクは、開始日を期限の日に揃えます。通知の日時は変えません。",
            TextWrapping = TextWrapping.Wrap, Opacity = 0.75,
        });

        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = $"選択した {VM.SelectedCount} 件の期限", Content = panel,
            PrimaryButtonText = "変更", SecondaryButtonText = "期限を解除", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        var result = await dlg.ShowAsync();
        if (result == ContentDialogResult.None) return;

        DateTime? due = null;
        var hasTime = false;
        if (result == ContentDialogResult.Primary)
        {
            if (picker.Date is not { } date) { await ShowMessageAsync("日付を選んでください。"); return; }
            hasTime = withTime.IsChecked == true;
            due = date.Date + (hasTime ? time.Time : TimeSpan.Zero);
        }
        else if (!await ConfirmAsync($"選択した {VM.SelectedCount} 件の期限を解除します。元に戻すことはできません。")) return;

        BulkResult? r = null;
        var ok = await Safe(async () => r = await VM.BulkDueAsync(due, hasTime));
        if (ok && due == null && r is { } res && res.Skipped > 0)
            await ShowMessageAsync("繰り返しタスクの期限は解除できないため、変更しなかったものがあります(期限がもともと無いタスクを含みます)。");
    }

    // ───────── メニュー・キー ─────────

    /// <summary>複数選択中に、選択した行で開くメニュー(「選択した N 件を…」)。</summary>
    private MenuFlyout BuildBulkMenu()
    {
        var n = VM.SelectedCount;
        var menu = new MenuFlyout();
        menu.Items.Add(BulkItem($"選択した {n} 件を完了にする", async () => await BulkCompleteAsync()));
        menu.Items.Add(BulkItem($"選択した {n} 件を未完了に戻す", () => BulkRunAsync(() => VM.BulkReopenAsync())));
        menu.Items.Add(BulkItem($"選択した {n} 件を今日のタスクにする", () => BulkRunAsync(() => VM.BulkTodayAsync(true))));
        menu.Items.Add(BulkItem($"選択した {n} 件を今日のタスクから外す", () => BulkRunAsync(() => VM.BulkTodayAsync(false))));
        menu.Items.Add(BulkItem($"選択した {n} 件にフラグを付ける", () => BulkRunAsync(() => VM.BulkFlagAsync(true))));
        menu.Items.Add(BulkItem($"選択した {n} 件のフラグを外す", () => BulkRunAsync(() => VM.BulkFlagAsync(false))));
        menu.Items.Add(BulkItem($"選択した {n} 件の期限を変更…", BulkDueAsync));
        menu.Items.Add(BulkItem($"選択した {n} 件を別のセクションへ移動…", BulkMoveAsync));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(BulkItem($"選択した {n} 件を削除…", BulkDeleteAsync));
        menu.Items.Add(BulkItem("選択を解除", () => { ClearSelection(); return Task.CompletedTask; }));
        return menu;
    }

    private static MenuFlyoutItem BulkItem(string text, Func<Task> run)
    {
        var item = new MenuFlyoutItem { Text = text };
        item.Click += async (_, _) => await run();
        return item;
    }

    private async void TaskList_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.OriginalSource is CheckBox or Button or TextBox) return;
        await HandleBulkKeyAsync(e);
    }

    /// <summary>複数選択中のキー操作(一覧にフォーカスがあるとき)。処理したら true。</summary>
    private async Task<bool> HandleBulkKeyAsync(KeyRoutedEventArgs e)
    {
        if (!VM.IsBulk) return false;
        if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            ClearSelection();
            return true;
        }

        var chord = ChordOf(e.Key);
        if (chord == _shortcuts[ShortcutCommand.DeleteTask])
        {
            e.Handled = true;
            await BulkDeleteAsync();
            return true;
        }
        if (chord == _shortcuts[ShortcutCommand.ToggleDone])
        {
            e.Handled = true;
            await BulkCompleteAsync(toggle: true);
            return true;
        }
        return false;
    }

    // ───────── 複数行の貼り付けで複数件を追加(M10-3) ─────────

    /// <summary>
    /// クイック追加欄への貼り付け。複数行なら「N 件を追加しますか」と確認して追加する。1 行のときは通常の貼り付けと同じ
    /// (貼り付けの内容は非同期でしか読めないため、いったん処理を引き取って、1 行なら自分で挿入する)。
    /// </summary>
    private async void QuickAddBox_Paste(object sender, TextControlPasteEventArgs e)
    {
        DataPackageView content;
        try { content = Clipboard.GetContent(); }
        catch { return; }
        if (!content.Contains(StandardDataFormats.Text)) return;   // 画像・ファイルなどは既定の動作に任せる

        e.Handled = true;
        string text;
        try { text = await content.GetTextAsync(); }
        catch { return; }

        var parsed = BulkTextParser.Parse(text);
        if (parsed.Tasks.Count <= 1 && parsed.SubtaskCount == 0)
        {
            // 1 行だけ: そのまま入力欄へ(改行・前後の空白は除く)
            QuickAddBox.SelectedText = text.Replace("\r", " ").Replace("\n", " ").Trim();
            QuickAddBox.SelectionStart += QuickAddBox.SelectionLength;
            QuickAddBox.SelectionLength = 0;
            return;
        }
        await AddPastedTasksAsync(parsed);
    }

    private async Task AddPastedTasksAsync(BulkTextResult parsed)
    {
        if (parsed.Tasks.Count == 0) return;

        var message = $"{parsed.Tasks.Count} 件のタスクを追加しますか?";
        if (parsed.SubtaskCount > 0) message += $"(サブタスク {parsed.SubtaskCount} 件を含む)";
        var preview = string.Join("\n", parsed.Tasks.Take(5).Select(t => "・" + t.Title));
        if (parsed.Tasks.Count > 5) preview += $"\n…ほか {parsed.Tasks.Count - 5} 件";

        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = preview, TextWrapping = TextWrapping.Wrap, Opacity = 0.75 });
        if (parsed.Truncated)
            panel.Children.Add(new TextBlock
            {
                Text = $"一度に追加できるのは {BulkTextParser.MaxTasks} 件までです。超えた {parsed.OmittedCount} 件は追加されません。",
                TextWrapping = TextWrapping.Wrap,
            });

        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "複数のタスクを追加", Content = panel, PrimaryButtonText = "追加", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary) return;
        await Safe(async () => await VM.AddTasksAsync(parsed.Tasks));
    }
}
