using ToDo.Core;

namespace ToDo.Core.Tests;

public class StartupViewRulesTests
{
    private static readonly Guid Node = Guid.NewGuid();
    private static bool Exists(Guid id) => id == Node;
    private static bool NoneExist(Guid _) => false;

    [Theory]
    [InlineData("last", StartupMode.Last)]
    [InlineData("today", StartupMode.Today)]
    [InlineData("all", StartupMode.All)]
    [InlineData("", StartupMode.Last)]
    [InlineData(null, StartupMode.Last)]
    [InlineData("garbage", StartupMode.Last)]
    public void ParseMode(string? value, StartupMode expected) =>
        Assert.Equal(expected, StartupViewRules.ParseMode(value));

    [Theory]
    [InlineData(StartupMode.Last)]
    [InlineData(StartupMode.Today)]
    [InlineData(StartupMode.All)]
    public void ModeRoundTrips(StartupMode mode) =>
        Assert.Equal(mode, StartupViewRules.ParseMode(StartupViewRules.ModeToString(mode)));

    [Fact]
    public void Today_And_All_IgnoreTheLastView()
    {
        var last = StartupViewRules.EncodeNode(Node);
        Assert.Equal(new StartupTarget(SmartView.Today, null), StartupViewRules.Resolve(StartupMode.Today, last, Exists));
        Assert.Equal(new StartupTarget(SmartView.All, null), StartupViewRules.Resolve(StartupMode.All, last, Exists));
    }

    [Theory]
    [InlineData(SmartView.Today)]
    [InlineData(SmartView.Overdue)]
    [InlineData(SmartView.Flagged)]
    [InlineData(SmartView.All)]
    public void Last_RestoresASmartView(SmartView view) =>
        Assert.Equal(new StartupTarget(view, null),
            StartupViewRules.Resolve(StartupMode.Last, StartupViewRules.EncodeView(view), NoneExist));

    [Fact]
    public void Last_RestoresAnExistingGroupOrSection() =>
        Assert.Equal(new StartupTarget(null, Node),
            StartupViewRules.Resolve(StartupMode.Last, StartupViewRules.EncodeNode(Node), Exists));

    [Fact]
    public void Last_FallsBackToToday_WhenTheNodeWasDeleted() =>
        Assert.Equal(new StartupTarget(SmartView.Today, null),
            StartupViewRules.Resolve(StartupMode.Last, StartupViewRules.EncodeNode(Node), NoneExist));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("view:")]
    [InlineData("view:Nope")]
    [InlineData("view:99")]
    [InlineData("node:")]
    [InlineData("node:not-a-guid")]
    [InlineData("something else")]
    public void Last_FallsBackToToday_ForMissingOrBrokenValues(string? last) =>
        Assert.Equal(new StartupTarget(SmartView.Today, null), StartupViewRules.Resolve(StartupMode.Last, last, Exists));
}
