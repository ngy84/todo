using ToDo.Core;

namespace ToDo.Core.Tests;

public class PaneLayoutRulesTests
{
    [Theory]
    [InlineData(360, LayoutMode.Narrow)]      // 最小幅
    [InlineData(699.9, LayoutMode.Narrow)]
    [InlineData(700, LayoutMode.Medium)]      // ちょうどしきい値は 1 つ上の段階
    [InlineData(899.9, LayoutMode.Medium)]
    [InlineData(900, LayoutMode.Wide)]        // 左ナビ + 一覧 + 詳細 が収まる幅から「広い」(左ペインを出す)
    [InlineData(1100, LayoutMode.Wide)]
    [InlineData(1920, LayoutMode.Wide)]
    public void ModeFor(double width, LayoutMode expected) =>
        Assert.Equal(expected, PaneLayoutRules.ModeFor(width));

    [Theory]
    [InlineData(false, LayoutMode.Wide, true)]
    [InlineData(true, LayoutMode.Wide, false)]      // ユーザーが折りたたんだ
    [InlineData(false, LayoutMode.Medium, false)]   // 中・狭いときは並べない(レール)
    [InlineData(false, LayoutMode.Narrow, false)]
    [InlineData(true, LayoutMode.Medium, false)]
    public void IsNavInlineExpanded(bool userCollapsed, LayoutMode mode, bool expected) =>
        Assert.Equal(expected, PaneLayoutRules.IsNavInlineExpanded(userCollapsed, mode));

    [Theory]
    [InlineData(1500, 280)]
    [InlineData(280, 280)]
    [InlineData(360, 280)]
    [InlineData(250, 250)]   // ウィンドウより広くならない
    public void NavOverlayWidthFor(double window, double expected) =>
        Assert.Equal(expected, PaneLayoutRules.NavOverlayWidthFor(window));

    [Theory]
    // 広い・中: 設定(detailOpen)に従って右のペインに出す。タスク未選択なら出さない
    [InlineData(LayoutMode.Wide, true, false, true, DetailPlacement.Inline)]
    [InlineData(LayoutMode.Medium, true, false, true, DetailPlacement.Inline)]
    [InlineData(LayoutMode.Wide, false, false, true, DetailPlacement.Hidden)]
    [InlineData(LayoutMode.Wide, true, false, false, DetailPlacement.Hidden)]
    [InlineData(LayoutMode.Medium, false, true, true, DetailPlacement.Hidden)]   // 重ね表示の状態は広い・中では無関係
    // 狭い: 並べず、重ねて開いているときだけ全面表示
    [InlineData(LayoutMode.Narrow, true, true, true, DetailPlacement.Overlay)]
    [InlineData(LayoutMode.Narrow, true, false, true, DetailPlacement.Hidden)]   // 設定が「開く」でも、タップするまでは一覧のみ
    [InlineData(LayoutMode.Narrow, false, true, true, DetailPlacement.Overlay)]
    [InlineData(LayoutMode.Narrow, true, true, false, DetailPlacement.Hidden)]   // タスク未選択
    public void DetailPlacementFor(LayoutMode mode, bool detailOpen, bool overlayOpen, bool hasTask, DetailPlacement expected) =>
        Assert.Equal(expected, PaneLayoutRules.DetailPlacementFor(mode, detailOpen, overlayOpen, hasTask));

    [Theory]
    [InlineData(LayoutMode.Wide, false, true, true)]
    [InlineData(LayoutMode.Medium, false, true, true)]
    [InlineData(LayoutMode.Narrow, false, true, false)]   // 狭い幅ではタップで開く(ボタンは出さない)
    [InlineData(LayoutMode.Wide, true, true, false)]      // 開いている
    [InlineData(LayoutMode.Wide, false, false, false)]    // タスク未選択
    public void ShowOpenDetailButton(LayoutMode mode, bool open, bool hasTask, bool expected) =>
        Assert.Equal(expected, PaneLayoutRules.ShowOpenDetailButton(mode, open, hasTask));

    [Fact]
    public void MinimumWindow_Is360()
    {
        Assert.Equal(360, PaneLayoutRules.MinWindowWidth);
        Assert.True(PaneLayoutRules.MinWindowWidth < PaneLayoutRules.NarrowBelowWidth);
    }

    [Fact]
    public void EachModeFitsItsNarrowestWindow()
    {
        const double centerMin = 240;   // 中央(一覧)の最小幅
        // 狭い: 一覧だけ(左のバーは出さない。詳細は全面に重ねる)
        Assert.True(PaneLayoutRules.NavColumnWidth(LayoutMode.Narrow, false) + centerMin <= PaneLayoutRules.MinWindowWidth);
        // 中: レール + 一覧 + 詳細(左ナビを広げるときは全面オーバーレイなので並べない)
        Assert.True(PaneLayoutRules.NavRailWidth + centerMin + PaneLayoutRules.DetailWidth <= PaneLayoutRules.NarrowBelowWidth);
        // 広い: 左ナビ + 一覧 + 詳細
        Assert.True(PaneLayoutRules.NavWidth + centerMin + PaneLayoutRules.DetailWidth <= PaneLayoutRules.WideFromWidth);
        Assert.True(PaneLayoutRules.NavRailWidth < PaneLayoutRules.NavWidth);
        // 全面オーバーレイの左ナビは、最小幅のウィンドウに収まる
        Assert.True(PaneLayoutRules.NavOverlayWidthFor(PaneLayoutRules.MinWindowWidth) <= PaneLayoutRules.MinWindowWidth);
    }
}
