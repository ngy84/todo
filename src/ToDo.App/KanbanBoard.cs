using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ToDo.App.ViewModels;
using ToDo.Core.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;

namespace ToDo.App;

/// <summary>
/// かんばんボード。列 = ステータス、カード = タスク。
/// 「セクション別」を有効にすると、セクションごとのレーン(行)に分かれる。
/// ドラッグ&ドロップで列間移動・同列内の並べ替えを行い、結果はイベントで通知する(DB 更新は呼び出し側)。
/// </summary>
public sealed class KanbanBoard : UserControl
{
    private const double ColumnWidth = 236;

    private readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollMode = ScrollMode.Enabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    /// <summary>1 つのセル(列 × レーン)に表示するカードの上限。大量のタスクで画面が重くならないようにする。</summary>
    public const int MaxCardsPerCell = 200;

    private IReadOnlyList<Status> _statuses = Array.Empty<Status>();
    private TaskVM? _dragging;
    private Guid? _selectedId;

    /// <summary>(移動するタスク, 移動先の列=ステータス, この手前に挿入(null なら末尾))</summary>
    public event Action<Guid, Guid, Guid?>? CardMoved;
    public event Action<TaskVM>? CardSelected;
    public event Action<TaskVM>? CardFlagClicked;
    public event Action<TaskVM>? CardTodayRequested;
    public event Action<TaskVM>? CardMoveSectionRequested;
    public event Action<TaskVM>? CardDeleteRequested;
    public event Action? ManageStatusesRequested;
    public event Action? AddStatusRequested;

    public KanbanBoard() => Content = _scroll;

    public void Rebuild(IReadOnlyList<Status> statuses, IReadOnlyList<TaskVM> tasks, bool swimlane,
        IReadOnlyList<(Guid Id, string Name)> sections, Guid? selectedTaskId)
    {
        var offset = _scroll.HorizontalOffset;
        _statuses = statuses;
        _selectedId = selectedTaskId;

        // 通常は列内でスクロールするため縦は固定。レーン表示は全体を縦スクロールする
        _scroll.VerticalScrollMode = swimlane ? ScrollMode.Enabled : ScrollMode.Disabled;
        _scroll.VerticalScrollBarVisibility = swimlane ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;

        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 6, Padding = new Thickness(0, 0, 12, 12) };
        foreach (var _ in statuses) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ColumnWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // 列ヘッダー
        for (var c = 0; c < statuses.Count; c++)
            PlaceAt(grid, MakeHeader(statuses[c], tasks.Count(t => t.StatusId == statuses[c].Id)), 0, c);
        PlaceAt(grid, MakeAddColumnButton(), 0, statuses.Count);

