using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>ガントのバーの見た目・読み上げ・狭い幅のレイアウト(M14 G2・G3。D-033)。</summary>
public class GanttStyleTests
{
    private static readonly DateTime Now = new(2026, 11, 25, 15, 30, 0);
    private static DateTime D(int m, int d) => new(2026, m, d);

    private static GanttItem Item(string title = "T", DateTime? start = null, DateTime? due = null, bool done = false,
        bool dueHasTime = false, string? color = "#2F7BE0", string status = "進行中") =>
        new(Guid.NewGuid(), title, "S", start, due, done, dueHasTime, color, status);

    // ───────── 色・薄さ・期限切れ ─────────

    [Fact] public void Open_UsesTheStatusColor_FullOpacity()
    {
        var s = GanttStyle.Of(Item(due: D(12, 1), color: "#2f7be0"), Now);
        Assert.Equal(new GanttBarStyle("#2F7BE0", 1.0, false), s);       // 大文字にそろえる
    }

    [Fact] public void Done_IsGrayAndFaint_NeverOverdue()
    {
        var s = GanttStyle.Of(Item(due: D(11, 1), done: true), Now);     // 期限を過ぎていても強調しない
        Assert.Equal(new GanttBarStyle(GanttStyle.DoneColor, GanttStyle.DoneOpacity, false), s);
        Assert.True(s.Opacity < 1);
    }

    [Fact] public void MissingOrInvalidStatusColor_FallsBackToNeutral()
    {
        Assert.Equal(GroupColorRules.Neutral, GanttStyle.Of(Item(due: D(12, 1), color: null), Now).FillColor);
        Assert.Equal(GroupColorRules.Neutral, GanttStyle.Of(Item(due: D(12, 1), color: "赤"), Now).FillColor);
    }

    [Theory]
    [InlineData(11, 24, false, true)]      // 昨日が期限(日付のみ)→ 期限切れ
    [InlineData(11, 25, false, false)]     // 今日が期限(日付のみ)→ 当日いっぱいは期限内
    [InlineData(11, 26, false, false)]
    public void Overdue_DateOnlyDue(int m, int d, bool done, bool expected) =>
        Assert.Equal(expected, GanttStyle.Of(Item(due: D(m, d), done: done), Now).IsOverdue);

    [Fact] public void Overdue_TimedDue_ComparesTheTime()
    {
        Assert.True(GanttStyle.Of(Item(due: D(11, 25).AddHours(10), dueHasTime: true), Now).IsOverdue);     // 今日 10:00 は 15:30 を過ぎている
        Assert.False(GanttStyle.Of(Item(due: D(11, 25).AddHours(18), dueHasTime: true), Now).IsOverdue);
    }

    [Fact] public void Overdue_NoDue_IsNever() =>
        Assert.False(GanttStyle.Of(Item(start: D(11, 1), due: null), Now).IsOverdue);

    [Fact] public void Overdue_MatchesTheListRule()
    {
        foreach (var due in new DateTime?[] { null, D(11, 1), D(11, 25), D(11, 25).AddHours(10), D(12, 1) })
            foreach (var time in new[] { false, true })
                foreach (var done in new[] { false, true })
                    Assert.Equal(DueRules.IsOverdue(due, time, Now, done), GanttStyle.Of(Item(due: due, done: done, dueHasTime: time), Now).IsOverdue);
    }

    // ───────── 期限切れの強調の部分 ─────────

    [Fact] public void OverdueCap_IsTheLastDayOfTheBar()
    {
        var bar = new GanttRect(100, 80);                                 // 週の段階で 10 日
        var cap = GanttRules.OverdueCap(bar, GanttBarKind.Span, GanttScale.Week);
        Assert.Equal(new GanttRect(100 + 80 - 8, 8), cap);
    }

    [Fact] public void OverdueCap_MonthScale_HasAMinimumWidth()
    {
        var cap = GanttRules.OverdueCap(new GanttRect(0, 30), GanttBarKind.Span, GanttScale.Month);       // 1 日 = 3 DIP
        Assert.Equal(GanttRules.OverdueCapMinWidth, cap.Width);
        Assert.Equal(30 - GanttRules.OverdueCapMinWidth, cap.X);
    }

    [Fact] public void OverdueCap_NeverLongerThanTheBar_AndTheMarkIsAllRed()
    {
        var short1 = GanttRules.OverdueCap(new GanttRect(10, 8), GanttBarKind.Span, GanttScale.Day);      // 1 日幅のバー(24 DIP の段階でも 8 DIP)
        Assert.Equal(new GanttRect(10, 8), short1);
        var mark = new GanttRect(50, 12);
        Assert.Equal(mark, GanttRules.OverdueCap(mark, GanttBarKind.DueOnly, GanttScale.Week));
    }

