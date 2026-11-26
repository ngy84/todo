using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ToDo.Core;
using Windows.Foundation;
using Windows.System;
using Windows.UI;

namespace ToDo.App;

/// <summary>
/// ガントチャートの部品(M14 G2・G3。D-033)。左にタスクの列、右に時間軸(上に月・週・日の目盛り、本体にバー)を、
/// <see cref="Canvas"/> に<b>見えている行と日だけ</b>を自前で描く(数千件でも軽い。範囲の計算は Core の <see cref="GanttLayout"/>・<see cref="GanttRules"/>)。
/// 閲覧(選択・ダブルクリックで詳細)とズーム(日 / 週 / 月)・「今日へ」・キーボードでの行の移動まで。ドラッグ・Alt + 矢印での日付の編集(G4。計算は Core の <see cref="GanttEdit"/>、保存と Undo は呼び出し側)。
/// 狭い幅(&lt; 560 DIP)ではタスクの列を畳み、タイトルをバーの上に重ねる。色はテーマ(<see cref="UiColors.Theme"/>)に合わせて <see cref="Redraw"/> で描き直す。
/// </summary>
public sealed class GanttView : UserControl
{
    private const double HeaderHeight = 44, BarHeight = 16, BarTop = 6;

    private readonly ToggleButton _dayButton = ScaleButton(GanttScale.Day);
    private readonly ToggleButton _weekButton = ScaleButton(GanttScale.Week);
    private readonly ToggleButton _monthButton = ScaleButton(GanttScale.Month);
    private readonly Button _todayButton = new() { Content = "今日へ" };
    private readonly Button _undatedButton = new() { Visibility = Visibility.Collapsed };

