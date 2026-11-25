using System.Diagnostics;
using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>ガントの計算(M14。D-033)。</summary>
public class GanttRulesTests
{
    private static readonly DateTime Today = new(2026, 11, 25);
    private static DateTime D(int y, int m, int d) => new(y, m, d);

    private static (DateTime? Start, DateTime? Due)[] Tasks(params (DateTime? Start, DateTime? Due)[] t) => t;

    // ───────── 段階 ─────────

    [Fact] public void DipsPerDay_Is24_8_3()
    {
        Assert.Equal(24, GanttRules.DipsPerDay(GanttScale.Day));
        Assert.Equal(8, GanttRules.DipsPerDay(GanttScale.Week));
        Assert.Equal(3, GanttRules.DipsPerDay(GanttScale.Month));
        Assert.Equal(GanttScale.Week, GanttRules.DefaultScale);
    }

    [Fact] public void ScaleLabels_AreDayWeekMonth() =>
        Assert.Equal(new[] { "日", "週", "月" }, GanttRules.Scales.Select(GanttRules.ScaleLabel).ToArray());

    // ───────── バーの種類 ─────────

    [Theory]
    [InlineData(true, true, GanttBarKind.Span)]
    [InlineData(false, true, GanttBarKind.DueOnly)]
    [InlineData(true, false, GanttBarKind.StartOnly)]
    [InlineData(false, false, GanttBarKind.None)]
    public void KindOf_FourCombinations(bool hasStart, bool hasDue, GanttBarKind expected) =>
        Assert.Equal(expected, GanttRules.KindOf(hasStart ? Today : null, hasDue ? Today : null));

    [Fact] public void Bar_Span_UsesDatesOnly()
    {
        var b = GanttRules.Bar(D(2026, 12, 1).AddHours(9), D(2026, 12, 10).AddHours(17));
        Assert.Equal(new GanttBar(GanttBarKind.Span, D(2026, 12, 1), D(2026, 12, 10)), b);
    }

    [Fact] public void Bar_DueOnly_IsOneDay() =>
        Assert.Equal(new GanttBar(GanttBarKind.DueOnly, D(2026, 12, 10), D(2026, 12, 10)), GanttRules.Bar(null, D(2026, 12, 10).AddHours(8)));

    [Fact] public void Bar_StartOnly_IsOpenEnded() =>
        Assert.Equal(new GanttBar(GanttBarKind.StartOnly, D(2026, 12, 1), null), GanttRules.Bar(D(2026, 12, 1), null));

    [Fact] public void Bar_None() =>
        Assert.Equal(new GanttBar(GanttBarKind.None, null, null), GanttRules.Bar(null, null));

    [Fact] public void CountUndated_CountsTasksWithoutAnyDate() =>
        Assert.Equal(2, GanttRules.CountUndated(Tasks((null, null), (Today, null), (null, Today), (null, null))));

    // ───────── 範囲 ─────────

    [Fact] public void Range_NoDatedTasks_IsTodayWithMargins()
    {
        var r = GanttRules.Range(Tasks((null, null)), Today);
        Assert.Equal(new GanttRange(Today.AddDays(-14), Today.AddDays(14)), r);
        Assert.Equal(29, r.Days);
    }

    [Fact] public void Range_NoTasks_IsTodayWithMargins() =>
        Assert.Equal(new GanttRange(Today.AddDays(-14), Today.AddDays(14)), GanttRules.Range(Tasks(), Today));

    [Fact] public void Range_SpansEarliestStartToLatestDue_AndTodayInside_WithMargins()
    {
        // 今日(11/25)より前に始まり、今日より後に終わる
        var r = GanttRules.Range(Tasks((D(2026, 11, 10), D(2026, 11, 20)), (D(2026, 12, 1), D(2026, 12, 20))), Today);
        Assert.Equal(new GanttRange(D(2026, 10, 27), D(2027, 1, 3)), r);       // 11/10 − 14 日 〜 12/20 + 14 日
    }

    [Fact] public void Range_TodayOutsideTheTasks_IsStillIncluded()
    {
        var r = GanttRules.Range(Tasks((D(2026, 12, 20), D(2026, 12, 25))), Today);       // すべて今日より後
        Assert.True(r.Contains(Today));
        Assert.Equal(Today.AddDays(-14), r.First);
        Assert.Equal(D(2026, 12, 25).AddDays(14), r.Last);
    }

