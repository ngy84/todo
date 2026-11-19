using ToDo.Core;

namespace ToDo.Core.Tests;

public class PaneLayoutRulesTests
{
    [Theory]
    [InlineData(false, false, 1500, false)]   // 広い: そのまま
    [InlineData(false, false, 1100, false)]   // ちょうどしきい値: 折りたたまない
    [InlineData(false, false, 1099.5, true)]  // 狭い: 自動で折りたたむ
    [InlineData(false, false, 980, true)]     // 最小幅
    [InlineData(true, false, 1500, true)]     // ユーザーが折りたたんだ
    [InlineData(true, true, 1500, true)]      // ユーザーの折りたたみが優先
    [InlineData(false, true, 980, false)]     // 狭くてもユーザーが明示的に展開した
    [InlineData(true, true, 980, true)]
    public void IsNavCollapsed(bool userCollapsed, bool forcedOpen, double width, bool expected) =>
        Assert.Equal(expected, PaneLayoutRules.IsNavCollapsed(userCollapsed, forcedOpen, width));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]    // 選択が無ければ空のペインを出さない
    [InlineData(false, true, false)]    // 閉じている
    [InlineData(false, false, false)]
    public void ShowDetail(bool open, bool hasTask, bool expected) =>
        Assert.Equal(expected, PaneLayoutRules.ShowDetail(open, hasTask));

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    public void ShowOpenDetailButton(bool open, bool hasTask, bool expected) =>
        Assert.Equal(expected, PaneLayoutRules.ShowOpenDetailButton(open, hasTask));

    [Fact]
    public void WidthsFitTheMinimumWindow()
    {
        // 最小幅 980 DIP でも、レール + 中央の最小幅(320)+ 詳細が収まる。ナビを広げたままでも収まる
        const double minWindow = 980, centerMin = 320;
        Assert.True(PaneLayoutRules.NavRailWidth + centerMin + PaneLayoutRules.DetailWidth <= minWindow);
        Assert.True(PaneLayoutRules.NavWidth + centerMin + PaneLayoutRules.DetailWidth <= minWindow);
        Assert.True(PaneLayoutRules.NavRailWidth < PaneLayoutRules.NavWidth);
    }
}
