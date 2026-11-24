using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ToDo.App.ViewModels;
using ToDo.Core.Models;
using ToDo.Data;

namespace ToDo.App;

/// <summary>
/// ステータス管理ダイアログ(追加・名称変更・色・種別・並べ替え・削除)。
/// 各操作は即時に反映され、かんばんの列にもそのまま反映される。
/// </summary>
public static class StatusEditor
{
    private static readonly (StatusKind Kind, string Label)[] Kinds =
    {
        (StatusKind.NotStarted, "未着手"),
        (StatusKind.InProgress, "進行中"),
        (StatusKind.Done, "完了"),
    };

    public static async Task ShowAsync(MainViewModel vm, XamlRoot xamlRoot)
    {
        var rows = new StackPanel { Spacing = 6 };
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed,
            Foreground = new SolidColorBrush(Colors.IndianRed),
        };
        var hint = new TextBlock
        {
            Text = "種別は完了判定に使われます(名前を変えても挙動は変わりません)。「未着手」と「完了」の種別は最低 1 つずつ必要です。",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
        };

        // 追加行
        var addName = new TextBox { PlaceholderText = "新しいステータス名", MinWidth = 180 };
        var addKind = KindCombo(StatusKind.InProgress);
        var addButton = new Button { Content = "追加" };
        AutomationProperties.SetName(addName, "新しいステータス名");
        AutomationProperties.SetName(addKind, "新しいステータスの種別");
        var addRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        addRow.Children.Add(addName);
        addRow.Children.Add(addKind);
        addRow.Children.Add(addButton);

        async Task Refresh()
        {
            rows.Children.Clear();
            var statuses = await vm.GetCurrentStatusesAsync();
            for (var i = 0; i < statuses.Count; i++) rows.Children.Add(MakeRow(statuses, i));
        }

        // 失敗(ルール違反)はダイアログ内に表示し、画面は常に最新の状態へ戻す
        async Task Run(Func<Task> action)
        {
            error.Visibility = Visibility.Collapsed;
            try { await action(); }
            catch (TodoRuleException ex)
            {
                error.Text = ex.Message;
                error.Visibility = Visibility.Visible;
            }
            await Refresh();
        }

