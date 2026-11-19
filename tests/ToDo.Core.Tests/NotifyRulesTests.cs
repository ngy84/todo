using ToDo.Core;

namespace ToDo.Core.Tests;

public class NotifyRulesTests
{
    // 2026-06-15(月) 12:34:56
    private static readonly DateTime Now = new(2026, 6, 15, 12, 34, 56);

    [Fact]
    public void Quick_OneHourLater_TruncatesSeconds() =>
        Assert.Equal(new DateTime(2026, 6, 15, 13, 34, 0), NotifyRules.Quick(QuickNotify.OneHourLater, Now, null, false));

    [Fact]
    public void Quick_ThisEvening_IsTodayAt18_WhenStillAhead() =>
        Assert.Equal(new DateTime(2026, 6, 15, 18, 0, 0), NotifyRules.Quick(QuickNotify.ThisEvening, Now, null, false));

    [Fact]
    public void Quick_ThisEvening_RollsToTomorrow_WhenAlreadyPast() =>
        Assert.Equal(new DateTime(2026, 6, 16, 18, 0, 0),
            NotifyRules.Quick(QuickNotify.ThisEvening, new DateTime(2026, 6, 15, 19, 0, 0), null, false));

    [Fact]
    public void Quick_TomorrowMorning_IsNextDayAt9() =>
        Assert.Equal(new DateTime(2026, 6, 16, 9, 0, 0), NotifyRules.Quick(QuickNotify.TomorrowMorning, Now, null, false));

    [Theory]
    [InlineData(QuickNotify.TenMinutesBeforeDue)]
    [InlineData(QuickNotify.OneHourBeforeDue)]
    [InlineData(QuickNotify.DayBeforeDue)]
    public void Quick_BeforeDue_RequiresDueDate(QuickNotify kind) =>
        Assert.Null(NotifyRules.Quick(kind, Now, null, false));

    [Fact]
    public void Quick_BeforeDue_WithTime()
    {
        var due = new DateTime(2026, 6, 20, 15, 0, 0);
        Assert.Equal(new DateTime(2026, 6, 20, 14, 50, 0), NotifyRules.Quick(QuickNotify.TenMinutesBeforeDue, Now, due, true));
        Assert.Equal(new DateTime(2026, 6, 20, 14, 0, 0), NotifyRules.Quick(QuickNotify.OneHourBeforeDue, Now, due, true));
        Assert.Equal(new DateTime(2026, 6, 19, 9, 0, 0), NotifyRules.Quick(QuickNotify.DayBeforeDue, Now, due, true));
    }

    [Fact]
    public void Quick_BeforeDue_DateOnly_TreatsDueAs9AM()
    {
        var due = new DateTime(2026, 6, 20);
        Assert.Equal(new DateTime(2026, 6, 20, 8, 50, 0), NotifyRules.Quick(QuickNotify.TenMinutesBeforeDue, Now, due, false));
        Assert.Equal(new DateTime(2026, 6, 20, 8, 0, 0), NotifyRules.Quick(QuickNotify.OneHourBeforeDue, Now, due, false));
    }

    [Fact]
    public void Snooze_Options()
    {
        Assert.Equal(new DateTime(2026, 6, 15, 12, 44, 0), NotifyRules.SnoozeUntil(SnoozeOption.TenMinutes, Now));
        Assert.Equal(new DateTime(2026, 6, 15, 13, 34, 0), NotifyRules.SnoozeUntil(SnoozeOption.OneHour, Now));
        Assert.Equal(new DateTime(2026, 6, 16, 9, 0, 0), NotifyRules.SnoozeUntil(SnoozeOption.Tomorrow, Now));
    }

    [Fact]
    public void Snooze_TomorrowAcrossMonthEnd() =>
        Assert.Equal(new DateTime(2026, 7, 1, 9, 0, 0),
            NotifyRules.SnoozeUntil(SnoozeOption.Tomorrow, new DateTime(2026, 6, 30, 23, 59, 0)));

    [Fact]
    public void ShiftWithDue_KeepsTheOffsetFromDue()
    {
        var oldDue = new DateTime(2026, 6, 15, 10, 0, 0);
        var notify = new DateTime(2026, 6, 15, 9, 30, 0);          // 期限の 30 分前
        var newDue = new DateTime(2026, 6, 16, 10, 0, 0);
        Assert.Equal(new DateTime(2026, 6, 16, 9, 30, 0), NotifyRules.ShiftWithDue(notify, oldDue, newDue));
    }

    [Fact]
    public void ShiftWithDue_DayBefore_Works()
    {
        var oldDue = new DateTime(2026, 6, 15);                     // 日付のみ(00:00)
        var notify = new DateTime(2026, 6, 14, 9, 0, 0);            // 前日 9:00
        Assert.Equal(new DateTime(2026, 6, 21, 9, 0, 0), NotifyRules.ShiftWithDue(notify, oldDue, new DateTime(2026, 6, 22)));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, false)]
    [InlineData(4, true)]
    [InlineData(50, true)]
    public void Planner_SummarizesWhenMoreThanThree(int count, bool expected) =>
        Assert.Equal(expected, NotificationPlanner.ShouldSummarize(count));
}