        if (!swimlane)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            for (var c = 0; c < statuses.Count; c++)
                PlaceAt(grid, MakeCell(statuses[c], tasks.Where(t => t.StatusId == statuses[c].Id).ToList(), false), 1, c);
        }
        else
        {
            var row = 1;
            foreach (var (sectionId, sectionName) in sections)
            {
                var laneTasks = tasks.Where(t => t.SectionId == sectionId).ToList();
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var title = new TextBlock
                {
                    Text = $"{sectionName}  ({laneTasks.Count})",
                    Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
                    Margin = new Thickness(0, 10, 0, 0),
                };
                Grid.SetColumnSpan(title, statuses.Count + 1);
                PlaceAt(grid, title, row, 0);
                row++;

                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var c = 0; c < statuses.Count; c++)
                    PlaceAt(grid, MakeCell(statuses[c], laneTasks.Where(t => t.StatusId == statuses[c].Id).ToList(), true), row, c);
                row++;
            }
        }

        _scroll.Content = grid;
        // 再構築で先頭へ戻らないよう、横スクロール位置を復元する
        DispatcherQueue.TryEnqueue(() => _scroll.ChangeView(offset, null, null, true));
    }

    /// <summary>選択中カードの強調表示を更新する(再構築なし)。</summary>
    public void Select(Guid? taskId)
    {
        _selectedId = taskId;
        foreach (var card in AllCards()) card.SetSelected(card.Task.Id == taskId);
    }

    private IEnumerable<KanbanCard> AllCards()
    {
        if (_scroll.Content is not Grid g) yield break;
        foreach (var child in g.Children)
            if (child is Border { Child: ListView lv })
                foreach (var item in lv.Items)
                    if (item is KanbanCard c) yield return c;
    }

    private static void PlaceAt(Grid grid, FrameworkElement e, int row, int col)
    {
        Grid.SetRow(e, row);
        Grid.SetColumn(e, col);
        grid.Children.Add(e);
    }

    // ───────── 列ヘッダー・列セル ─────────

    private FrameworkElement MakeHeader(Status status, int count)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(10, 8, 10, 8) };
        panel.Children.Add(new Border
        {
            Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center,
            Background = UiColors.Brush(status.Color),
        });
        panel.Children.Add(new TextBlock
        {
            Text = status.Name, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
        });
        panel.Children.Add(new TextBlock
        {
            Text = count.ToString(), VerticalAlignment = VerticalAlignment.Center,
            Foreground = UiColors.ThemeBrush("TextFillColorSecondaryBrush", new SolidColorBrush(Colors.Gray)),
        });

        var menu = new MenuFlyout();
        var manage = new MenuFlyoutItem { Text = "ステータスを管理…" };
        manage.Click += (_, _) => ManageStatusesRequested?.Invoke();
        menu.Items.Add(manage);
        var header = new Border
        {
            Child = panel, CornerRadius = new CornerRadius(6), ContextFlyout = menu,
            Background = UiColors.ThemeBrush("LayerFillColorDefaultBrush", new SolidColorBrush(Colors.Transparent)),
        };
        ToolTipService.SetToolTip(header, "右クリックでステータスを管理");
        return header;
    }

    private FrameworkElement MakeAddColumnButton()
    {
        var b = new Button { Content = "＋", VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(12, 5, 12, 6) };
        ToolTipService.SetToolTip(b, "列(ステータス)を追加");
        AutomationProperties.SetName(b, "列(ステータス)を追加");
        b.Click += (_, _) => AddStatusRequested?.Invoke();
        return b;
    }

    private FrameworkElement MakeCell(Status status, IReadOnlyList<TaskVM> cellTasks, bool autoHeight)
    {
        var lv = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            CanDragItems = true,
            AllowDrop = true,
            CanReorderItems = false,
            MinHeight = 64,
            Padding = new Thickness(0, 0, 10, 0),   // 列内の縦スクロールバーとカードが重ならないように
            Background = new SolidColorBrush(Colors.Transparent),   // 空の列でもドロップを受けられるように
            Tag = status.Id,
        };
        // レーン表示は高さを内容に合わせ、通常表示は列内でスクロールする
        ScrollViewer.SetVerticalScrollMode(lv, autoHeight ? ScrollMode.Disabled : ScrollMode.Auto);
        ScrollViewer.SetVerticalScrollBarVisibility(lv, autoHeight ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto);

        var itemStyle = new Style(typeof(ListViewItem));
        itemStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
        itemStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 6)));
        itemStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        lv.ItemContainerStyle = itemStyle;

        foreach (var t in cellTasks.Take(MaxCardsPerCell)) lv.Items.Add(MakeCard(t));
        if (cellTasks.Count > MaxCardsPerCell)
        {
            // 多すぎるときは省略し、絞り込み(検索・タグ・完了を隠す)を促す
            lv.Items.Add(new TextBlock
            {
                Text = $"ほか {cellTasks.Count - MaxCardsPerCell} 件(検索や絞り込みで表示を減らせます)",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 8),
                Foreground = UiColors.ThemeBrush("TextFillColorSecondaryBrush", new SolidColorBrush(Colors.Gray)),
            });
        }

        lv.DragItemsStarting += (_, e) =>
        {
            if (e.Items.Count == 0 || e.Items[0] is not KanbanCard c) return;
            _dragging = c.Task;
            e.Data.SetText(c.Task.Id.ToString());
            e.Data.RequestedOperation = DataPackageOperation.Move;
        };
        lv.DragItemsCompleted += (_, _) => _dragging = null;
        lv.DragOver += (_, e) =>
        {
            if (_dragging == null) return;
            e.AcceptedOperation = DataPackageOperation.Move;
            e.DragUIOverride.Caption = status.Name;
        };
        lv.Drop += (_, e) =>
        {
            if (_dragging == null) return;
            var id = _dragging.Id;
            var before = FindInsertBefore(lv, e.GetPosition(lv), id);
            e.Handled = true;
            CardMoved?.Invoke(id, status.Id, before);
        };

        return new Border
        {
            Child = lv, CornerRadius = new CornerRadius(6), Padding = new Thickness(0, 4, 0, 0),
        };
    }

    private KanbanCard MakeCard(TaskVM task)
    {
        var card = new KanbanCard(task);
        card.SetSelected(task.Id == _selectedId);
        card.FlagClicked += t => CardFlagClicked?.Invoke(t);
        card.Tapped += (_, _) => CardSelected?.Invoke(task);

        var menu = new MenuFlyout();
        var today = new MenuFlyoutItem { Text = task.IsToday ? "今日のタスクから外す" : "今日のタスクにする" };
        today.Click += (_, _) => CardTodayRequested?.Invoke(task);
        var move = new MenuFlyoutItem { Text = "別のセクションへ移動…" };
        move.Click += (_, _) => CardMoveSectionRequested?.Invoke(task);
        var delete = new MenuFlyoutItem { Text = "削除" };
        delete.Click += (_, _) => CardDeleteRequested?.Invoke(task);
        // ドラッグの代わりに、メニューからステータスを変更できる(キーボード操作向け)
        var statusMenu = new MenuFlyoutSubItem { Text = "ステータスを変更" };
        foreach (var st in _statuses.Where(s => s.Id != task.StatusId))
        {
            var target = st;
            var item = new MenuFlyoutItem { Text = st.Name };
            item.Click += (_, _) => CardMoved?.Invoke(task.Id, target.Id, null);
            statusMenu.Items.Add(item);
        }
        if (statusMenu.Items.Count > 0) menu.Items.Add(statusMenu);
        menu.Items.Add(today);
        menu.Items.Add(move);
        menu.Items.Add(delete);
        card.ContextFlyout = menu;
        return card;
    }

    /// <summary>ドロップ位置より下側にある最初のカード(= その手前に挿入する対象)。無ければ null(末尾)。</summary>
    private static Guid? FindInsertBefore(ListView lv, Point position, Guid draggedId)
    {
        for (var i = 0; i < lv.Items.Count; i++)
        {
            if (lv.Items[i] is not KanbanCard c || c.Task.Id == draggedId) continue;
            if (lv.ContainerFromIndex(i) is not FrameworkElement container) continue;
            var top = container.TransformToVisual(lv).TransformPoint(new Point(0, 0)).Y;
            if (position.Y < top + container.ActualHeight / 2) return c.Task.Id;
        }
        return null;
    }
}
