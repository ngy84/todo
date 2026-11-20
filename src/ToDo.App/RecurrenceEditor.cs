using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.App;

/// <summary>繰り返し設定ダイアログ(仕様 4.4)。結果はダイアログの外で保存する。</summary>
public static class RecurrenceEditor
{
    public enum Outcome { Cancel, Save, Remove }

    public sealed record Result(Outcome Outcome, Recurrence? Rule);

    private static readonly CultureInfo Ja = new("ja-JP");

    // 月曜始まりで表示する曜日
    private static readonly DayOfWeek[] WeekOrder =
    {
        DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday,
        DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday,
    };
    private static readonly string[] WeekLabels = { "月", "火", "水", "木", "金", "土", "日" };
    private static readonly string[] DayLabelsBySunday0 = { "日", "月", "火", "水", "木", "金", "土" };
    private static readonly (int Value, string Label)[] NthOptions =
        { (1, "第1"), (2, "第2"), (3, "第3"), (4, "第4"), (-1, "最終") };

    /// <param name="current">現在の設定(なければ null)。</param>
    /// <param name="due">タスクの期限(基準日。初期値と次回のプレビューに使う)。</param>
    public static async Task<Result> ShowAsync(XamlRoot xamlRoot, Recurrence? current, DateTime due)
    {
        // ── 入力部品 ──
        var pattern = new ComboBox { ItemsSource = new[] { "毎日", "毎週", "毎月", "毎年", "平日(月〜金)" }, MinWidth = 160 };
        var interval = Number(1, 1, 999);
        var unit = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var intervalRow = Row(new TextBlock { Text = "間隔", VerticalAlignment = VerticalAlignment.Center }, interval, unit);

        // 毎週: 曜日
        var dayToggles = WeekLabels.Select(l => new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton { Content = l, MinWidth = 40 }).ToList();
        var weeklyPanel = new StackPanel { Spacing = 6 };
        weeklyPanel.Children.Add(new TextBlock { Text = "曜日(未選択なら期限と同じ曜日)" });
        var daysRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        foreach (var t in dayToggles) daysRow.Children.Add(t);
        weeklyPanel.Children.Add(daysRow);

        // 毎月: 日付 / 月末 / 第 N 曜日
        var monthMode = new RadioButtons { SelectedIndex = 0 };
        monthMode.Items.Add("日付を指定");
        monthMode.Items.Add("月末");
        monthMode.Items.Add("第 N 曜日");
        var monthDay = Number(due.Day, 1, 31);
        var monthDayRow = Row(new TextBlock { Text = "毎月", VerticalAlignment = VerticalAlignment.Center }, monthDay,
            new TextBlock { Text = "日(存在しない月は月末)", VerticalAlignment = VerticalAlignment.Center });
        var nth = new ComboBox { ItemsSource = NthOptions.Select(o => o.Label).ToList(), SelectedIndex = 0 };
        var nthWeekday = new ComboBox { ItemsSource = DayLabelsBySunday0.Select(l => l + "曜日").ToList(), SelectedIndex = (int)due.DayOfWeek };
        var nthRow = Row(nth, nthWeekday);
        var monthlyPanel = new StackPanel { Spacing = 6 };
        monthlyPanel.Children.Add(monthMode);
        monthlyPanel.Children.Add(monthDayRow);
        monthlyPanel.Children.Add(nthRow);

        // 終了条件
        var endType = new ComboBox { ItemsSource = new[] { "終了しない", "回数で終了", "終了日で終了" }, SelectedIndex = 0, MinWidth = 160 };
        var endCount = Number(10, 1, 9999);
        var endCountRow = Row(endCount, new TextBlock { Text = "回(最初の 1 回を含む)", VerticalAlignment = VerticalAlignment.Center });
        var endUntil = new CalendarDatePicker { PlaceholderText = "終了日", Date = new DateTimeOffset(due.Date.AddMonths(1), TimeZoneInfo.Local.GetUtcOffset(due.Date.AddMonths(1))) };

        // 基準
        var basis = new ComboBox
        {
            ItemsSource = new[] { "期限基準(元の期限から計算)", "完了日基準(完了した日から計算)" },
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        var preview = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
        var error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed,
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.IndianRed),
        };