    [Fact] public void Range_DueOnlyAndStartOnly_AreBothCounted()
    {
        var r = GanttRules.Range(Tasks((null, D(2026, 11, 1)), (D(2026, 12, 31), null)), Today);
        Assert.Equal(D(2026, 11, 1).AddDays(-14), r.First);
        Assert.Equal(D(2026, 12, 31).AddDays(14), r.Last);
    }

    [Fact] public void Range_UsesDatesOnly_IgnoringTimes()
    {
        var r = GanttRules.Range(Tasks((null, D(2026, 12, 1).AddHours(23))), Today);
        Assert.Equal(D(2026, 12, 15), r.Last);
    }

    [Fact] public void Range_Days_AndContains_Boundaries()
    {
        var r = new GanttRange(D(2026, 2, 27), D(2026, 3, 2));            // 月またぎ(2026 年は平年)
        Assert.Equal(4, r.Days);
        Assert.True(r.Contains(D(2026, 2, 27)));
        Assert.True(r.Contains(D(2026, 3, 2).AddHours(23)));
        Assert.False(r.Contains(D(2026, 3, 3)));
        Assert.Equal(1, new GanttRange(Today, Today).Days);                // 範囲が 1 日だけ
        Assert.Equal(5, new GanttRange(D(2028, 2, 27), D(2028, 3, 2)).Days);   // うるう日(2/29)を含む
    }

    // ───────── 位置 ─────────

    [Fact] public void XOf_AndDateAt_RoundTrip_AtEveryScale()
    {
        var r = new GanttRange(D(2026, 11, 1), D(2027, 1, 31));
        foreach (var s in GanttRules.Scales)
            for (var i = 0; i < r.Days; i += 7)
            {
                var date = r.First.AddDays(i);
                var x = GanttRules.XOf(r, date, s);
                Assert.Equal(date, GanttRules.DateAt(r, x, s));
                Assert.Equal(date, GanttRules.DateAt(r, x + GanttRules.DipsPerDay(s) - 0.01, s));   // その日の右端の手前も同じ日
                Assert.Equal(date.AddDays(1), GanttRules.DateAt(r, x + GanttRules.DipsPerDay(s), s));
            }
    }

    [Fact] public void XOf_FirstDayIsZero_AndTotalWidth()
    {
        var r = new GanttRange(D(2026, 11, 1), D(2026, 11, 30));
        Assert.Equal(0, GanttRules.XOf(r, D(2026, 11, 1), GanttScale.Week));
        Assert.Equal(8, GanttRules.XOf(r, D(2026, 11, 2), GanttScale.Week));
        Assert.Equal(30 * 8, GanttRules.TotalWidth(r, GanttScale.Week));
        Assert.Equal(30 * 24, GanttRules.TotalWidth(r, GanttScale.Day));
    }

    [Fact] public void DateAt_OutsideTheRange_StillMapsToADate()
    {
        var r = new GanttRange(D(2026, 11, 1), D(2026, 11, 30));
        Assert.Equal(D(2026, 10, 31), GanttRules.DateAt(r, -1, GanttScale.Week));
        Assert.Equal(D(2026, 12, 1), GanttRules.DateAt(r, 30 * 8, GanttScale.Week));
    }

    // ───────── 矩形 ─────────

    private static readonly GanttRange R = new(D(2026, 11, 1), D(2026, 12, 31));

    [Fact] public void Rect_Span_CoversStartThroughTheEndOfTheDueDay()
    {
        var rect = GanttRules.Rect(R, GanttRules.Bar(D(2026, 11, 3), D(2026, 11, 5)), GanttScale.Week)!.Value;
        Assert.Equal(2 * 8, rect.X);
        Assert.Equal(3 * 8, rect.Width);                  // 3・4・5 日の 3 日ぶん(期限の日の終わりまで)
    }

    [Fact] public void Rect_Span_StartEqualsDue_IsOneDay()
    {
        var rect = GanttRules.Rect(R, GanttRules.Bar(D(2026, 11, 3), D(2026, 11, 3)), GanttScale.Day)!.Value;
        Assert.Equal(24, rect.Width);
    }

    [Fact] public void Rect_Span_InvalidOrder_NeverHasNegativeWidth()
    {
        var rect = GanttRules.Rect(R, GanttRules.Bar(D(2026, 11, 9), D(2026, 11, 3)), GanttScale.Week)!.Value;
        Assert.True(rect.Width >= 8);
    }

