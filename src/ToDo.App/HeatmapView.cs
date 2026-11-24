using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// ヒートマップ(GitHub 風)1 種類分の部品(M16。D-031)。縦に曜日(7 行。並びは週の開始曜日)、横に週(列。古い週が左)。
/// 1 マス 12 DIP + 隙間 2 DIP。件数を段階色(<see cref="HeatmapPalette"/>)で表し、マスのツールチップに日付と件数を出す。
/// 長い期間は横にスクロールし、開くとき今日の列が見える位置へスクロールする。置き場所に依存しない(「ふりかえり」ビューが載せる)。
/// 色はテーマ(ライト / ダーク。<see cref="UiColors.Theme"/>)に合わせて、<see cref="Redraw"/> で描き直す。
/// </summary>
public sealed class HeatmapView : UserControl
{
    private const double Cell = 12, Gap = 2, Step = Cell + Gap, MonthRow = 16, WeekdayColumn = 22;

    private readonly HeatmapKind _kind;
    private readonly string _unitLabel;     // ツールチップ: 「完了」「予定」
    private readonly TextBlock _title = new();
    private readonly StackPanel _legend = new() { Orientation = Orientation.Horizontal, Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas _weekdays = new() { Width = WeekdayColumn };
    private readonly Canvas _canvas = new();
    private readonly ScrollViewer _scroller = new()
    {
        HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };

    private HeatmapLayout? _layout;
    private DayOfWeek _weekStart;
    private IReadOnlyDictionary<DateTime, int> _counts = new Dictionary<DateTime, int>();
    private int _max;
    private bool _showFuture;
    private bool _pendingScroll;
    private bool _syncing;

    /// <summary>件数のあるマスをクリックしたとき(その日のタスクへ絞り込む。D-032)。引数は日付と件数。</summary>
    public event Action<DateTime, int>? CellClicked;

    /// <summary>ユーザーが横にスクロールしたとき(2 つのヒートマップのスクロールをそろえるため)。</summary>
    public event Action<double>? Scrolled;

    public HeatmapView(HeatmapKind kind, string title, string unitLabel)
    {
        _kind = kind;
        _unitLabel = unitLabel;
        _title.Text = title;
        _title.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];

        var header = new Grid { ColumnSpacing = 12 };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(_title);
        Grid.SetColumn(_legend, 1);
        header.Children.Add(_legend);

        _canvas.HorizontalAlignment = HorizontalAlignment.Left;
        _scroller.Content = _canvas;
        var body = new Grid { ColumnSpacing = 4 };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        body.Children.Add(_weekdays);
        Grid.SetColumn(_scroller, 1);
        body.Children.Add(_scroller);

        var root = new StackPanel { Spacing = 6 };
        root.Children.Add(header);
        root.Children.Add(body);
        Content = root;

        _scroller.ViewChanged += (_, e) => { if (!_syncing && !e.IsIntermediate) Scrolled?.Invoke(_scroller.HorizontalOffset); };
        _scroller.SizeChanged += (_, _) => TryScrollToToday();
        _canvas.SizeChanged += (_, _) => TryScrollToToday();
    }

    /// <summary>描く。<paramref name="showFuture"/> が false なら、今日より先のマスは空白にする(完了数)。</summary>
    public void Render(HeatmapLayout layout, DayOfWeek weekStart, IReadOnlyDictionary<DateTime, int> counts, int max, bool showFuture)
    {
        _layout = layout;
        _weekStart = weekStart;
        _counts = counts;
        _max = max;
        _showFuture = showFuture;
        _pendingScroll = true;
        Redraw();
    }

    /// <summary>もう一方のヒートマップのスクロール位置に合わせる。</summary>
    public void SetOffset(double offset)
    {
        _syncing = true;
        try { _scroller.ChangeView(offset, null, null, true); }
        finally { _syncing = false; }
    }