        // ── 初期値 ──
        if (current != null)
        {
            pattern.SelectedIndex = (int)current.Pattern;
            interval.Value = Math.Max(1, current.Interval);
            foreach (var (day, i) in WeekOrder.Select((d, i) => (d, i)))
                dayToggles[i].IsChecked = (current.WeekdayMask & Recurrence.MaskOf(day)) != 0;
            monthMode.SelectedIndex = (int)current.MonthlyMode;
            monthDay.Value = current.MonthDay > 0 ? current.MonthDay : due.Day;
            nth.SelectedIndex = Math.Max(0, Array.FindIndex(NthOptions, o => o.Value == current.NthWeek));
            nthWeekday.SelectedIndex = (int)current.NthWeekday;
            endType.SelectedIndex = (int)current.EndType;
            endCount.Value = Math.Max(1, current.EndCount);
            if (current.EndUntil is { } u)
                endUntil.Date = new DateTimeOffset(u.Date, TimeZoneInfo.Local.GetUtcOffset(u.Date));
            basis.SelectedIndex = (int)current.Basis;
        }
        else
        {
            pattern.SelectedIndex = 0;
            // 期限から自然な既定値を作る(毎週は期限の曜日、第 N 曜日は期限が何週目か)
            dayToggles[Array.IndexOf(WeekOrder, due.DayOfWeek)].IsChecked = true;
            nth.SelectedIndex = Math.Min((due.Day - 1) / 7, 3);
        }

        Recurrence BuildRule()
        {
            var mask = 0;
            for (var i = 0; i < 7; i++)
                if (dayToggles[i].IsChecked == true) mask |= Recurrence.MaskOf(WeekOrder[i]);
            var p = (RecurrencePattern)Math.Max(0, pattern.SelectedIndex);
            if (p == RecurrencePattern.Weekly && mask == 0) mask = Recurrence.MaskOf(due.DayOfWeek);

            return new Recurrence
            {
                Pattern = p,
                Interval = ToInt(interval.Value, 1),
                WeekdayMask = p == RecurrencePattern.Weekly ? mask : 0,
                MonthlyMode = (MonthlyMode)Math.Max(0, monthMode.SelectedIndex),
                MonthDay = ToInt(monthDay.Value, due.Day),
                NthWeek = NthOptions[Math.Max(0, nth.SelectedIndex)].Value,
                NthWeekday = (DayOfWeek)Math.Max(0, nthWeekday.SelectedIndex),
                EndType = (RecurrenceEnd)Math.Max(0, endType.SelectedIndex),
                EndCount = ToInt(endCount.Value, 1),
                EndUntil = endUntil.Date?.Date,
                Basis = (RecurrenceBasis)Math.Max(0, basis.SelectedIndex),
            };
        }

        void Refresh()
        {
            var r = BuildRule();
            unit.Text = r.Pattern switch
            {
                RecurrencePattern.Daily => "日ごと",
                RecurrencePattern.Weekly => "週間ごと",
                RecurrencePattern.Monthly => "か月ごと",
                RecurrencePattern.Yearly => "年ごと",
                _ => "",
            };
            intervalRow.Visibility = r.Pattern == RecurrencePattern.Weekdays ? Visibility.Collapsed : Visibility.Visible;
            weeklyPanel.Visibility = r.Pattern == RecurrencePattern.Weekly ? Visibility.Visible : Visibility.Collapsed;
            monthlyPanel.Visibility = r.Pattern == RecurrencePattern.Monthly ? Visibility.Visible : Visibility.Collapsed;
            monthDayRow.Visibility = r.MonthlyMode == MonthlyMode.DayOfMonth ? Visibility.Visible : Visibility.Collapsed;
            nthRow.Visibility = r.MonthlyMode == MonthlyMode.NthWeekday ? Visibility.Visible : Visibility.Collapsed;
            endCountRow.Visibility = r.EndType == RecurrenceEnd.Count ? Visibility.Visible : Visibility.Collapsed;
            endUntil.Visibility = r.EndType == RecurrenceEnd.Until ? Visibility.Visible : Visibility.Collapsed;

            if (r.Validate() is { } msg)
            {
                preview.Text = msg;
                return;
            }
            var next = RecurrenceCalculator.Next(r, due);
            preview.Text = $"{RecurrenceDescriber.Describe(r)}\n期限 {due.ToString("yyyy/M/d(ddd)", Ja)} の次は {next.ToString("yyyy/M/d(ddd)", Ja)}";
        }

