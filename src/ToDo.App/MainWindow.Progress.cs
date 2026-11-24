using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// 今日の消化状況(M13。D-030): 「今日」ビューの見出しの下に、進捗リング(完了数 / 対象数)と直近 7 日の完了数の棒を出す。
/// 値は <see cref="ViewModels.MainViewModel.RefreshTodayProgressAsync"/> が一覧の再読込のたびに更新する。
/// 日付をまたいだとき(0 時)は、タイマーで日付の変化を見て一覧を読み直す(期限が今日の対象・持ち越しが変わるため)。
/// </summary>
public sealed partial class MainWindow
{
    private const double BarAreaHeight = 36;
    private const double BarWidth = 26;
    private DateTime _progressDate = DateTime.Today;

    private void WireTodayProgress()
    {
        VM.TodayProgressUpdated += RenderTodayProgress;
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += async (_, _) =>
        {
            if (DateTime.Today == _progressDate) return;
            _progressDate = DateTime.Today;
            await Safe(() => VM.ReloadTasksAsync());      // 「今日」の対象・件数・進捗を新しい日で数え直す
        };
        timer.Start();
    }

    /// <summary>進捗リング・文言・棒を、VM の値で描き直す。</summary>
    private void RenderTodayProgress()
    {
        if (!VM.ShowTodayProgress) return;
        _progressDate = DateTime.Today;
        var p = VM.CurrentTodayProgress;
        var accent = UiColors.ThemeBrush("AccentFillColorDefaultBrush", TodayRing.Foreground);
        var track = UiColors.ThemeBrush("ControlStrongStrokeColorDefaultBrush", TodayRing.Background);
        var primary = UiColors.ThemeBrush("TextFillColorPrimaryBrush", TodayCaption.Foreground);
        var secondary = UiColors.ThemeBrush("TextFillColorSecondaryBrush", TodayCaption.Foreground);

        TodayRing.Value = p.Ratio * 100;
        TodayRing.Foreground = accent;
        TodayRing.Background = track;
        TodayRingText.Text = p.Label;
        TodayRingText.Foreground = primary;
        TodayCaption.Text = p.Caption;
        TodayCaption.Foreground = primary;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(TodayProgressPanel, "今日の消化状況 " + p.Caption);

        var daily = VM.DailyCounts;
        var max = daily.Count == 0 ? 0 : daily.Max(d => d.Count);

        WeekBars.Children.Clear();
        for (var i = 0; i < daily.Count; i++)
        {
            var d = daily[i];
            var isToday = i == daily.Count - 1;
            var height = TodayProgressRules.BarHeight(d.Count, max, BarAreaHeight);
            // 件数を棒の上(0 件は出さない)、曜日を下に小さく出す。0 件の日は細い線にする
            var count = new TextBlock
            {
                Text = d.Count > 0 ? d.Count.ToString() : " ", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = secondary,
            };
            var bar = new Border
            {
                Height = height > 0 ? height : 2, Width = 14, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Background = d.Count > 0 ? accent : track, Opacity = d.Count > 0 ? (isToday ? 1.0 : 0.6) : 0.5,
            };
            var barArea = new Grid { Height = BarAreaHeight + 2 };
            barArea.Children.Add(bar);
            var label = new TextBlock
            {
                Text = WeekdayShort(d.Date), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = isToday ? primary : secondary,
                FontWeight = isToday ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            };
            var col = new StackPanel { Width = BarWidth, Spacing = 0 };
            col.Children.Add(count);
            col.Children.Add(barArea);
            col.Children.Add(label);
            var tip = $"{d.Date:M/d}({WeekdayShort(d.Date)}) 完了 {d.Count} 件" + (isToday ? "(今日)" : "");
            ToolTipService.SetToolTip(col, tip);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(col, tip);
            WeekBars.Children.Add(col);
        }
    }

    private static string WeekdayShort(DateTime d) => "日月火水木金土"[(int)d.DayOfWeek].ToString();
}