    /// <summary>最後に受け取った値で描き直す(テーマの変更時)。</summary>
    public void Redraw()
    {
        if (_layout is not { } layout) return;
        var dark = UiColors.Theme == ElementTheme.Dark;
        var secondary = UiColors.ThemeBrush("TextFillColorSecondaryBrush", _title.Foreground);
        var outline = UiColors.Brush(HeatmapPalette.TodayOutline(dark));
        var order = WeekStartRules.Order(_weekStart);

        _canvas.Children.Clear();
        _weekdays.Children.Clear();
        _canvas.Width = layout.Weeks.Count * Step;
        _canvas.Height = MonthRow + 7 * Step;
        _weekdays.Height = _canvas.Height;
        _scroller.Height = _canvas.Height + 16;     // 横スクロールバーの分

        // 曜日名(固定の列。1・3・5 行目だけ。GitHub と同じ間引き)
        for (var pos = 1; pos <= 5; pos += 2)
        {
            var t = new TextBlock { Text = WeekStartRules.ShortLabel(order[pos]), FontSize = 10, Foreground = secondary };
            Canvas.SetLeft(t, 4);
            Canvas.SetTop(t, MonthRow + pos * Step - 1);
            _weekdays.Children.Add(t);
        }

        for (var col = 0; col < layout.Weeks.Count; col++)
        {
            var week = layout.Weeks[col];
            if (week.MonthLabel is { } month)
            {
                var m = new TextBlock { Text = $"{month} 月", FontSize = 11, Foreground = secondary };
                Canvas.SetLeft(m, col * Step);
                Canvas.SetTop(m, 0);
                _canvas.Children.Add(m);
            }
            for (var row = 0; row < 7; row++)
            {
                var cell = week.Cells[row];
                if (!cell.InRange || (cell.IsFuture && !_showFuture)) continue;
                _counts.TryGetValue(cell.Date, out var count);
                var level = HeatmapRules.Level(count, _max);
                var rect = new Rectangle
                {
                    Width = Cell, Height = Cell, RadiusX = 2, RadiusY = 2,
                    Fill = UiColors.Brush(HeatmapPalette.Color(_kind, dark, level)),
                };
                if (cell.IsToday)
                {
                    rect.Stroke = outline;
                    rect.StrokeThickness = 1.5;
                }
                Canvas.SetLeft(rect, col * Step);
                Canvas.SetTop(rect, MonthRow + row * Step);
                var tip = $"{cell.Date:yyyy/M/d}({WeekStartRules.ShortLabel(cell.Date.DayOfWeek)}) {_unitLabel} {count} 件" + (cell.IsToday ? "(今日)" : "");
                ToolTipService.SetToolTip(rect, tip);
                if (count > 0)
                {
                    // 0 件のマスは名前もクリックも付けない(数が多いため)。件数のあるマスのクリックで、その日のタスクを表示する(D-032)
                    var date = cell.Date;
                    var n = count;
                    tip += "。クリックでその日のタスクを表示";
                    ToolTipService.SetToolTip(rect, tip);
                    AutomationProperties.SetName(rect, tip);
                    rect.Tapped += (_, _) => CellClicked?.Invoke(date, n);
                }
                _canvas.Children.Add(rect);
            }
        }

        // 凡例: 少 □□□□□ 多
        _legend.Children.Clear();
        _legend.Children.Add(new TextBlock { Text = "少", FontSize = 11, Foreground = secondary, VerticalAlignment = VerticalAlignment.Center });
        for (var l = 0; l <= HeatmapRules.MaxLevel; l++)
            _legend.Children.Add(new Rectangle { Width = Cell, Height = Cell, RadiusX = 2, RadiusY = 2, Fill = UiColors.Brush(HeatmapPalette.Color(_kind, dark, l)) });
        _legend.Children.Add(new TextBlock { Text = "多", FontSize = 11, Foreground = secondary, VerticalAlignment = VerticalAlignment.Center });

        var total = _counts.Where(kv => kv.Key >= layout.RangeStart && (_showFuture || kv.Key <= layout.Today)).Sum(kv => kv.Value);
        AutomationProperties.SetName(this, $"{_title.Text}のヒートマップ。{layout.RangeStart:yyyy/M/d} から、合計 {total} 件、1 日の最大 {_max} 件");
        TryScrollToToday();
    }

    /// <summary>今日の列が見える位置(今日の列が右端になる位置。先の予定の列は右にスクロールすると見える)へスクロールする。</summary>
    private void TryScrollToToday()
    {
        if (!_pendingScroll || _layout is not { } layout) return;
        if (_scroller.ViewportWidth <= 0 || _scroller.ExtentWidth <= 0) return;
        _pendingScroll = false;
        var target = Math.Max(0, (layout.TodayColumn + 1) * Step - _scroller.ViewportWidth);
        DispatcherQueue.TryEnqueue(() =>
        {
            _syncing = true;
            try { _scroller.ChangeView(target, null, null, true); }
            finally { _syncing = false; }
            Scrolled?.Invoke(target);
        });
    }
}