        pattern.SelectionChanged += (_, _) => Refresh();
        interval.ValueChanged += (_, _) => Refresh();
        foreach (var t in dayToggles) t.Click += (_, _) => Refresh();
        monthMode.SelectionChanged += (_, _) => Refresh();
        monthDay.ValueChanged += (_, _) => Refresh();
        nth.SelectionChanged += (_, _) => Refresh();
        nthWeekday.SelectionChanged += (_, _) => Refresh();
        endType.SelectionChanged += (_, _) => Refresh();
        endCount.ValueChanged += (_, _) => Refresh();
        endUntil.DateChanged += (_, _) => Refresh();
        basis.SelectionChanged += (_, _) => Refresh();

        // ── レイアウト ──
        var content = new StackPanel { Spacing = 12 };   // 幅は固定しない(最小 360 DIP のウィンドウに収める)
        content.Children.Add(new TextBlock
        {
            Text = $"基準となる期限: {due.ToString("yyyy/M/d(ddd)", Ja)}。完了すると次回のタスクが自動で作られます。",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75,
        });
        content.Children.Add(Labeled("繰り返し", pattern));
        content.Children.Add(intervalRow);
        content.Children.Add(weeklyPanel);
        content.Children.Add(monthlyPanel);
        content.Children.Add(Labeled("終了条件", endType));
        content.Children.Add(endCountRow);
        content.Children.Add(endUntil);
        content.Children.Add(Labeled("次回の期限の決め方", basis));
        content.Children.Add(preview);
        content.Children.Add(error);

        AutomationProperties.SetName(pattern, "繰り返しの種類");
        AutomationProperties.SetName(interval, "間隔");
        AutomationProperties.SetName(monthMode, "毎月の指定方法");
        AutomationProperties.SetName(monthDay, "毎月の日付");
        AutomationProperties.SetName(nth, "第何週");
        AutomationProperties.SetName(nthWeekday, "曜日");
        AutomationProperties.SetName(endType, "終了条件");
        AutomationProperties.SetName(endCount, "終了までの回数");
        AutomationProperties.SetName(endUntil, "終了日");
        AutomationProperties.SetName(basis, "次回の期限の決め方");
        for (var i = 0; i < dayToggles.Count; i++) AutomationProperties.SetName(dayToggles[i], WeekLabels[i] + "曜日");
        Refresh();

        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "繰り返しの設定",
            Content = new ScrollViewer { Content = content, MaxHeight = DialogLayout.MaxContentHeight(xamlRoot, 560), VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "保存",
            SecondaryButtonText = current != null ? "繰り返しを解除" : "",
            CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = xamlRoot,
        };
        dlg.PrimaryButtonClick += (_, args) =>
        {
            if (BuildRule().Validate() is { } msg)
            {
                args.Cancel = true;
                error.Text = msg;
                error.Visibility = Visibility.Visible;
            }
        };

        var result = await dlg.ShowAsync();
        return result switch
        {
            ContentDialogResult.Primary => new Result(Outcome.Save, BuildRule()),
            ContentDialogResult.Secondary => new Result(Outcome.Remove, null),
            _ => new Result(Outcome.Cancel, null),
        };
    }

    private static NumberBox Number(double value, double min, double max) => new()
    {
        Value = value, Minimum = min, Maximum = max, SmallChange = 1,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, MinWidth = 100,
    };

    private static int ToInt(double v, int fallback) => double.IsNaN(v) ? fallback : (int)Math.Round(v);

    private static StackPanel Row(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private static StackPanel Labeled(string label, UIElement control)
    {
        var p = new StackPanel { Spacing = 4 };
        p.Children.Add(new TextBlock { Text = label });
        p.Children.Add(control);
        return p;
    }
}
