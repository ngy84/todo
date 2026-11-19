using ToDo.Core;

namespace ToDo.Core.Tests;

public class TodayRulesTests
{
    private static readonly DateTime Now = new(2026, 11, 19, 15, 30, 0);
    private static readonly DateTime Today = new(2026, 11, 19);
    private static readonly DateTime Yesterday = new(2026, 11, 18);
    private static readonly DateTime Tomorrow = new(2026, 11, 20);

    [Fact] public void SetValue_IsMidnightOfToday() => Assert.Equal(Today, TodayRules.SetValue(Now));

    [Fact] public void DueToday_IsIncluded_EvenWhenDone() =>
        Assert.True(TodayRules.IsInToday(Today.AddHours(9), null, true, null, Now));

    [Fact] public void NoDueNoMark_IsNotIncluded() =>
        Assert.False(TodayRules.IsInToday(null, null, false, null, Now));

    [Fact] public void OverdueAlone_IsNotIncluded() =>
        Assert.False(TodayRules.IsInToday(Yesterday, null, false, null, Now));

    [Fact] public void FutureDueAlone_IsNotIncluded() =>
        Assert.False(TodayRules.IsInToday(Tomorrow, null, false, null, Now));

    [Fact] public void Marked_WithoutDue_IsIncluded() =>
        Assert.True(TodayRules.IsInToday(null, Today, false, null, Now));

    [Fact] public void Marked_WithFutureDue_IsIncluded() =>
        Assert.True(TodayRules.IsInToday(Tomorrow, Today, false, null, Now));

    [Fact] public void Marked_Yesterday_Open_IsCarriedOver_AndIncluded()
    {
        Assert.True(TodayRules.IsInToday(null, Yesterday, false, null, Now));
        Assert.True(TodayRules.IsCarriedOver(null, Yesterday, false, Now));
    }

    [Fact] public void Marked_LongAgo_Open_StillIncluded() =>
        Assert.True(TodayRules.IsInToday(null, Today.AddDays(-30), false, null, Now));

    [Fact] public void Marked_Today_IsNotCarriedOver() =>
        Assert.False(TodayRules.IsCarriedOver(null, Today, false, Now));

    [Fact] public void Marked_Yesterday_ButDueToday_IsNotCarriedOver() =>
        Assert.False(TodayRules.IsCarriedOver(Today, Yesterday, false, Now));

    [Fact] public void Done_IsNeverCarriedOver() =>
        Assert.False(TodayRules.IsCarriedOver(null, Yesterday, true, Now));

    [Fact] public void Unmarked_IsNeverCarriedOver() =>
        Assert.False(TodayRules.IsCarriedOver(null, null, false, Now));

    [Fact] public void Marked_CompletedToday_IsIncluded() =>
        Assert.True(TodayRules.IsInToday(null, Yesterday, true, Today.AddHours(10), Now));

    [Fact] public void Marked_CompletedYesterday_IsNotIncluded() =>
        Assert.False(TodayRules.IsInToday(null, Yesterday, true, Yesterday.AddHours(10), Now));

    [Fact] public void Marked_DoneWithoutCompletedAt_IsNotIncluded() =>
        Assert.False(TodayRules.IsInToday(null, Today, true, null, Now));

    [Fact] public void IsMarked_ReflectsTodayOn()
    {
        Assert.True(TodayRules.IsMarked(Today));
        Assert.False(TodayRules.IsMarked(null));
    }

    [Fact] public void DueToday_AndMarked_IsIncluded_AndNotCarriedOver()
    {
        Assert.True(TodayRules.IsInToday(Today, Yesterday, false, null, Now));
        Assert.False(TodayRules.IsCarriedOver(Today, Yesterday, false, Now));
    }

    [Fact] public void JustAfterMidnight_YesterdayMark_IsCarriedOver() =>
        Assert.True(TodayRules.IsCarriedOver(null, Yesterday, false, Today.AddMinutes(1)));
}
