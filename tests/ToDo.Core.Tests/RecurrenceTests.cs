using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Core.Tests;

public class RecurrenceCalculatorTests
{
    // 2026-06-15 は月曜日
    private static readonly DateTime Mon = new(2026, 6, 15);

    private static DateTime D(int y, int m, int d) => new(y, m, d);

    private static int Mask(params DayOfWeek[] days) => days.Aggregate(0, (a, d) => a | Recurrence.MaskOf(d));

    [Fact]
    public void Sanity_BaseDateIsMonday() => Assert.Equal(DayOfWeek.Monday, Mon.DayOfWeek);

    // ───────── 毎日 / 平日 ─────────

    [Theory]
    [InlineData(1, 2026, 6, 16)]
    [InlineData(3, 2026, 6, 18)]
    [InlineData(30, 2026, 7, 15)]
    public void Daily_AddsInterval(int n, int y, int m, int d) =>
        Assert.Equal(D(y, m, d), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Daily, Interval = n }, Mon));

    [Fact]
    public void Daily_IgnoresTimeOfDayInBase() =>
        Assert.Equal(D(2026, 6, 16), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Daily }, Mon.AddHours(18)));

    [Theory]
    [InlineData(2026, 6, 15, 2026, 6, 16)]   // 月 → 火
    [InlineData(2026, 6, 19, 2026, 6, 22)]   // 金 → 月
    [InlineData(2026, 6, 20, 2026, 6, 22)]   // 土 → 月
    [InlineData(2026, 6, 21, 2026, 6, 22)]   // 日 → 月
    public void Weekdays_SkipsWeekend(int y, int m, int d, int ey, int em, int ed) =>
        Assert.Equal(D(ey, em, ed), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Weekdays }, D(y, m, d)));

    // ───────── 毎週 ─────────

    [Fact]
    public void Weekly_NoWeekdaySelected_UsesBaseWeekday() =>
        Assert.Equal(D(2026, 6, 25), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Weekly }, D(2026, 6, 18)));

    [Fact]
    public void Weekly_MultipleDays_MovesThroughTheWeekThenNextWeek()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Weekly, WeekdayMask = Mask(DayOfWeek.Monday, DayOfWeek.Wednesday) };
        Assert.Equal(D(2026, 6, 17), RecurrenceCalculator.Next(r, Mon));            // 月 → 水
        Assert.Equal(D(2026, 6, 22), RecurrenceCalculator.Next(r, D(2026, 6, 17))); // 水 → 翌週月
        Assert.Equal(D(2026, 6, 17), RecurrenceCalculator.Next(r, D(2026, 6, 16))); // 非対象の火 → 水
    }

    [Fact]
    public void Weekly_EveryTwoWeeks_SkipsAWeek()
    {
        var r = new Recurrence
        {
            Pattern = RecurrencePattern.Weekly, Interval = 2,
            WeekdayMask = Mask(DayOfWeek.Monday, DayOfWeek.Wednesday),
        };
        Assert.Equal(D(2026, 6, 17), RecurrenceCalculator.Next(r, Mon));            // 同じ週の水
        Assert.Equal(D(2026, 6, 29), RecurrenceCalculator.Next(r, D(2026, 6, 17))); // 2 週後の月
    }

    [Fact]
    public void Weekly_SundayIsTheLastDayOfTheWeek()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Weekly, WeekdayMask = Mask(DayOfWeek.Sunday) };
        Assert.Equal(D(2026, 6, 21), RecurrenceCalculator.Next(r, Mon));            // 同じ週(月曜始まり)の日曜
        Assert.Equal(D(2026, 6, 28), RecurrenceCalculator.Next(r, D(2026, 6, 21)));
    }

    // ───────── 毎月 ─────────

    [Theory]
    [InlineData(2026, 6, 15, 15, 2026, 7, 15)]   // 次の月の同じ日
    [InlineData(2026, 6, 10, 15, 2026, 6, 15)]   // 基準日が対象日より前なら同じ月
    [InlineData(2026, 1, 31, 31, 2026, 2, 28)]   // 存在しない日は月末に補正
    [InlineData(2028, 1, 31, 31, 2028, 2, 29)]   // うるう年
    [InlineData(2026, 2, 28, 31, 2026, 3, 31)]   // 補正後の日付から次は元の日に戻る
    public void Monthly_DayOfMonth(int y, int m, int d, int day, int ey, int em, int ed)
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Monthly, MonthDay = day };
        Assert.Equal(D(ey, em, ed), RecurrenceCalculator.Next(r, D(y, m, d)));
    }

    [Fact]
    public void Monthly_DayOfMonthUnset_UsesBaseDay() =>
        Assert.Equal(D(2026, 7, 15), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Monthly }, Mon));

    [Fact]
    public void Monthly_EveryThreeMonths() =>
        Assert.Equal(D(2026, 9, 15),
            RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Monthly, Interval = 3, MonthDay = 15 }, Mon));

    [Theory]
    [InlineData(2026, 6, 30, 2026, 7, 31)]
    [InlineData(2026, 6, 15, 2026, 6, 30)]
    [InlineData(2026, 1, 31, 2026, 2, 28)]
    [InlineData(2028, 1, 31, 2028, 2, 29)]
    public void Monthly_LastDay(int y, int m, int d, int ey, int em, int ed) =>
        Assert.Equal(D(ey, em, ed),
            RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.LastDay }, D(y, m, d)));

    [Fact]
    public void Monthly_NthWeekday_SecondTuesday()
    {
        var r = new Recurrence
        {
            Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.NthWeekday,
            NthWeek = 2, NthWeekday = DayOfWeek.Tuesday,
        };
        Assert.Equal(D(2026, 6, 9), RecurrenceCalculator.Next(r, D(2026, 6, 1)));
        Assert.Equal(D(2026, 7, 14), RecurrenceCalculator.Next(r, D(2026, 6, 9)));
    }

    [Fact]
    public void Monthly_NthWeekday_LastFriday()
    {
        var r = new Recurrence
        {
            Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.NthWeekday,
            NthWeek = -1, NthWeekday = DayOfWeek.Friday,
        };
        Assert.Equal(D(2026, 6, 26), RecurrenceCalculator.Next(r, Mon));
        Assert.Equal(D(2026, 7, 31), RecurrenceCalculator.Next(r, D(2026, 6, 26)));   // 7 月は金曜が 5 回
    }

    [Theory]
    [InlineData(2026, 6, 1, 1, DayOfWeek.Monday, 2026, 6, 1)]    // 月初が該当曜日
    [InlineData(2026, 6, 1, 4, DayOfWeek.Monday, 2026, 6, 22)]
    [InlineData(2026, 6, 1, 1, DayOfWeek.Sunday, 2026, 6, 7)]
    public void NthWeekdayOfMonth_Computation(int y, int m, int d, int nth, DayOfWeek wd, int ey, int em, int ed) =>
        Assert.Equal(D(ey, em, ed), RecurrenceCalculator.NthWeekdayOfMonth(D(y, m, d), nth, wd));

    // ───────── 毎年 ─────────

    [Fact]
    public void Yearly_SameMonthAndDay() =>
        Assert.Equal(D(2027, 6, 15), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Yearly }, Mon));

    [Fact]
    public void Yearly_Interval() =>
        Assert.Equal(D(2028, 6, 15), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Yearly, Interval = 2 }, Mon));

    [Fact]
    public void Yearly_Feb29_FallsBackToFeb28InCommonYear() =>
        Assert.Equal(D(2029, 2, 28), RecurrenceCalculator.Next(new Recurrence { Pattern = RecurrencePattern.Yearly }, D(2028, 2, 29)));

    // ───────── 完了時の次回期限 ─────────

    [Fact]
    public void Completion_DueBasis_CompletedEarly_UsesNextAfterDue()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Daily };
        Assert.Equal(D(2026, 6, 21), RecurrenceCalculator.NextForCompletion(r, D(2026, 6, 20), D(2026, 6, 15)));
    }

    [Fact]
    public void Completion_DueBasis_CompletedLate_CatchesUpToCompletionDate()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Daily };
        // 6/1 期限を 6/15 に完了 → 過去の期限は作らず、完了日以降の最初の該当日(6/15)
        Assert.Equal(D(2026, 6, 15), RecurrenceCalculator.NextForCompletion(r, D(2026, 6, 1), D(2026, 6, 15)));
    }

    [Fact]
    public void Completion_DueBasis_Weekly_CatchesUpOnTheSameWeekday()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Weekly, WeekdayMask = Mask(DayOfWeek.Monday) };
        Assert.Equal(D(2026, 6, 15), RecurrenceCalculator.NextForCompletion(r, D(2026, 6, 1), D(2026, 6, 15)));
        Assert.Equal(D(2026, 6, 22), RecurrenceCalculator.NextForCompletion(r, D(2026, 6, 1), D(2026, 6, 16)));
    }

    [Fact]
    public void Completion_CompletionBasis_CountsFromCompletionDate()
    {
        var r = new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 7, Basis = RecurrenceBasis.CompletionDate };
        Assert.Equal(D(2026, 6, 22), RecurrenceCalculator.NextForCompletion(r, D(2026, 6, 1), D(2026, 6, 15)));
    }

    // ───────── 終了条件 ─────────

    [Fact]
    public void IsFinished_ByCount()
    {
        var r = new Recurrence { EndType = RecurrenceEnd.Count, EndCount = 3 };
        Assert.False(RecurrenceCalculator.IsFinished(r, 3, Mon));   // 3 回目まで生成する
        Assert.True(RecurrenceCalculator.IsFinished(r, 4, Mon));
    }

    [Fact]
    public void IsFinished_ByUntil_IncludesTheEndDate()
    {
        var r = new Recurrence { EndType = RecurrenceEnd.Until, EndUntil = D(2026, 6, 30) };
        Assert.False(RecurrenceCalculator.IsFinished(r, 2, D(2026, 6, 30)));
        Assert.True(RecurrenceCalculator.IsFinished(r, 2, D(2026, 7, 1)));
    }

    [Fact]
    public void IsFinished_NoEnd_IsNeverFinished() =>
        Assert.False(RecurrenceCalculator.IsFinished(new Recurrence(), 9999, D(2099, 1, 1)));

    // ───────── 検証・説明・複製 ─────────

    [Fact]
    public void Validate_RejectsBadInput()
    {
        Assert.Null(new Recurrence().Validate());
        Assert.NotNull(new Recurrence { Interval = 0 }.Validate());
        Assert.Null(new Recurrence { Pattern = RecurrencePattern.Weekdays, Interval = 0 }.Validate());
        Assert.NotNull(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthDay = 32 }.Validate());
        Assert.NotNull(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.NthWeekday, NthWeek = 5 }.Validate());
        Assert.NotNull(new Recurrence { EndType = RecurrenceEnd.Count, EndCount = 0 }.Validate());
        Assert.NotNull(new Recurrence { EndType = RecurrenceEnd.Until }.Validate());
    }

    [Fact]
    public void Describe_ReadsNaturally()
    {
        Assert.Equal("毎日", RecurrenceDescriber.Describe(new Recurrence()));
        Assert.Equal("3日ごと", RecurrenceDescriber.Describe(new Recurrence { Interval = 3 }));
        Assert.Equal("平日(月〜金)", RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Weekdays }));
        Assert.Equal("毎週 月・水",
            RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Weekly, WeekdayMask = Mask(DayOfWeek.Wednesday, DayOfWeek.Monday) }));
        Assert.Equal("2週間ごと 日",
            RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Weekly, Interval = 2, WeekdayMask = Mask(DayOfWeek.Sunday) }));
        Assert.Equal("毎月15日", RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthDay = 15 }));
        Assert.Equal("毎月末日", RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.LastDay }));
        Assert.Equal("毎月 第2火曜日",
            RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.NthWeekday, NthWeek = 2, NthWeekday = DayOfWeek.Tuesday }));
        Assert.Equal("毎月 最終金曜日",
            RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Monthly, MonthlyMode = MonthlyMode.NthWeekday, NthWeek = -1, NthWeekday = DayOfWeek.Friday }));
        Assert.Equal("3か月ごと", RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Monthly, Interval = 3 }));
        Assert.Equal("毎年", RecurrenceDescriber.Describe(new Recurrence { Pattern = RecurrencePattern.Yearly }));
        Assert.Equal("毎日・10回まで・完了日基準",
            RecurrenceDescriber.Describe(new Recurrence { EndType = RecurrenceEnd.Count, EndCount = 10, Basis = RecurrenceBasis.CompletionDate }));
        Assert.Equal("毎日・2026/12/31まで",
            RecurrenceDescriber.Describe(new Recurrence { EndType = RecurrenceEnd.Until, EndUntil = D(2026, 12, 31) }));
    }

    [Fact]
    public void CloneWithIndex_CopiesRuleButNotIdentity()
    {
        var r = new Recurrence
        {
            Pattern = RecurrencePattern.Weekly, Interval = 2, WeekdayMask = Mask(DayOfWeek.Friday),
            EndType = RecurrenceEnd.Count, EndCount = 5, Basis = RecurrenceBasis.CompletionDate, TaskId = Guid.NewGuid(), Index = 2,
        };
        var c = r.CloneWithIndex(3);
        Assert.NotEqual(r.Id, c.Id);
        Assert.Equal(Guid.Empty, c.TaskId);
        Assert.Equal(3, c.Index);
        Assert.Equal(r.Pattern, c.Pattern);
        Assert.Equal(r.WeekdayMask, c.WeekdayMask);
        Assert.Equal(r.EndCount, c.EndCount);
        Assert.Equal(r.Basis, c.Basis);
    }
}
