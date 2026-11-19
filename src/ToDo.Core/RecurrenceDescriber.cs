using ToDo.Core.Models;

namespace ToDo.Core;

/// <summary>繰り返し設定の日本語での説明(例: 「毎週 月・水」)。</summary>
public static class RecurrenceDescriber
{
    private static readonly string[] DayNames = { "日", "月", "火", "水", "木", "金", "土" };

    public static string Describe(Recurrence r)
    {
        var n = Math.Max(1, r.Interval);
        var core = r.Pattern switch
        {
            RecurrencePattern.Daily => n == 1 ? "毎日" : $"{n}日ごと",
            RecurrencePattern.Weekdays => "平日(月〜金)",
            RecurrencePattern.Weekly => DescribeWeekly(r, n),
            RecurrencePattern.Monthly => DescribeMonthly(r, n),
            RecurrencePattern.Yearly => n == 1 ? "毎年" : $"{n}年ごと",
            _ => "",
        };

        var parts = new List<string> { core };
        if (r.EndType == RecurrenceEnd.Count) parts.Add($"{r.EndCount}回まで");
        else if (r.EndType == RecurrenceEnd.Until && r.EndUntil is { } u) parts.Add($"{u:yyyy/M/d}まで");
        if (r.Basis == RecurrenceBasis.CompletionDate) parts.Add("完了日基準");
        return string.Join("・", parts);
    }

    private static string DescribeWeekly(Recurrence r, int n)
    {
        var days = new List<string>();
        // 月曜始まりで列挙する
        foreach (var d in new[] { 1, 2, 3, 4, 5, 6, 0 })
            if ((r.WeekdayMask & (1 << d)) != 0) days.Add(DayNames[d]);
        var daysText = days.Count > 0 ? " " + string.Join("・", days) : "";
        return (n == 1 ? "毎週" : $"{n}週間ごと") + daysText;
    }

    private static string DescribeMonthly(Recurrence r, int n)
    {
        var prefix = n == 1 ? "毎月" : $"{n}か月ごと";
        return r.MonthlyMode switch
        {
            MonthlyMode.LastDay => prefix + "末日",
            MonthlyMode.NthWeekday =>
                $"{prefix} {(r.NthWeek < 0 ? "最終" : $"第{r.NthWeek}")}{DayNames[(int)r.NthWeekday]}曜日",
            _ => r.MonthDay > 0 ? $"{prefix}{r.MonthDay}日" : prefix,
        };
    }
}
