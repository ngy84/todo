using ToDo.Core;

namespace ToDo.Core.Tests;

public class TodayProgressTests
{
    private static readonly DateTime Now = new(2026, 11, 24, 15, 30, 0);

    [Fact] public void Compute_CountsTotalAndDone()
    {
        var p = TodayProgressRules.Compute(new[] { true, false, true, true, false });
        Assert.Equal(5, p.Total);
        Assert.Equal(3, p.Done);
        Assert.Equal(0.6, p.Ratio, 6);
        Assert.Equal("3 / 5", p.Label);
        Assert.Equal("3 / 5 完了", p.Caption);
    }

    [Fact] public void Compute_Empty_IsZeroAndNoDivision()
    {
        var p = TodayProgressRules.Compute(Array.Empty<bool>());
        Assert.Equal(0, p.Ratio);
        Assert.Equal("今日のタスクはありません", p.Caption);
    }

    [Fact] public void Compute_AllDone_SaysSo()
    {
        var p = TodayProgressRules.Compute(new[] { true, true });
        Assert.Equal(1.0, p.Ratio);
        Assert.Contains("すべて完了", p.Caption);
    }

    [Fact] public void Ratio_IsClamped() => Assert.Equal(1.0, new TodayProgress(2, 5).Ratio);

    [Fact] public void LastDays_Returns7Days_OldestFirst_EndingToday()
    {
        var r = TodayProgressRules.LastDays(Array.Empty<DateTime>(), Now);
        Assert.Equal(7, r.Count);
        Assert.Equal(new DateTime(2026, 11, 18), r[0].Date);
        Assert.Equal(new DateTime(2026, 11, 24), r[6].Date);
        Assert.All(r, d => Assert.Equal(0, d.Count));
    }

    [Fact] public void LastDays_CountsByLocalDate_AndIgnoresOutOfRange()
    {
        var done = new[]
        {
            new DateTime(2026, 11, 24, 0, 0, 1), new DateTime(2026, 11, 24, 23, 59, 59), // 今日 2
            new DateTime(2026, 11, 23, 12, 0, 0),                                          // 昨日 1
            new DateTime(2026, 11, 18, 8, 0, 0),                                           // 6 日前(範囲の最初)1
            new DateTime(2026, 11, 17, 23, 59, 59),                                        // 7 日前: 範囲外
            new DateTime(2026, 11, 25, 0, 0, 0),                                           // 明日: 範囲外
        };
        var r = TodayProgressRules.LastDays(done, Now);
        Assert.Equal(new[] { 1, 0, 0, 0, 0, 1, 2 }, r.Select(x => x.Count).ToArray());
    }

    [Fact] public void LastDays_AcrossMonthBoundary()
    {
        var r = TodayProgressRules.LastDays(new[] { new DateTime(2026, 10, 30, 9, 0, 0) }, new DateTime(2026, 11, 2, 1, 0, 0));
        Assert.Equal(new DateTime(2026, 10, 27), r[0].Date);
        Assert.Equal(1, r[3].Count);   // 10/30
    }

    [Fact] public void LastDays_ZeroDays_IsEmpty() => Assert.Empty(TodayProgressRules.LastDays(new[] { Now }, Now, 0));

    [Theory]
    [InlineData(0, 5, 40, 0)]
    [InlineData(5, 5, 40, 40)]
    [InlineData(1, 100, 40, 3)]     // 最低の高さ
    [InlineData(2, 4, 40, 20)]
    [InlineData(3, 0, 40, 0)]
    public void BarHeight_Scales(int count, int max, double h, double expected) =>
        Assert.Equal(expected, TodayProgressRules.BarHeight(count, max, h), 6);
}