    private readonly ColumnDefinition _listColumn = new() { Width = new GridLength(0) };
    private readonly Grid _listHost = new() { BorderThickness = new Thickness(0, 0, 1, 0) };
    private readonly Canvas _listCanvas = new();
    private readonly TranslateTransform _listShift = new();
    private readonly Grid _headerHost = new() { BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly Canvas _headerCanvas = new();
    private readonly TranslateTransform _headerShift = new();
    private readonly TextBlock _listHeader = new() { Text = "タスク", Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Canvas _body = new();
    private readonly ScrollViewer _scroll = new()
    {
        HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        VerticalScrollMode = ScrollMode.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    };

    private IReadOnlyList<GanttItem> _dated = Array.Empty<GanttItem>();
    private IReadOnlyList<GanttItem> _undated = Array.Empty<GanttItem>();
    private IReadOnlyList<GanttRow> _rows = Array.Empty<GanttRow>();
    private GanttRange _range = GanttRules.Range(Array.Empty<(DateTime?, DateTime?)>(), DateTime.Today);
    private GanttScale _requested = GanttRules.DefaultScale;
    private GanttScale _scale = GanttRules.DefaultScale;
    private bool _bySection;
    private Guid? _selected;
    private bool _pendingScrollToToday;

    /// <summary>バー・行をクリックしたとき(タスクの選択。詳細ペインに表示する)。</summary>
    public event Action<Guid>? TaskSelected;

    /// <summary>バー・行をダブルクリック / Enter したとき(詳細ペインを開く)。</summary>
    public event Action<Guid>? TaskOpened;

    /// <summary>ドラッグ・キーボードで開始日・期限が変わったとき(保存は呼び出し側。Id、新しい開始日、新しい期限)。</summary>
    public event Action<Guid, DateTime?, DateTime?>? DatesEdited;

    // ドラッグ中の状態(G4)
    private sealed record DragState(Guid Id, GanttHitPart Part, DateTime? Start, DateTime? Due, double PressX)
    {
        public bool Moving;
        public GanttDates Preview = new(Start, Due);
    }
    private DragState? _drag;
    private long _dragEndedAt = -10000;     // ドラッグが終わった時刻(直後の Tapped だけ無視する。発火しないこともあるので、フラグではなく時刻で見る)
    private const double DragThreshold = 4;

    public GanttView()
    {
        IsTabStop = true;
        UseSystemFocusVisuals = true;
        AutomationProperties.SetName(this, "ガントチャート");

        // ツールバー: 日 / 週 / 月 と「今日へ」
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(0, 0, 0, 8) };
        foreach (var b in new[] { _dayButton, _weekButton, _monthButton }) { tools.Children.Add(b); b.Click += ScaleButton_Click; }
        tools.Children.Add(_todayButton);
        _todayButton.Click += (_, _) => ScrollToToday();
        AutomationProperties.SetName(_todayButton, "今日へ");

        // 本体
        var grid = new Grid();
        grid.ColumnDefinitions.Add(_listColumn);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeaderHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var listHeaderHost = new Grid { BorderThickness = new Thickness(0, 0, 1, 1) };
        listHeaderHost.Children.Add(_listHeader);
        _listHeaderBorder = listHeaderHost;
        grid.Children.Add(listHeaderHost);

        _headerCanvas.RenderTransform = _headerShift;
        // 幅を持つ Canvas は、親より狭いと中央に寄る。左上にそろえて、本体のスクロールと目盛りの位置を一致させる
        _headerCanvas.HorizontalAlignment = HorizontalAlignment.Left;
        _headerCanvas.VerticalAlignment = VerticalAlignment.Top;
        _listCanvas.HorizontalAlignment = HorizontalAlignment.Left;
        _listCanvas.VerticalAlignment = VerticalAlignment.Top;
        _headerHost.Children.Add(_headerCanvas);
        Grid.SetColumn(_headerHost, 1);
        grid.Children.Add(_headerHost);

        _listCanvas.RenderTransform = _listShift;
        _listHost.Children.Add(_listCanvas);
        Grid.SetRow(_listHost, 1);
        grid.Children.Add(_listHost);

        // 背景を持たない Canvas は、何も描いていない部分でクリックを受け取れない。透明の背景を付けて、行の空白でも選べるようにする
        _body.Background = new SolidColorBrush(Colors.Transparent);
        _listCanvas.Background = new SolidColorBrush(Colors.Transparent);
        _body.HorizontalAlignment = HorizontalAlignment.Left;
        _body.VerticalAlignment = VerticalAlignment.Top;
        _scroll.Content = _body;
        Grid.SetRow(_scroll, 1);
        Grid.SetColumn(_scroll, 1);
        grid.Children.Add(_scroll);

        // 日付なし(下部)
        _undatedButton.Margin = new Thickness(0, 6, 0, 0);
        AutomationProperties.SetName(_undatedButton, "日付なしのタスク");

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(tools);
        Grid.SetRow(grid, 1);
        root.Children.Add(grid);
        Grid.SetRow(_undatedButton, 2);
        root.Children.Add(_undatedButton);
        Content = root;

        _listHost.SizeChanged += (_, e) => _listHost.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        _headerHost.SizeChanged += (_, e) => _headerHost.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        _scroll.SizeChanged += (_, _) => OnResized();
        SizeChanged += (_, _) => OnResized();
        _scroll.ViewChanged += (_, _) => { SyncShift(); Redraw(); };
        _body.PointerPressed += Body_PointerPressed;
        _body.PointerMoved += Body_PointerMoved;
        _body.PointerReleased += Body_PointerReleased;
        _body.PointerCanceled += (_, _) => CancelDrag();
        _body.PointerCaptureLost += (_, _) => CancelDrag();
        _body.Tapped += Body_Tapped;
        _body.DoubleTapped += Body_DoubleTapped;
        _listCanvas.Tapped += List_Tapped;
        _listCanvas.DoubleTapped += List_DoubleTapped;
        KeyDown += OnKeyDown;
        UpdateScaleButtons();
    }

    private readonly Grid _listHeaderBorder;

    private static ToggleButton ScaleButton(GanttScale scale)
    {
        var b = new ToggleButton { Content = GanttRules.ScaleLabel(scale), Tag = scale, MinWidth = 40, Padding = new Thickness(10, 4, 10, 4) };
        AutomationProperties.SetName(b, GanttRules.ScaleLabel(scale) + "の表示");
        return b;
    }

    // ───────── データ ─────────

    /// <summary>
    /// 表示するタスクを入れ替える。<paramref name="scrollToToday"/> が true なら今日の位置へ、false なら(範囲が変わっても)いま見ている日付を保つ。
    /// </summary>
    public void Rebuild(IReadOnlyList<GanttItem> items, bool bySection, Guid? selected, bool scrollToToday)
    {
        var hadView = _scroll.ViewportWidth > 0;
        var keepDate = hadView ? GanttRules.DateAt(_range, _scroll.HorizontalOffset, _scale) : (DateTime?)null;

        var (dated, undated) = GanttLayout.Split(items);
        _dated = dated;
        _undated = undated;
        _bySection = bySection;
        _selected = selected;
        _rows = GanttLayout.Rows(dated, bySection);
        _range = GanttRules.Range(dated.Select(i => (i.Start, i.Due)), DateTime.Today);
        _scale = GanttRules.FitScale(_range, _requested);
        UpdateExtent();
        UpdateUndated();
        UpdateScaleButtons();

        if (scrollToToday) _pendingScrollToToday = true;
        Redraw();
        if (_pendingScrollToToday) TryScrollToToday();
        else if (keepDate is { } d) ScrollToX(GanttRules.XOf(_range, d, _scale));
    }

    /// <summary>選択中のタスクを変える(行の強調)。</summary>
    public void Select(Guid? id)
    {
        if (_selected == id) return;
        _selected = id;
        Redraw();
    }

    private void UpdateExtent()
    {
        var width = GanttRules.TotalWidth(_range, _scale);
        var height = Math.Max(1, GanttLayout.TotalHeight(_rows));
        if (Math.Abs(_body.Width - width) > 0.5 || double.IsNaN(_body.Width)) _body.Width = width;
        if (Math.Abs(_body.Height - height) > 0.5 || double.IsNaN(_body.Height)) _body.Height = height;
        _headerCanvas.Width = width;
    }

    private void UpdateUndated()
    {
        if (_undated.Count == 0) { _undatedButton.Visibility = Visibility.Collapsed; return; }
        _undatedButton.Visibility = Visibility.Visible;
        _undatedButton.Content = $"日付なし {_undated.Count} 件(クリックで一覧)";
        var flyout = new MenuFlyout();
        foreach (var item in _undated.Take(50))
        {
            var id = item.Id;
            var mi = new MenuFlyoutItem { Text = item.Title };
            mi.Click += (_, _) => TaskSelected?.Invoke(id);
            flyout.Items.Add(mi);
        }
        if (_undated.Count > 50) flyout.Items.Add(new MenuFlyoutItem { Text = $"ほか {_undated.Count - 50} 件", IsEnabled = false });
        _undatedButton.Flyout = flyout;
    }

    // ───────── 拡大縮小・スクロール ─────────

    private void UpdateScaleButtons()
    {
        _dayButton.IsChecked = _requested == GanttScale.Day;
        _weekButton.IsChecked = _requested == GanttScale.Week;
        _monthButton.IsChecked = _requested == GanttScale.Month;
    }

    private void ScaleButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { Tag: GanttScale scale }) return;
        var keepDate = GanttRules.DateAt(_range, _scroll.HorizontalOffset, _scale);
        _requested = scale;
        _scale = GanttRules.FitScale(_range, scale);
        UpdateScaleButtons();
        UpdateExtent();
        Redraw();
        ScrollToX(GanttRules.XOf(_range, keepDate, _scale));     // 切り替える前に左端に見えていた日付を保つ
    }

    private void OnResized()
    {
        _listColumn.Width = new GridLength(GanttLayout.ListColumnWidth(ActualWidth));
        _listHeader.Visibility = _listColumn.Width.Value > 0 ? Visibility.Visible : Visibility.Collapsed;
        Redraw();
        if (_pendingScrollToToday) TryScrollToToday();
    }

    private void SyncShift()
    {
        _listShift.Y = -_scroll.VerticalOffset;
        _headerShift.X = -_scroll.HorizontalOffset;
    }

    private void ScrollToX(double x) =>
        DispatcherQueue.TryEnqueue(() => _scroll.ChangeView(Math.Max(0, x), null, null, true));

    private void ScrollToToday()
    {
        if (_scroll.ViewportWidth <= 0) { _pendingScrollToToday = true; return; }
        ScrollToX(GanttLayout.ScrollToToday(_range, DateTime.Today, _scale, _scroll.ViewportWidth));
    }

    private void TryScrollToToday()
    {
        if (_scroll.ViewportWidth <= 0) return;
        _pendingScrollToToday = false;
        ScrollToToday();
    }

    // ───────── 描画 ─────────

    /// <summary>色(テーマ・ステータス)を取り直して、見えている範囲を描き直す。</summary>
    public void Redraw()
    {
        var vw = _scroll.ViewportWidth;
        var vh = _scroll.ViewportHeight;
        if (vw <= 0 || vh <= 0) return;

        var now = DateTime.Now;
        var dips = GanttRules.DipsPerDay(_scale);
        var scrollX = _scroll.HorizontalOffset;
        var scrollY = _scroll.VerticalOffset;
        var totalW = GanttRules.TotalWidth(_range, _scale);
        var bodyH = Math.Max(_body.Height, vh);
        var fallback = new SolidColorBrush(Colors.Gray);
        var primary = UiColors.ThemeBrush("TextFillColorPrimaryBrush", fallback);
        var secondary = UiColors.ThemeBrush("TextFillColorSecondaryBrush", fallback);
        var divider = UiColors.ThemeBrush("DividerStrokeColorDefaultBrush", fallback);
        var accent = UiColors.ThemeBrush("AccentFillColorDefaultBrush", fallback);
        var dark = UiColors.Theme == ElementTheme.Dark;
        var red = new SolidColorBrush(UiColors.TryParse(dark ? "#FF6E6E" : "#C42B1C", out var rc) ? rc : Colors.Red);
        var weekendBrush = new SolidColorBrush(Color.FromArgb(0x1E, 128, 128, 128));
        var sectionBrush = new SolidColorBrush(Color.FromArgb(0x14, 128, 128, 128));

        _listHost.BorderBrush = divider;
        _headerHost.BorderBrush = divider;
        _listHeaderBorder.BorderBrush = divider;
        _listHeader.Foreground = secondary;
        SyncShift();

        _body.Children.Clear();
        _listCanvas.Children.Clear();
        _headerCanvas.Children.Clear();

        // 週末の背景と、目盛り(月・週・日)
        var days = GanttLayout.VisibleDays(_range, _scale, scrollX, vw);
        for (var i = days.FirstDay; i <= days.LastDay; i++)
            if (GanttRules.IsWeekend(_range.First.AddDays(i)))
                AddRect(_body, i * dips, 0, dips, bodyH, weekendBrush);

        var left = scrollX - 80;
        var right = scrollX + vw + 80;
        foreach (var tick in GanttRules.Ticks(_range, _scale, UiSettings.WeekStart))
        {
            if (tick.X < left || tick.X > right) continue;
            switch (tick.Kind)
            {
                case GanttTickKind.Month:
                    AddText(_headerCanvas, tick.Label, tick.X + 4, 2, 11, secondary, bold: true);
                    break;
                case GanttTickKind.Week:
                    AddText(_headerCanvas, tick.Label, tick.X + 3, 22, 10, secondary);
                    AddRect(_headerCanvas, tick.X, 20, 1, 22, divider);
                    AddRect(_body, tick.X, 0, 1, bodyH, divider);
                    break;
                case GanttTickKind.Day:
                    AddText(_headerCanvas, tick.Label, tick.X + Math.Max(2, (dips - 8 * tick.Label.Length) / 2), 26, 10, secondary);
                    break;
            }
        }

        // 行(見えている行だけ)
        var narrow = GanttLayout.IsNarrow(ActualWidth);
        var listWidth = _listColumn.Width.Value;
        var window = GanttLayout.VisibleRows(_rows, scrollY, vh);
        for (var r = window.First; r <= window.Last && !window.IsEmpty; r++)
        {
            var row = _rows[r];
            if (row.Kind == GanttRowKind.Section)
            {
                AddRect(_body, 0, row.Y, totalW, row.Height, sectionBrush);
                if (!narrow) AddText(_listCanvas, row.SectionName, 12, row.Y + 5, 12, primary, bold: true, maxWidth: Math.Max(0, listWidth - 20));
                else AddText(_body, row.SectionName, scrollX + 8, row.Y + 5, 12, primary, bold: true);
                continue;
            }

            var item = Shown(_dated[row.Index]);
            if (item.Id == _selected)
            {
                AddRect(_body, 0, row.Y, totalW, row.Height, accent, 0.14);
                if (!narrow) AddRect(_listCanvas, 0, row.Y, listWidth, row.Height, accent, 0.14);
            }
            if (!narrow)
                AddText(_listCanvas, item.Title, 24, row.Y + 5, 12, primary, maxWidth: Math.Max(0, listWidth - 32), faint: item.IsDone);

            var bar = GanttRules.Bar(item.Start, item.Due);
            if (GanttRules.Rect(_range, bar, _scale) is not { } rect) continue;
            if (rect.X + rect.Width < left || rect.X > right) continue;           // 見えている日の外のバーは描かない
            DrawBar(item, bar, rect, row, GanttStyle.Of(item, now), now, narrow, scrollX, red, primary);
            if (_drag is { Moving: true } dr && dr.Id == item.Id) DrawDragLabel(item, rect, row, primary);
        }

        // 今日の縦線
        if (GanttLayout.TodayLineX(_range, DateTime.Today, _scale) is { } tx)
        {
            AddRect(_body, tx - 1, 0, 2, bodyH, red, 0.8);
            _headerCanvas.Children.Add(new Polygon
            {
                Points = new PointCollection { new Point(tx - 5, 36), new Point(tx + 5, 36), new Point(tx, 43) },
                Fill = red,
            });
        }
    }

    private void DrawBar(GanttItem item, GanttBar bar, GanttRect rect, GanttRow row, GanttBarStyle style, DateTime now, bool narrow,
        double scrollX, Brush red, Brush primary)
    {
        var fill = UiColors.Brush(style.FillColor);
        var top = row.Y + BarTop;
        FrameworkElement shape;
        switch (bar.Kind)
        {
            case GanttBarKind.Span:
                shape = new Rectangle { Width = rect.Width, Height = BarHeight, RadiusX = 4, RadiusY = 4, Fill = fill, Opacity = style.Opacity };
                Canvas.SetLeft(shape, rect.X); Canvas.SetTop(shape, top);
                _body.Children.Add(shape);
                if (style.IsOverdue)                                        // 期限切れは、期限の側(右端)の 1 日ぶんを赤にする
                {
                    var cap = GanttRules.OverdueCap(rect, bar.Kind, _scale);
                    var capShape = new Rectangle { Width = cap.Width, Height = BarHeight, RadiusX = 4, RadiusY = 4, Fill = red, IsHitTestVisible = false };
                    Canvas.SetLeft(capShape, cap.X); Canvas.SetTop(capShape, top);
                    _body.Children.Add(capShape);
                }
                break;
            case GanttBarKind.DueOnly:                                      // ◆(期限切れは赤)
            {
                var cx = rect.X + rect.Width / 2;
                var cy = top + BarHeight / 2;
                shape = new Polygon
                {
                    Points = new PointCollection { new Point(cx, cy - 8), new Point(cx + 8, cy), new Point(cx, cy + 8), new Point(cx - 8, cy) },
                    Fill = style.IsOverdue ? red : fill, Opacity = style.Opacity,
                };
                _body.Children.Add(shape);
                break;
            }
            default:                                                        // ▶ 開始日から右へ開いた形
            {
                var tip = Math.Min(10, rect.Width / 2);
                shape = new Polygon
                {
                    Points = new PointCollection
                    {
                        new Point(rect.X, top), new Point(rect.X + rect.Width - tip, top), new Point(rect.X + rect.Width, top + BarHeight / 2),
                        new Point(rect.X + rect.Width - tip, top + BarHeight), new Point(rect.X, top + BarHeight),
                    },
                    Fill = fill, Opacity = style.Opacity,
                };
                _body.Children.Add(shape);
                break;
            }
        }
        AutomationProperties.SetName(shape, GanttStyle.Name(item, now));
        ToolTipService.SetToolTip(shape, GanttStyle.Tooltip(item, now));

        if (!narrow) return;
        // 狭い幅: タイトルをバーの上に重ねる(バーが短い・マークのときは右隣に)
        var label = new TextBlock { Text = item.Title, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis, IsHitTestVisible = false };
        label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = label.DesiredSize.Width;
        var onBar = bar.Kind == GanttBarKind.Span && rect.Width >= 40;
        if (onBar)
        {
            label.MaxWidth = Math.Max(0, rect.Width - 2 * GanttLayout.LabelPadding);
            label.Foreground = new SolidColorBrush(ContrastRules.Ratio(style.FillColor, "#FFFFFF") >= ContrastRules.Ratio(style.FillColor, "#1A1A1A") ? Colors.White : Color.FromArgb(255, 0x1A, 0x1A, 0x1A));
            Canvas.SetLeft(label, GanttLayout.LabelX(rect, scrollX, Math.Min(width, label.MaxWidth)));
        }
        else
        {
            label.Foreground = primary;
            Canvas.SetLeft(label, rect.X + rect.Width + 6);
        }
        Canvas.SetTop(label, top + 1);
        _body.Children.Add(label);
    }

    private static void AddRect(Canvas canvas, double x, double y, double w, double h, Brush fill, double opacity = 1)
    {
        var r = new Rectangle { Width = Math.Max(0, w), Height = Math.Max(0, h), Fill = fill, Opacity = opacity, IsHitTestVisible = false };
        Canvas.SetLeft(r, x); Canvas.SetTop(r, y);
        canvas.Children.Add(r);
    }

    private static void AddText(Canvas canvas, string text, double x, double y, double size, Brush brush, bool bold = false, double maxWidth = double.PositiveInfinity, bool faint = false)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = size, Foreground = brush, IsHitTestVisible = false,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, MaxWidth = maxWidth,
            Opacity = faint ? GanttStyle.DoneOpacity : 1,
        };
        Canvas.SetLeft(t, x); Canvas.SetTop(t, y);
        canvas.Children.Add(t);
    }

    // ───────── 操作 ─────────

    private Guid? TaskAtBody(TappedRoutedEventArgs e)
    {
        var p = e.GetPosition(_body);
        var hit = GanttHitTest.Test(_rows, _dated, _range, _scale, p.X, p.Y);
        return hit.TaskIndex >= 0 ? _dated[hit.TaskIndex].Id : null;
    }

    private Guid? TaskAtList(Point p)
    {
        var r = GanttLayout.RowAt(_rows, p.Y);
        return r >= 0 && _rows[r].Kind == GanttRowKind.Task ? _dated[_rows[r].Index].Id : null;
    }

    private void Body_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        if (Environment.TickCount64 - _dragEndedAt < 250) return;
        if (TaskAtBody(e) is { } id) TaskSelected?.Invoke(id);
    }

    private void Body_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var p = e.GetPosition(_body);
        var hit = GanttHitTest.Test(_rows, _dated, _range, _scale, p.X, p.Y);
        if (hit.TaskIndex >= 0) TaskOpened?.Invoke(_dated[hit.TaskIndex].Id);
    }

    private void List_Tapped(object sender, TappedRoutedEventArgs e)
    {
        Focus(FocusState.Pointer);
        if (TaskAtList(e.GetPosition(_listCanvas)) is { } id) TaskSelected?.Invoke(id);
    }

    private void List_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (TaskAtList(e.GetPosition(_listCanvas)) is { } id) TaskOpened?.Invoke(id);
    }

    // ───────── ドラッグでの日付の編集(G4) ─────────

    private void Body_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(_body);
        if (!pt.Properties.IsLeftButtonPressed) return;
        Focus(FocusState.Pointer);          // ドラッグ後は Tapped が来ないので、押した時点でフォーカスを取る(Esc・Ctrl + Z・Alt + 矢印を受けるため)
        var hit = GanttHitTest.Test(_rows, _dated, _range, _scale, pt.Position.X, pt.Position.Y);
        if (hit.TaskIndex < 0 || hit.Part == GanttHitPart.None) return;
        var item = _dated[hit.TaskIndex];
        if (!GanttEdit.CanEdit(item.IsDone)) return;                     // 完了したタスクは動かさない(選択だけ)
        _drag = new DragState(item.Id, hit.Part, item.Start, item.Due, pt.Position.X);
        _body.CapturePointer(e.Pointer);
    }

    private void Body_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        var pt = e.GetCurrentPoint(_body);
        if (_drag is not { } d)
        {
            // ホバー: 編集できるバーの端では、左右のサイズ変更のカーソル
            var hit = GanttHitTest.Test(_rows, _dated, _range, _scale, pt.Position.X, pt.Position.Y);
            var edge = hit.TaskIndex >= 0 && GanttEdit.CanEdit(_dated[hit.TaskIndex].IsDone)
                && hit.Part is GanttHitPart.StartEdge or GanttHitPart.EndEdge;
            ProtectedCursor = InputSystemCursor.Create(edge ? InputSystemCursorShape.SizeWestEast : InputSystemCursorShape.Arrow);
            return;
        }

        if (!pt.Properties.IsLeftButtonPressed)     // 離したことを受け取れなかったとき(状態を残さない)
        {
            _body.ReleasePointerCapture(e.Pointer);
            CancelDrag();
            return;
        }

        var dx = pt.Position.X - d.PressX;
        if (!d.Moving && Math.Abs(dx) < DragThreshold) return;
        d.Moving = true;
        d.Preview = Compute(d, GanttEdit.DaysForDelta(dx, _scale));
        Redraw();
        e.Handled = true;
    }

    private static GanttDates Compute(DragState d, int days) => d.Part switch
    {
        GanttHitPart.StartEdge => (d.Start ?? d.Due) is { } sb ? GanttEdit.ResizeStart(d.Start, d.Due, sb.Date.AddDays(days)) : new(d.Start, d.Due),
        GanttHitPart.EndEdge => (d.Due ?? d.Start) is { } eb ? GanttEdit.ResizeEnd(d.Start, d.Due, eb.Date.AddDays(days)) : new(d.Start, d.Due),
        _ => GanttEdit.MoveBy(d.Start, d.Due, days),
    };

    private void Body_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_drag is not { } d) return;
        _drag = null;
        _body.ReleasePointerCapture(e.Pointer);
        if (!d.Moving) return;
        _dragEndedAt = Environment.TickCount64;
        if (d.Preview.Start != d.Start || d.Preview.Due != d.Due) DatesEdited?.Invoke(d.Id, d.Preview.Start, d.Preview.Due);
        else Redraw();
    }

    /// <summary>ドラッグを取り消す(Esc・ポインターの取り消し)。保存しない。</summary>
    private void CancelDrag()
    {
        if (_drag == null) return;
        var moved = _drag.Moving;
        _drag = null;
        if (moved) { _dragEndedAt = Environment.TickCount64; Redraw(); }
    }

    /// <summary>描画用: ドラッグ中のタスクは、プレビューの日付で描く。</summary>
    private GanttItem Shown(GanttItem item) =>
        _drag is { Moving: true } d && d.Id == item.Id ? item with { Start = d.Preview.Start, Due = d.Preview.Due } : item;

    /// <summary>ドラッグ中の日付のツールチップ(バーの上に出す)。</summary>
    private void DrawDragLabel(GanttItem item, GanttRect rect, GanttRow row, Brush primary)
    {
        var border = new Border
        {
            Child = new TextBlock { Text = GanttEdit.DragLabel(item.Start, item.Due), FontSize = 11, Foreground = primary },
            Padding = new Thickness(6, 2, 6, 2), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1),
            Background = UiColors.ThemeBrush("SolidBackgroundFillColorBaseBrush", new SolidColorBrush(Colors.White)),
            BorderBrush = UiColors.ThemeBrush("DividerStrokeColorDefaultBrush", new SolidColorBrush(Colors.Gray)),
            IsHitTestVisible = false,
        };
        Canvas.SetLeft(border, Math.Max(_scroll.HorizontalOffset + 4, rect.X));
        Canvas.SetTop(border, Math.Max(0, row.Y - 20));
        _body.Children.Add(border);
    }

    private static bool IsDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private int CurrentRow()
    {
        if (_selected is not { } id) return -1;
        for (var i = 0; i < _rows.Count; i++)
            if (_rows[i].Kind == GanttRowKind.Task && _dated[_rows[i].Index].Id == id) return i;
        return -1;
    }

    /// <summary>↑↓・PageUp / PageDown・Home / End で行を移動し、Enter で詳細を開く。</summary>
    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var current = CurrentRow();
        if (e.Key == VirtualKey.Escape && _drag != null) { CancelDrag(); e.Handled = true; return; }
        if (e.Key is VirtualKey.Left or VirtualKey.Right && IsDown(VirtualKey.Menu))
        {
            // Alt + ←/→: バーを 1 日動かす。Alt + Shift + ←/→: 期限を 1 日動かす(完了したタスクは動かさない)
            e.Handled = true;
            if (current < 0 || _drag != null) return;
            var sel = _dated[_rows[current].Index];
            if (!GanttEdit.CanEdit(sel.IsDone)) return;
            var days = e.Key == VirtualKey.Left ? -1 : 1;
            var r = IsDown(VirtualKey.Shift) ? GanttEdit.ResizeEndBy(sel.Start, sel.Due, days) : GanttEdit.MoveBy(sel.Start, sel.Due, days);
            if (r.Start != sel.Start || r.Due != sel.Due) DatesEdited?.Invoke(sel.Id, r.Start, r.Due);
            return;
        }
        int target;
        switch (e.Key)
        {
            case VirtualKey.Down: target = GanttHitTest.MoveSelection(_rows, current, 1); break;
            case VirtualKey.Up: target = GanttHitTest.MoveSelection(_rows, current, -1); break;
            case VirtualKey.PageDown: target = GanttHitTest.MoveSelection(_rows, current, GanttHitTest.PageStep(_scroll.ViewportHeight)); break;
            case VirtualKey.PageUp: target = GanttHitTest.MoveSelection(_rows, current, -GanttHitTest.PageStep(_scroll.ViewportHeight)); break;
            case VirtualKey.Home: target = GanttHitTest.FirstTaskRow(_rows); break;
            case VirtualKey.End: target = GanttHitTest.LastTaskRow(_rows); break;
            case VirtualKey.Enter:
                if (current >= 0) { TaskOpened?.Invoke(_dated[_rows[current].Index].Id); e.Handled = true; }
                return;
            default: return;
        }
        e.Handled = true;
        if (target < 0) return;
        var y = GanttHitTest.ScrollToRow(_rows, target, _scroll.VerticalOffset, _scroll.ViewportHeight);
        if (Math.Abs(y - _scroll.VerticalOffset) > 0.5) DispatcherQueue.TryEnqueue(() => _scroll.ChangeView(null, y, null, true));
        TaskSelected?.Invoke(_dated[_rows[target].Index].Id);
    }
}
