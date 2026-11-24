using ToDo.Core;

namespace ToDo.Core.Tests;

public class HeatmapRulesTests
{
    private static readonly DateTime Today = new(2026, 11, 24);   // 火曜

    // ───────── 段階 ─────────
    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(0, 0, 0)]
    [InlineData(5, 0, 0)]       // 最大が 0 でも壊れない
    [InlineData(1, 1, 1)]
    [InlineData(1, 2, 1)]       // 最大が少ないときは件数どおり
    [InlineData(2, 2, 2)]
    [InlineData(3, 3, 3)]
    [InlineData(4, 4, 4)]
    [InlineData(1, 4, 1)]
    [InlineData(1, 5, 1)]       // 20%
    [InlineData(1, 8, 1)]       // 12.5%
    [InlineData(2, 8, 1)]       // 25% ちょうど → 1
    [InlineData(3, 8, 2)]       // 37.5%
    [InlineData(4, 8, 2)]       // 50% → 2
    [InlineData(5, 8, 3)]       // 62.5%
    [InlineData(6, 8, 3)]       // 75% → 3
    [InlineData(7, 8, 4)]
    [InlineData(8, 8, 4)]
    [InlineData(100, 100, 4)]
    [InlineData(26, 100, 2)]
    [InlineData(1, 100, 1)]     // 1 件以上は必ず 1 以上
    public void Level(int count, int max, int expected) => Assert.Equal(expected, HeatmapRules.Level(count, max));

    [Fact] public void Level_IsMonotonic_ForAnyMax()
    {
        for (var max = 1; max <= 60; max++)
        {
            var prev = 0;
            for (var c = 0; c <= max; c++)
            {
                var l = HeatmapRules.Level(c, max);
                Assert.InRange(l, 0, 4);
                Assert.True(l >= prev, $"max={max} c={c}");
                if (c > 0) Assert.True(l >= 1);
                prev = l;
            }
            Assert.Equal(Math.Min(max, 4), HeatmapRules.Level(max, max));   // 最大の日は最も濃い(最大が少ないときは件数)
        }
    }

    // ───────── 表示期間の設定 ─────────
    [Theory]
    [InlineData("1", 1)] [InlineData("2", 2)] [InlineData("3", 3)] [InlineData("6", 6)] [InlineData("12", 12)]
    [InlineData(" 6 ", 6)]
    [InlineData(null, 3)] [InlineData("", 3)] [InlineData("4", 3)] [InlineData("0", 3)] [InlineData("13", 3)]
    [InlineData("-3", 3)] [InlineData("abc", 3)] [InlineData("3.5", 3)]
    public void ParseMonths(string? s, int expected) => Assert.Equal(expected, HeatmapRules.ParseMonths(s));

    [Fact] public void SerializeMonths_RoundTrips_AndFallsBack()
    {
        foreach (var m in HeatmapRules.MonthChoices) Assert.Equal(m, HeatmapRules.ParseMonths(HeatmapRules.SerializeMonths(m)));
        Assert.Equal("3", HeatmapRules.SerializeMonths(5));
    }

    // ───────── 配置 ─────────
    [Fact] public void Layout_EveryWeekHas7Days_StartingOnTheWeekStart_ForAllSevenStarts()
    {
        foreach (var start in WeekStartRules.Choices)
        {
            var layout = HeatmapRules.Layout(Today, 3, start);
            Assert.All(layout.Weeks, w =>
            {
                Assert.Equal(7, w.Cells.Count);
                Assert.Equal(start, w.Cells[0].Date.DayOfWeek);
                for (var i = 1; i < 7; i++) Assert.Equal(w.Cells[i - 1].Date.AddDays(1), w.Cells[i].Date);
            });
            for (var i = 1; i < layout.Weeks.Count; i++)
                Assert.Equal(layout.Weeks[i - 1].Cells[0].Date.AddDays(7), layout.Weeks[i].Cells[0].Date);
        }
    }

    [Fact] public void Layout_FirstColumnContainsRangeStart_LastColumnContainsFourWeeksAhead()
    {
        var layout = HeatmapRules.Layout(Today, 3, DayOfWeek.Sunday);
        Assert.Equal(new DateTime(2026, 8, 24), layout.RangeStart);
        var first = layout.Weeks[0].Cells;
        Assert.Contains(first, c => c.Date == layout.RangeStart && c.InRange);
        Assert.Equal(new DateTime(2026, 8, 23), first[0].Date);      // 日曜始まり
        Assert.False(first[0].InRange);                                // 期間より前のマス
        var last = layout.Weeks[^1].Cells;
        Assert.Contains(last, c => c.Date == Today.AddDays(28));
    }

    [Fact] public void Layout_TodayColumn_HasTodayCell_AndFutureFlags()
    {
        var layout = HeatmapRules.Layout(Today, 3, DayOfWeek.Monday);
        var cells = layout.Weeks[layout.TodayColumn].Cells;
        Assert.Single(cells, c => c.IsToday);
        Assert.Equal(Today, cells.Single(c => c.IsToday).Date);
        Assert.All(cells, c => Assert.Equal(c.Date > Today, c.IsFuture));
        Assert.Equal(layout.TodayColumn + 4, layout.Weeks.Count - 1);   // 今日の週から 4 週先まで
    }

    [Fact] public void Layout_MonthLabels_AtTheWeekContainingTheFirst()
    {
        var layout = HeatmapRules.Layout(Today, 3, DayOfWeek.Sunday);
        var labels = layout.Weeks.Where(w => w.MonthLabel != null).Select(w => w.MonthLabel!.Value).ToList();
        Assert.Equal(new[] { 9, 10, 11, 12 }, labels);   // 8/24 以降の 1 日: 9/1, 10/1, 11/1、先の予定に 12/1
        var nov = layout.Weeks.Single(w => w.MonthLabel == 11);
        Assert.Contains(nov.Cells, c => c.Date == new DateTime(2026, 11, 1));
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(6)] [InlineData(12)]
    public void Layout_WeekCount_IsAboutMonthsTimes4_3_PlusFuture(int months)
    {
        var layout = HeatmapRules.Layout(Today, months, DayOfWeek.Sunday);
        var expected = months * 4.35 + 1 + HeatmapRules.FutureWeeks;
        Assert.InRange(layout.Weeks.Count, (int)expected - 1, (int)expected + 2);
    }

    [Fact] public void Layout_AcrossYearBoundary()
    {
        var layout = HeatmapRules.Layout(new DateTime(2027, 1, 5), 2, DayOfWeek.Monday);
        Assert.Equal(new DateTime(2026, 11, 5), layout.RangeStart);
        Assert.Contains(layout.Weeks, w => w.MonthLabel == 1);
        Assert.Contains(layout.Weeks, w => w.MonthLabel == 12);
    }

    [Fact] public void Layout_MonthEndIsClamped()
    {
        var layout = HeatmapRules.Layout(new DateTime(2026, 5, 31), 3, DayOfWeek.Sunday);
        Assert.Equal(new DateTime(2026, 2, 28), layout.RangeStart);   // 3 か月前の 5/31 → 2/28
    }

    // ───────── 件数 ─────────
    [Fact] public void CountByDay_CountsPerLocalDate_AndIgnoresOutside()
    {
        var days = new[]
        {
            new DateTime(2026, 11, 24, 0, 0, 1), new DateTime(2026, 11, 24, 23, 59, 59),
            new DateTime(2026, 11, 20), new DateTime(2026, 11, 1), new DateTime(2026, 12, 1),
        };
        var m = HeatmapRules.CountByDay(days, new DateTime(2026, 11, 10), new DateTime(2026, 11, 30));
        Assert.Equal(2, m[new DateTime(2026, 11, 24)]);
        Assert.Equal(1, m[new DateTime(2026, 11, 20)]);
        Assert.Equal(2, m.Count);
    }

    [Fact] public void CountPlanned_UnionOfDueAndTodayOn_SameTaskOncePerDay()
    {
        var d = new DateTime(2026, 11, 24);
        var tasks = new (DateTime?, DateTime?)[]
        {
            (d.AddHours(9), null),            // 期限のみ(時刻つき)
            (null, d),                        // 今日のタスクのみ
            (d, d),                           // 期限 = 設定日: 1 件
            (d.AddDays(3), d),                // 期限は 3 日後、設定日は今日: それぞれの日に 1 件
            (null, null),                     // どちらも無い: 数えない
            (d.AddDays(-30), null),           // 範囲外
        };
        var m = HeatmapRules.CountPlanned(tasks, d.AddDays(-7), d.AddDays(7));
        Assert.Equal(4, m[d]);                // 期限のみ + 設定日のみ + (期限=設定日) + (期限3日後・設定日今日)
        Assert.Equal(1, m[d.AddDays(3)]);
        Assert.Equal(2, m.Count);
    }

    [Fact] public void Max_OnlyLooksInsideTheRange()
    {
        var m = new Dictionary<DateTime, int> { [new DateTime(2026, 11, 1)] = 9, [new DateTime(2026, 11, 20)] = 3, [new DateTime(2026, 11, 22)] = 5 };
        Assert.Equal(5, HeatmapRules.Max(m, new DateTime(2026, 11, 10), new DateTime(2026, 11, 30)));
        Assert.Equal(0, HeatmapRules.Max(new Dictionary<DateTime, int>(), Today, Today));
    }

    // ───────── 色 ─────────
    private static double Luminance(string hex)
    {
        var rgb = Convert.ToInt32(hex.TrimStart('#'), 16);
        double Ch(int v) { var c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
        return 0.2126 * Ch((rgb >> 16) & 255) + 0.7152 * Ch((rgb >> 8) & 255) + 0.0722 * Ch(rgb & 255);
    }

    private static double Contrast(string a, string b)
    {
        var (l1, l2) = (Luminance(a), Luminance(b));
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    [Theory]
    [InlineData(HeatmapKind.Completed, false)] [InlineData(HeatmapKind.Completed, true)]
    [InlineData(HeatmapKind.Planned, false)] [InlineData(HeatmapKind.Planned, true)]
    public void Palette_AdjacentLevelsAreDistinguishable_AndMonotonic(HeatmapKind kind, bool dark)
    {
        for (var l = 1; l <= 4; l++)
        {
            var a = HeatmapPalette.Color(kind, dark, l - 1);
            var b = HeatmapPalette.Color(kind, dark, l);
            Assert.True(Contrast(a, b) >= 1.2, $"{kind} dark={dark} {l - 1}→{l}: {Contrast(a, b):F2}");
            // 濃くなる向き: ライトは暗く、ダークは明るく
            Assert.True(dark ? Luminance(b) > Luminance(a) : Luminance(b) < Luminance(a));
        }
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void Palette_CompletedAndPlanned_AreDifferentHues_AtEveryLevel(bool dark)
    {
        for (var l = 1; l <= 4; l++)
        {
            var g = Convert.ToInt32(HeatmapPalette.Color(HeatmapKind.Completed, dark, l).TrimStart('#'), 16);
            var b = Convert.ToInt32(HeatmapPalette.Color(HeatmapKind.Planned, dark, l).TrimStart('#'), 16);
            // 緑系は G が最大、青系は B が最大
            Assert.True(((g >> 8) & 255) > (g & 255) && ((g >> 8) & 255) >= ((g >> 16) & 255));
            Assert.True((b & 255) > ((b >> 8) & 255) && (b & 255) > ((b >> 16) & 255));
        }
    }

    [Fact] public void Palette_ClampsLevel_AndZeroIsNeutralForBothKinds()
    {
        Assert.Equal(HeatmapPalette.Color(HeatmapKind.Completed, false, 4), HeatmapPalette.Color(HeatmapKind.Completed, false, 9));
        Assert.Equal(HeatmapPalette.Color(HeatmapKind.Completed, false, 0), HeatmapPalette.Color(HeatmapKind.Completed, false, -3));
        Assert.Equal(HeatmapPalette.Color(HeatmapKind.Completed, true, 0), HeatmapPalette.Color(HeatmapKind.Planned, true, 0));
    }
}