        FrameworkElement MakeRow(List<Status> all, int index)
        {
            var s = all[index];
            var grid = new Grid { ColumnSpacing = 6 };
            for (var c = 0; c < 6; c++)
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c == 1 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

            // 色(プリセットから選択)
            var colorButton = new Button
            {
                Content = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = UiColors.Brush(s.Color) },
                Padding = new Thickness(6),
            };
            AutomationProperties.SetName(colorButton, "色を変更");
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Padding = new Thickness(4) };
            var flyout = new Flyout { Content = swatches }; swatches.RequestedTheme = UiColors.Theme;
            foreach (var hex in UiColors.Presets)
            {
                var swatch = new Button
                {
                    Content = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = UiColors.Brush(hex) },
                    Padding = new Thickness(6),
                };
                var picked = hex;
                swatch.Click += async (_, _) =>
                {
                    flyout.Hide();
                    await Run(() => vm.UpdateStatusAsync(s, s.Name, s.Kind, picked));
                };
                swatches.Children.Add(swatch);
            }
            colorButton.Flyout = flyout;

            // 名前(フォーカスが外れたとき/Enter で確定)
            var name = new TextBox { Text = s.Name, MinWidth = 140 };
            AutomationProperties.SetName(name, "ステータス名");
            async Task Commit()
            {
                var text = name.Text.Trim();
                if (text.Length == 0 || text == s.Name) { name.Text = s.Name; return; }
                await Run(() => vm.UpdateStatusAsync(s, text, s.Kind, s.Color));
            }
            name.LostFocus += async (_, _) => await Commit();
            name.KeyDown += async (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) await Commit(); };

            // 種別
            var kind = KindCombo(s.Kind);
            AutomationProperties.SetName(kind, "種別");
            kind.SelectionChanged += async (_, e) =>
            {
                if (e.AddedItems.Count == 0 || kind.SelectedIndex < 0) return;
                var newKind = Kinds[kind.SelectedIndex].Kind;
                if (newKind != s.Kind) await Run(() => vm.UpdateStatusAsync(s, s.Name, newKind, s.Color));
            };

            // 並べ替え
            var up = new Button { Content = "↑", IsEnabled = index > 0 };
            var down = new Button { Content = "↓", IsEnabled = index < all.Count - 1 };
            AutomationProperties.SetName(up, "上へ");
            AutomationProperties.SetName(down, "下へ");
            up.Click += async (_, _) => await Run(() => Reorder(all, index, index - 1));
            down.Click += async (_, _) => await Run(() => Reorder(all, index, index + 1));

            // 削除(そのステータスのタスクの移行先を選ぶ)
            var delete = new Button { Content = "削除" };
            var targets = all.Where(x => x.Id != s.Id).ToList();
            var migrate = new ComboBox { ItemsSource = targets.Select(t => t.Name).ToList(), SelectedIndex = targets.Count > 0 ? 0 : -1, MinWidth = 160 };
            AutomationProperties.SetName(migrate, "移行先のステータス");
            var confirm = new Button { Content = "削除する" };
            var deletePanel = new StackPanel { Spacing = 8, Padding = new Thickness(4) };
            deletePanel.Children.Add(new TextBlock { Text = "このステータスのタスクの移行先" });
            deletePanel.Children.Add(migrate);
            deletePanel.Children.Add(confirm);
            var deleteFlyout = new Flyout { Content = deletePanel }; deletePanel.RequestedTheme = UiColors.Theme;
            delete.Flyout = deleteFlyout;
            confirm.Click += async (_, _) =>
            {
                deleteFlyout.Hide();
                if (migrate.SelectedIndex < 0) return;
                var target = targets[migrate.SelectedIndex];
                await Run(() => vm.DeleteStatusAsync(s.Id, target.Id));
            };

            void Place(UIElement e, int col) { Grid.SetColumn((FrameworkElement)e, col); grid.Children.Add(e); }
            Place(colorButton, 0);
            Place(name, 1);
            Place(kind, 2);
            Place(up, 3);
            Place(down, 4);
            Place(delete, 5);
            return grid;
        }

        Task Reorder(List<Status> all, int from, int to)
        {
            var ids = all.Select(x => x.Id).ToList();
            (ids[from], ids[to]) = (ids[to], ids[from]);
            return vm.ReorderStatusesAsync(ids);
        }

        async Task Add()
        {
            var text = addName.Text.Trim();
            if (text.Length == 0) return;
            addName.Text = "";
            await Run(() => vm.AddStatusAsync(text, Kinds[Math.Max(addKind.SelectedIndex, 0)].Kind));
        }
        addButton.Click += async (_, _) => await Add();
        addName.KeyDown += async (_, e) => { if (e.Key == Windows.System.VirtualKey.Enter) await Add(); };

        var content = new StackPanel { Spacing = 10, Margin = new Thickness(0, 0, 16, 0) };   // 幅は固定しない(最小 360 DIP のウィンドウに収める)
        content.Children.Add(hint);
        content.Children.Add(error);
        content.Children.Add(new ScrollViewer { Content = new Border { Child = rows, Padding = new Thickness(0, 0, 14, 0) }, MaxHeight = 340, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        content.Children.Add(addRow);

        await Refresh();
        await new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "ステータスの管理", CloseButtonText = "閉じる", XamlRoot = xamlRoot,
            Content = new ScrollViewer { Content = content, MaxHeight = DialogLayout.MaxContentHeight(xamlRoot, 560), VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
        }.ShowAsync();
    }

    private static ComboBox KindCombo(StatusKind selected)
    {
        var combo = new ComboBox { ItemsSource = Kinds.Select(k => k.Label).ToList(), MinWidth = 100 };
        combo.SelectedIndex = Array.FindIndex(Kinds, k => k.Kind == selected);
        return combo;
    }
}