    [Fact] public void Rect_DueOnly_IsACenteredMark_WithAMinimumWidth()
    {
        var day = GanttRules.Rect(R, GanttRules.Bar(null, D(2026, 11, 3)), GanttScale.Day)!.Value;
        Assert.Equal(24, day.Width);
        Assert.Equal(2 * 24, day.X);                      // 1 日幅 = その日の枠いっぱい

        var month = GanttRules.Rect(R, GanttRules.Bar(null, D(2026, 11, 3)), GanttScale.Month)!.Value;
        Assert.Equal(GanttRules.MarkMinWidth, month.Width);                       // 1 日 = 3 DIP でも ◆ が見える幅
        Assert.Equal(2 * 3 + 1.5 - GanttRules.MarkMinWidth / 2, month.X, 6);      // その日の中央に置く
    }

    [Fact] public void Rect_StartOnly_OpensToTheRight()
    {
        var week = GanttRules.Rect(R, GanttRules.Bar(D(2026, 11, 3), null), GanttScale.Week)!.Value;
        Assert.Equal(2 * 8, week.X);
        Assert.Equal(Math.Max(8 * GanttRules.OpenEndedDays, GanttRules.OpenEndedMinWidth), week.Width);
        var day = GanttRules.Rect(R, GanttRules.Bar(D(2026, 11, 3), null), GanttScale.Day)!.Value;
        Assert.Equal(24 * GanttRules.OpenEndedDays, day.Width);
    }

    [Fact] public void Rect_None_IsNull() =>
        Assert.Null(GanttRules.Rect(R, GanttRules.Bar(null, null), GanttScale.Week));

    // ───────── 範囲が長すぎるとき ─────────

    [Fact] public void FitScale_ShortRange_KeepsTheRequestedScale() =>
        Assert.Equal(GanttScale.Day, GanttRules.FitScale(new GanttRange(Today, Today.AddDays(100)), GanttScale.Day));

    [Fact] public void FitScale_LongRange_FallsToACoarserScale()
    {
        var range = new GanttRange(D(2024, 1, 1), D(2027, 12, 31));                 // 約 4 年(1461 日)
        Assert.True(GanttRules.TotalWidth(range, GanttScale.Day) > GanttRules.MaxWidth);
        Assert.Equal(GanttScale.Week, GanttRules.FitScale(range, GanttScale.Day));   // 週(8 DIP)なら 11,688 で収まる
        Assert.Equal(GanttScale.Week, GanttRules.FitScale(range, GanttScale.Week));
    }

    [Fact] public void FitScale_VeryLongRange_FallsToMonth_AndNeverGetsFinerThanRequested()
    {
        var range = new GanttRange(D(2010, 1, 1), D(2040, 12, 31));                  // 約 31 年
        Assert.Equal(GanttScale.Month, GanttRules.FitScale(range, GanttScale.Day));
        var huge = new GanttRange(D(1900, 1, 1), D(2100, 1, 1));                     // 月でも収まらない
        Assert.Equal(GanttScale.Month, GanttRules.FitScale(huge, GanttScale.Week));
        Assert.Equal(GanttScale.Month, GanttRules.FitScale(new GanttRange(Today, Today.AddDays(30)), GanttScale.Month));
    }

    // ───────── 週末・目盛り ─────────

    [Fact] public void IsWeekend_SaturdayAndSundayOnly()
    {
        Assert.True(GanttRules.IsWeekend(D(2026, 11, 28)));     // 土
        Assert.True(GanttRules.IsWeekend(D(2026, 11, 29)));     // 日
        Assert.False(GanttRules.IsWeekend(D(2026, 11, 30)));    // 月
        Assert.False(GanttRules.IsWeekend(D(2026, 11, 27)));    // 金
    }

    [Fact] public void Ticks_DayScale_HasADayTickForEveryDay_AndWeekTicksOnTheWeekStart()
    {
        var r = new GanttRange(D(2026, 11, 23), D(2026, 12, 6));                    // 月 〜 日(2 週間)
        var t = GanttRules.Ticks(r, GanttScale.Day, DayOfWeek.Monday);
        Assert.Equal(14, t.Count(x => x.Kind == GanttTickKind.Day));
        Assert.Equal(new[] { D(2026, 11, 23), D(2026, 11, 30) }, t.Where(x => x.Kind == GanttTickKind.Week).Select(x => x.Date).ToArray());
        Assert.Equal(new[] { "23", "30" }, t.Where(x => x.Kind == GanttTickKind.Week).Select(x => x.Label).ToArray());
        Assert.All(t, x => Assert.Equal((x.Date - r.First).Days * 24.0, x.X));
    }

