using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>開始日と期限の整合(M14 G1。D-033)。</summary>
public class TaskDateRulesTests
{
    private static readonly DateTime D10 = new(2026, 12, 10);
    private static readonly DateTime D15 = new(2026, 12, 15);

    [Fact] public void StartBeforeDue_IsUnchanged()
    {
        var r = TaskDateRules.Normalize(D10, D15, DateEdited.Start);
        Assert.Equal((D10, D15, DateAdjustment.None), r);
    }

    [Fact] public void StartSameDayAsDue_IsAllowed()
    {
        var r = TaskDateRules.Normalize(D10, D10.AddHours(17), DateEdited.Start);
        Assert.Equal(DateAdjustment.None, r.Adjusted);
        Assert.Equal(D10.AddHours(17), r.Due);
    }

    [Fact] public void EditedStart_AfterDue_MovesDueToStartDay_KeepingTheTime()
    {
        var r = TaskDateRules.Normalize(D15, D10.AddHours(17), DateEdited.Start);
        Assert.Equal(DateAdjustment.DueAlignedToStart, r.Adjusted);
        Assert.Equal(D15, r.Start);
        Assert.Equal(D15.AddHours(17), r.Due);      // 時刻つきの期限は、日だけ動かす
    }

    [Fact] public void EditedStart_AfterDateOnlyDue_MovesDueToStartDay()
    {
        var r = TaskDateRules.Normalize(D15, D10, DateEdited.Start);
        Assert.Equal((D15, D15, DateAdjustment.DueAlignedToStart), r);
    }

    [Fact] public void EditedDue_BeforeStart_MovesStartToDueDay()
    {
        var r = TaskDateRules.Normalize(D15, D10.AddHours(9), DateEdited.Due);
        Assert.Equal(DateAdjustment.StartAlignedToDue, r.Adjusted);
        Assert.Equal(D10, r.Start);                 // 開始日は日付だけ
        Assert.Equal(D10.AddHours(9), r.Due);       // 編集した期限はそのまま
    }

    [Fact] public void StartIsDateOnly_TimeIsDropped()
    {
        var r = TaskDateRules.Normalize(D10.AddHours(14), D15, DateEdited.Start);
        Assert.Equal(D10, r.Start);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void NullEitherSide_NeverAdjusts(bool hasStart, bool hasDue)
    {
        var r = TaskDateRules.Normalize(hasStart ? D15 : null, hasDue ? D10 : null, DateEdited.Start);
        Assert.Equal(DateAdjustment.None, r.Adjusted);
        Assert.Equal(hasDue ? D10 : null, r.Due);
    }

    [Fact] public void Notice_IsEmptyOnlyWhenNothingMoved()
    {
        Assert.Equal("", TaskDateRules.Notice(DateAdjustment.None));
        Assert.Contains("開始日", TaskDateRules.Notice(DateAdjustment.StartAlignedToDue));
        Assert.Contains("期限", TaskDateRules.Notice(DateAdjustment.DueAlignedToStart));
    }

    [Fact] public void ShiftStart_MovesByTheSameDaysAsTheDue()
    {
        Assert.Equal(new DateTime(2026, 12, 8), TaskDateRules.ShiftStart(D10.AddHours(5), D15, new DateTime(2026, 12, 13, 9, 0, 0)));
        Assert.Null(TaskDateRules.ShiftStart(null, D15, D15.AddDays(7)));
    }
}

/// <summary>開始日が今日より後のタスクは「今日」に含めない(D-033)。</summary>
public class TodayRulesStartDateTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 15, 30, 0);
    private static readonly DateTime Today = new(2026, 11, 25);
    private static readonly DateTime Tomorrow = new(2026, 11, 26);
    private static readonly DateTime Yesterday = new(2026, 11, 24);

    [Fact] public void IsStarted_NoStart_Today_Past_AreStarted_FutureIsNot()
    {
        Assert.True(TodayRules.IsStarted(null, Now));
        Assert.True(TodayRules.IsStarted(Today, Now));
        Assert.True(TodayRules.IsStarted(Yesterday, Now));
        Assert.False(TodayRules.IsStarted(Tomorrow, Now));
    }

    [Fact] public void FutureStart_ExcludesATaskDueToday() =>
        Assert.False(TodayRules.IsInToday(Today.AddHours(17), null, false, null, Now, startDate: Tomorrow));

    [Fact] public void FutureStart_ExcludesAMarkedTask() =>
        Assert.False(TodayRules.IsInToday(null, Yesterday, false, null, Now, startDate: Tomorrow));

    [Fact] public void StartToday_IsStillIncluded() =>
        Assert.True(TodayRules.IsInToday(Today.AddHours(17), null, false, null, Now, startDate: Today));

    [Fact] public void PastStart_IsIncluded() =>
        Assert.True(TodayRules.IsInToday(null, Today, false, null, Now, startDate: Yesterday));

    [Fact] public void NoStart_BehavesAsBefore() =>
        Assert.True(TodayRules.IsInToday(Today, null, false, null, Now, startDate: null));
}

/// <summary>開始前の印と、「今日」に出ない理由の注記(v0.18.1)。</summary>
public class StartMarkTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 15, 30, 0);

    [Fact] public void FutureStart_SameYear_ShowsMonthDayAndWeekday() =>
        Assert.Equal("▶ 12/1(火) から", TaskDateRules.StartMark(new DateTime(2026, 12, 1), Now));

    [Fact] public void FutureStart_OtherYear_ShowsTheYear() =>
        Assert.Equal("▶ 2027/1/4(月) から", TaskDateRules.StartMark(new DateTime(2027, 1, 4), Now));

    [Fact] public void TomorrowIsFuture_TodayAndPastAndNullAreEmpty()
    {
        Assert.Equal("▶ 11/26(木) から", TaskDateRules.StartMark(new DateTime(2026, 11, 26), Now));
        Assert.Equal("", TaskDateRules.StartMark(new DateTime(2026, 11, 25, 23, 0, 0), Now));
        Assert.Equal("", TaskDateRules.StartMark(new DateTime(2026, 11, 1), Now));
        Assert.Equal("", TaskDateRules.StartMark(null, Now));
    }

    [Fact] public void TodayNote_OnlyForAFutureStart()
    {
        Assert.Equal("開始日(12/1(火))になるまで「今日」には表示されません。", TaskDateRules.TodayNote(new DateTime(2026, 12, 1), Now));
        Assert.Equal("", TaskDateRules.TodayNote(new DateTime(2026, 11, 25), Now));
        Assert.Equal("", TaskDateRules.TodayNote(null, Now));
    }

    [Fact] public void MarkAndNote_AgreeWithTodayRulesIsStarted()
    {
        foreach (var d in new DateTime?[] { null, new DateTime(2026, 11, 24), new DateTime(2026, 11, 25), new DateTime(2026, 11, 26) })
            Assert.Equal(!TodayRules.IsStarted(d, Now), TaskDateRules.StartMark(d, Now).Length > 0);
    }
}
