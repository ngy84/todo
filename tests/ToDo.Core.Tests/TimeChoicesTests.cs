using ToDo.Core;

namespace ToDo.Core.Tests;

public class TimeChoicesTests
{
    [Fact]
    public void Hours_Are0To23() => Assert.Equal(Enumerable.Range(0, 24), TimeChoices.Hours());

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(30)]
    [InlineData(55)]
    public void Minutes_OnTheStep_AreTwelveChoices(int current)
    {
        var m = TimeChoices.Minutes(current);
        Assert.Equal(12, m.Count);
        Assert.Equal(new[] { 0, 5, 10, 15, 20, 25, 30, 35, 40, 45, 50, 55 }, m);
    }

    [Theory]
    [InlineData(7, 2)]    // 7 は 5 と 10 の間(0, 5, 7, 10 …)に入る
    [InlineData(57, 12)]  // 57 は末尾(55 の後)
    [InlineData(1, 1)]
    public void Minutes_OffTheStep_IncludeTheCurrentValue_InOrder(int current, int expectedIndex)
    {
        var m = TimeChoices.Minutes(current);
        Assert.Equal(13, m.Count);
        Assert.Equal(current, m[expectedIndex]);
        Assert.Equal(m.OrderBy(x => x), m);
        Assert.Equal(m.Count, m.Distinct().Count());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(60)]
    [InlineData(99)]
    public void Minutes_OutOfRangeCurrent_IsIgnored(int current) =>
        Assert.Equal(12, TimeChoices.Minutes(current).Count);
}