    [Fact] public void Ticks_WeekScale_HasNoDayTicks()
    {
        var t = GanttRules.Ticks(new GanttRange(D(2026, 11, 23), D(2026, 12, 6)), GanttScale.Week, DayOfWeek.Monday);
        Assert.DoesNotContain(t, x => x.Kind == GanttTickKind.Day);
        Assert.Equal(2, t.Count(x => x.Kind == GanttTickKind.Week));
    }

    [Fact] public void Ticks_MonthScale_HasOnlyMonthTicks()
    {
        var t = GanttRules.Ticks(new GanttRange(D(2026, 11, 15), D(2027, 2, 10)), GanttScale.Month, DayOfWeek.Sunday);
        Assert.All(t, x => Assert.Equal(GanttTickKind.Month, x.Kind));
        Assert.Equal(new[] { "2026年11月", "12月", "2027年1月", "2月" }, t.Select(x => x.Label).ToArray());
        Assert.Equal(new[] { D(2026, 11, 15), D(2026, 12, 1), D(2027, 1, 1), D(2027, 2, 1) }, t.Select(x => x.Date).ToArray());
    }

    [Fact] public void Ticks_WeekStartChangesTheWeekTicks()
    {
        var r = new GanttRange(D(2026, 11, 22), D(2026, 12, 5));                    // 日 〜 土
        var sun = GanttRules.Ticks(r, GanttScale.Week, DayOfWeek.Sunday).Where(x => x.Kind == GanttTickKind.Week).Select(x => x.Date.DayOfWeek).Distinct().ToArray();
        var mon = GanttRules.Ticks(r, GanttScale.Week, DayOfWeek.Monday).Where(x => x.Kind == GanttTickKind.Week).Select(x => x.Date.DayOfWeek).Distinct().ToArray();
        Assert.Equal(new[] { DayOfWeek.Sunday }, sun);
        Assert.Equal(new[] { DayOfWeek.Monday }, mon);
    }

    [Fact] public void Ticks_RangeOfOneDay_HasAMonthTickAndTheDay()
    {
        var t = GanttRules.Ticks(new GanttRange(Today, Today), GanttScale.Day, DayOfWeek.Sunday);
        Assert.Contains(t, x => x.Kind == GanttTickKind.Month && x.Label == "2026年11月");
        Assert.Single(t, x => x.Kind == GanttTickKind.Day);
    }

    [Fact] public void Ticks_LeapDay_IsAnOrdinaryDay_AndMonthChangeFollowsIt()
    {
        var t = GanttRules.Ticks(new GanttRange(D(2028, 2, 27), D(2028, 3, 2)), GanttScale.Day, DayOfWeek.Sunday);
        Assert.Equal(new[] { "27", "28", "29", "1", "2" }, t.Where(x => x.Kind == GanttTickKind.Day).Select(x => x.Label).ToArray());
        Assert.Equal(new[] { "2028年2月", "3月" }, t.Where(x => x.Kind == GanttTickKind.Month).Select(x => x.Label).ToArray());
    }

    [Fact] public void Ticks_AreInAscendingDateOrder()
    {
        var t = GanttRules.Ticks(new GanttRange(D(2026, 10, 1), D(2027, 1, 31)), GanttScale.Day, DayOfWeek.Monday);
        for (var i = 1; i < t.Count; i++) Assert.True(t[i].Date >= t[i - 1].Date);
    }

    // ───────── 性能(5,000 件) ─────────

    [Fact] public void FiveThousandTasks_BarRectAndTicks_AreFast()
    {
        var rnd = new Random(1);
        var tasks = Enumerable.Range(0, 5000).Select(_ =>
        {
            var start = Today.AddDays(rnd.Next(-200, 200));
            return ((DateTime?)start, (DateTime?)start.AddDays(rnd.Next(0, 60)));
        }).ToArray();

        var sw = Stopwatch.StartNew();
        var range = GanttRules.Range(tasks, Today);
        var scale = GanttRules.FitScale(range, GanttScale.Day);
        var rects = tasks.Select(t => GanttRules.Rect(range, GanttRules.Bar(t.Item1, t.Item2), scale)).ToList();
        var ticks = GanttRules.Ticks(range, scale, DayOfWeek.Monday);
        sw.Stop();

        Assert.Equal(5000, rects.Count);
        Assert.All(rects, r => Assert.True(r!.Value.Width > 0));
        Assert.NotEmpty(ticks);
        Assert.True(sw.ElapsedMilliseconds < 500, $"計算に {sw.ElapsedMilliseconds} ms かかった(上限 500 ms)");
    }
}