    // ───────── 読み上げ・ツールチップ ─────────

    [Fact] public void Name_HasTitlePeriodStatus()
    {
        var n = GanttStyle.Name(Item("設計", D(12, 1), D(12, 10)), Now);
        Assert.Equal("設計、2026/12/1(火) 〜 2026/12/10(木)、進行中", n);
    }

    [Fact] public void Name_Overdue_AndDone_AreSaid()
    {
        Assert.EndsWith("、期限切れ", GanttStyle.Name(Item("a", D(11, 1), D(11, 10)), Now));
        Assert.EndsWith("、完了", GanttStyle.Name(Item("a", D(11, 1), D(11, 10), done: true), Now));
        Assert.DoesNotContain("期限切れ", GanttStyle.Name(Item("a", D(11, 1), D(11, 10), done: true), Now));
    }

    [Fact] public void Name_NoStatus_SkipsIt_AndUndatedSaysSo()
    {
        Assert.Equal("a、2026/12/10(木)", GanttStyle.Name(Item("a", null, null, status: ""), Now).Replace("日付なし", "2026/12/10(木)"));
        Assert.Equal("a、〜 2026/12/10(木)", GanttStyle.Name(Item("a", null, D(12, 10), status: ""), Now));
        Assert.Equal("a、2026/12/1(火) 〜", GanttStyle.Name(Item("a", D(12, 1), null, status: ""), Now));
        Assert.Equal("a、日付なし", GanttStyle.Name(Item("a", null, null, status: ""), Now));
    }

    [Fact] public void Tooltip_IsOneLinePerFact()
    {
        var t = GanttStyle.Tooltip(Item("設計", D(11, 1), D(11, 10)), Now);
        Assert.Equal("設計\n2026/11/1(日) 〜 2026/11/10(火)\nステータス: 進行中\n期限切れ", t);
        Assert.Equal("a\n日付なし\n完了", GanttStyle.Tooltip(Item("a", status: "", done: true), Now));
    }

    // ───────── 狭い幅のレイアウト ─────────

    [Theory]
    [InlineData(360, true)]
    [InlineData(559.9, true)]
    [InlineData(560, false)]
    [InlineData(900, false)]
    public void IsNarrow_Below560(double width, bool expected) =>
        Assert.Equal(expected, GanttLayout.IsNarrow(width));

    [Fact] public void ListColumnWidth_FoldedWhenNarrow_ThirdOfTheWidthOtherwise_Clamped()
    {
        Assert.Equal(0, GanttLayout.ListColumnWidth(360));
        Assert.Equal(560.0 / 3, GanttLayout.ListColumnWidth(560));                      // 狭くなる直前でも 1/3(≒ 187)。下限 160 は、畳む幅(560)未満でしか効かないので、実際には使われない安全弁
        Assert.Equal(700.0 / 3, GanttLayout.ListColumnWidth(700));                      // 上限(260)に達するのは 780 DIP から
        Assert.Equal(GanttLayout.ListColumnMax, GanttLayout.ListColumnWidth(900));
        Assert.Equal(GanttLayout.ListColumnMax, GanttLayout.ListColumnWidth(2000));
        Assert.All(new[] { 560.0, 700, 900, 1500, 3000 }, w =>
        {
            var c = GanttLayout.ListColumnWidth(w);
            Assert.InRange(c, GanttLayout.ListColumnMin, GanttLayout.ListColumnMax);
            Assert.True(w - c >= 300, "時間軸に 300 DIP 以上を残す");
        });
    }

    [Fact] public void LabelX_StaysAtTheBarLeft_WhenFullyVisible() =>
        Assert.Equal(104, GanttLayout.LabelX(new GanttRect(100, 400), scrollX: 0, labelWidth: 80));

    [Fact] public void LabelX_FollowsTheScrollEdge_WhileTheBarIsPartlyHidden() =>
        Assert.Equal(300 + 4, GanttLayout.LabelX(new GanttRect(100, 400), scrollX: 300, labelWidth: 80));     // 左 200 DIP が隠れている

    [Fact] public void LabelX_NeverOverflowsTheBarRight()
    {
        var bar = new GanttRect(100, 400);                                  // 100〜500
        Assert.Equal(500 - 80, GanttLayout.LabelX(bar, scrollX: 480, labelWidth: 80));      // 右端でそれ以上寄せない
        Assert.True(GanttLayout.LabelX(bar, 450, 80) + 80 <= 500);
    }

    [Fact] public void LabelX_LabelLongerThanTheBar_IsAtTheBarLeft() =>
        Assert.Equal(54, GanttLayout.LabelX(new GanttRect(50, 20), scrollX: 0, labelWidth: 200));
}
