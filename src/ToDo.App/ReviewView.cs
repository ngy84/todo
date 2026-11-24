using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using ToDo.Core;

namespace ToDo.App;

/// <summary>「ふりかえり」ビューに表示するデータ(M16。D-031)。</summary>
public sealed record ReviewData(
    TodayProgress Progress,
    IReadOnlyList<DayCount> Daily,
    HeatmapLayout Layout,
    DayOfWeek WeekStart,
    IReadOnlyDictionary<DateTime, int> Completed,
    int CompletedMax,
    IReadOnlyDictionary<DateTime, int> Planned,
    int PlannedMax);

/// <summary>
/// 「ふりかえり」ビュー(統計の画面。タスクの一覧の代わりに中央に出す): 今日の消化状況(4.14 章)+ 完了数のヒートマップ + 予定作業数のヒートマップ。
/// 2 つのヒートマップは同じ列(週)で並べ、横スクロールをそろえる。縦に長いときは縦にスクロールする。
/// </summary>
public sealed class ReviewView : UserControl
{
    private readonly TodayProgressView _today = new();
    private readonly HeatmapView _completed = new(HeatmapKind.Completed, "完了数", "完了");
    private readonly HeatmapView _planned = new(HeatmapKind.Planned, "予定作業数", "予定");
    /// <summary>ヒートマップのマス・今日の消化状況の棒をクリックしたとき(種類と日付。D-032)。</summary>
    public event Action<DayFilterKind, DateTime>? DayRequested;

    /// <summary>今日の消化状況のリングをクリックしたとき(「今日」ビューを開く)。</summary>
    public event Action? OpenTodayRequested;

    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, FontSize = 12 };

    public ReviewView()
    {
        var todayTitle = new TextBlock { Text = "今日の消化状況" };
        todayTitle.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        _note.Text = "完了数: その日に完了したタスクの数(いま完了のものだけ)。予定作業数: 期限がその日のタスクと、今日のタスクに設定した日がその日のタスクの数(完了を含む。今日より先の 4 週間も表示)。"
                   + "色が濃いほど件数が多く、完了数は緑、予定作業数は青で表します。件数のあるマスをクリックすると、その日のタスクを一覧で表示します。期間と週の開始曜日は設定で変えられます。";

        var panel = new StackPanel { Spacing = 20, Padding = new Thickness(0, 4, 16, 16) };
        var todaySection = new StackPanel { Spacing = 4 };
        todaySection.Children.Add(todayTitle);
        todaySection.Children.Add(_today);
        panel.Children.Add(todaySection);
        panel.Children.Add(_completed);
        panel.Children.Add(_planned);
        panel.Children.Add(_note);

        Content = new ScrollViewer
        {
            Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Auto, HorizontalScrollMode = ScrollMode.Disabled,
        };
        AutomationProperties.SetName(this, "ふりかえり");

        _today.RingHint = "クリックで「今日」ビューを開く";
        _today.RingClicked += () => OpenTodayRequested?.Invoke();
        _today.DayClicked += d => DayRequested?.Invoke(DayFilterKind.Completed, d);
        _completed.CellClicked += (d, _) => DayRequested?.Invoke(DayFilterKind.Completed, d);
        _planned.CellClicked += (d, _) => DayRequested?.Invoke(DayFilterKind.Planned, d);

        _completed.Scrolled += o => _planned.SetOffset(o);
        _planned.Scrolled += o => _completed.SetOffset(o);
    }

    public void Render(ReviewData data)
    {
        _today.Render(data.Progress, data.Daily);
        _completed.Render(data.Layout, data.WeekStart, data.Completed, data.CompletedMax, showFuture: false);
        _planned.Render(data.Layout, data.WeekStart, data.Planned, data.PlannedMax, showFuture: true);
    }

    /// <summary>テーマの変更時に、色を描き直す。</summary>
    public void Redraw()
    {
        _today.Redraw();
        _completed.Redraw();
        _planned.Redraw();
    }
}
