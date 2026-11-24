using ToDo.Core;

namespace ToDo.Core.Tests;

public class DayFilterRulesTests
{
    private static readonly DateTime Tue = new(2026, 11, 24);

    [Fact] public void Title_Completed() => Assert.Equal("2026/11/24(火) に完了したタスク", DayFilterRules.Title(DayFilterKind.Completed, Tue));

    [Fact] public void Title_Planned() => Assert.Equal("2026/11/24(火) が予定のタスク", DayFilterRules.Title(DayFilterKind.Planned, Tue));

    [Fact] public void Title_UsesTheDayOfWeekOfTheDate() =>
        Assert.StartsWith("2027/1/1(金)", DayFilterRules.Title(DayFilterKind.Completed, new DateTime(2027, 1, 1)));

    [Theory]
    [InlineData(SmartView.Review, SmartView.Review)]
    [InlineData(SmartView.Today, SmartView.Today)]
    [InlineData(SmartView.All, SmartView.Today)]
    [InlineData(SmartView.Overdue, SmartView.Today)]
    public void ReturnViewFor(SmartView current, SmartView expected) => Assert.Equal(expected, DayFilterRules.ReturnViewFor(current));

    [Fact] public void ReturnViewFor_Null_IsToday() => Assert.Equal(SmartView.Today, DayFilterRules.ReturnViewFor(null));

    [Fact] public void Banner_NamesTheViewToReturnTo()
    {
        Assert.Contains("ふりかえり", DayFilterRules.Banner(SmartView.Review));
        Assert.Contains("今日", DayFilterRules.Banner(SmartView.Today));
    }
}
