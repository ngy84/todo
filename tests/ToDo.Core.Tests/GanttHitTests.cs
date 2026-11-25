using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Core.Tests;

/// <summary>ガントの当たり判定・キーボードの移動・タスクからの変換(M14 G2・G4。D-033)。</summary>
public class GanttHitTests
{
    private static DateTime D(int m, int d) => new(2026, m, d);
    private static readonly GanttRange Range = new(D(11, 1), D(12, 31));
    private const GanttScale Scale = GanttScale.Day;           // 24 DIP/日

    private static GanttItem Item(string title, string section, DateTime? start, DateTime? due, bool done = false) =>
        new(Guid.NewGuid(), title, section, start, due, done);

    // 行: [0] 見出し A(y 0) [1] a: 11/3〜11/5(y 28) [2] b: 期限 11/10(y 56) [3] c: 開始 11/12(y 84) [4] 見出し B(y 112) [5] d: 日付なしは除く → e(y 140)
    private static (IReadOnlyList<GanttItem> Dated, IReadOnlyList<GanttRow> Rows) Data()
    {
        var items = new[]
        {
            Item("a", "A", D(11, 3), D(11, 5)),
            Item("b", "A", null, D(11, 10)),
            Item("c", "A", D(11, 12), null),
            Item("e", "B", D(11, 20), D(11, 22)),
        };
        return (items, GanttLayout.Rows(items, bySection: true));
    }

    private static GanttHit Hit(double x, double y)
    {
        var (dated, rows) = Data();
        return GanttHitTest.Test(rows, dated, Range, Scale, x, y);
    }

    // ───────── 当たり判定 ─────────

    [Fact] public void Span_Body_StartEdge_EndEdge()
    {
        // a: 11/3〜11/5 = x 48〜120(幅 72)、行 1(y 28〜56)。端は 6 DIP
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.StartEdge), Hit(48, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.StartEdge), Hit(53.9, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.Body), Hit(54, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.Body), Hit(100, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.EndEdge), Hit(114.1, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.EndEdge), Hit(120, 40));
    }

    [Fact] public void OutsideTheBar_IsNone_ButKeepsTheRow()
    {
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.None), Hit(47.9, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.None), Hit(120.1, 40));
        Assert.Equal(new GanttHit(1, 0, GanttHitPart.None), Hit(500, 40));
    }

    [Fact] public void SectionHeaderRow_IsRowOnly()
    {
        Assert.Equal(new GanttHit(0, -1, GanttHitPart.None), Hit(60, 10));
        Assert.Equal(new GanttHit(4, -1, GanttHitPart.None), Hit(60, 120));
    }

    [Fact] public void OutsideAllRows_IsMinusOne()
    {
        Assert.Equal(new GanttHit(-1, -1, GanttHitPart.None), Hit(60, -5));
        Assert.Equal(new GanttHit(-1, -1, GanttHitPart.None), Hit(60, 5000));
    }

    [Fact] public void DueOnlyMark_HasBothEdges_ToCreateOrMoveDates()
    {
        // b: ◆ 11/10(x 216〜240、幅 24 = 1 日。最小幅 12 を超える)。行 2(y 56〜84)
        Assert.Equal(new GanttHit(2, 1, GanttHitPart.StartEdge), Hit(218, 70));       // 左端 → 開始日を作る
        Assert.Equal(new GanttHit(2, 1, GanttHitPart.Body), Hit(228, 70));
        Assert.Equal(new GanttHit(2, 1, GanttHitPart.EndEdge), Hit(238, 70));         // 右端 → 期限を動かす
    }

    [Fact] public void StartOnly_OpenArrow_HasBothEdges()
    {
        // c: ▶ 11/12 から(x 264〜、幅 24*3 = 72)。行 3(y 84〜112)
        Assert.Equal(new GanttHit(3, 2, GanttHitPart.StartEdge), Hit(266, 100));      // 開始日を動かす
        Assert.Equal(new GanttHit(3, 2, GanttHitPart.EndEdge), Hit(334, 100));        // 期限を作る
        Assert.Equal(new GanttHit(3, 2, GanttHitPart.Body), Hit(300, 100));
    }

    [Fact] public void ThinBar_StillHasABody()
    {
        // 月の段階(3 DIP/日)で 1 日幅のバー(3 DIP)でも、端は幅の 1/3 まで → 真ん中は本体
        var items = new[] { Item("t", "S", D(11, 3), D(11, 3)) };
        var rows = GanttLayout.Rows(items, false);
        var rect = GanttRules.Rect(Range, GanttRules.Bar(D(11, 3), D(11, 3)), GanttScale.Month)!.Value;
        Assert.Equal(3, rect.Width);
        Assert.Equal(GanttHitPart.StartEdge, GanttHitTest.Test(rows, items, Range, GanttScale.Month, rect.X + 0.5, 10).Part);
        Assert.Equal(GanttHitPart.Body, GanttHitTest.Test(rows, items, Range, GanttScale.Month, rect.X + 1.5, 10).Part);
        Assert.Equal(GanttHitPart.EndEdge, GanttHitTest.Test(rows, items, Range, GanttScale.Month, rect.X + 2.5, 10).Part);
    }

    [Fact] public void RowWithoutAnyDate_IsNone()
    {
        var items = new[] { Item("u", "S", null, null) };       // 本来は日付なしとして除かれるが、渡されても落ちない
        var rows = GanttLayout.Rows(items, false);
        Assert.Equal(new GanttHit(0, 0, GanttHitPart.None), GanttHitTest.Test(rows, items, Range, Scale, 100, 10));
    }

    // ───────── キーボードの移動 ─────────

    private static IReadOnlyList<GanttRow> Rows() => Data().Rows;      // [0]見出し [1]a [2]b [3]c [4]見出し [5]e

    [Fact] public void MoveSelection_SkipsSectionHeaders()
    {
        var rows = Rows();
        Assert.Equal(2, GanttHitTest.MoveSelection(rows, 1, 1));
        Assert.Equal(5, GanttHitTest.MoveSelection(rows, 3, 1));        // c の次は見出し B を飛ばして e
        Assert.Equal(3, GanttHitTest.MoveSelection(rows, 5, -1));
        Assert.Equal(1, GanttHitTest.MoveSelection(rows, 3, -2));
    }

    [Fact] public void MoveSelection_StopsAtTheEnds_DoesNotWrap()
    {
        var rows = Rows();
        Assert.Equal(5, GanttHitTest.MoveSelection(rows, 5, 1));
        Assert.Equal(1, GanttHitTest.MoveSelection(rows, 1, -1));
        Assert.Equal(5, GanttHitTest.MoveSelection(rows, 2, 99));
        Assert.Equal(1, GanttHitTest.MoveSelection(rows, 2, -99));
    }

    [Fact] public void MoveSelection_FromNothing_SelectsFirstOrLast()
    {
        var rows = Rows();
        Assert.Equal(1, GanttHitTest.MoveSelection(rows, -1, 1));        // ↓ で先頭
        Assert.Equal(5, GanttHitTest.MoveSelection(rows, -1, -1));       // ↑ で末尾
        Assert.Equal(1, GanttHitTest.FirstTaskRow(rows));
        Assert.Equal(5, GanttHitTest.LastTaskRow(rows));
    }

    [Fact] public void MoveSelection_FromAHeaderRow_UsesTheTaskBeforeIt()
    {
        var rows = Rows();
        Assert.Equal(5, GanttHitTest.MoveSelection(rows, 4, 1));         // 見出し B(行 4)から ↓ → e
        Assert.Equal(3, GanttHitTest.MoveSelection(rows, 4, -1));        // ↑ → c
        Assert.Equal(1, GanttHitTest.MoveSelection(rows, 0, 1));         // 先頭の見出しから ↓ → a
    }

    [Fact] public void MoveSelection_NoTaskRows_IsMinusOne()
    {
        Assert.Equal(-1, GanttHitTest.MoveSelection(Array.Empty<GanttRow>(), -1, 1));
        Assert.Equal(-1, GanttHitTest.FirstTaskRow(Array.Empty<GanttRow>()));
        Assert.Equal(-1, GanttHitTest.LastTaskRow(Array.Empty<GanttRow>()));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(28, 1)]
    [InlineData(56, 1)]
    [InlineData(280, 9)]     // 10 行 − 1
    [InlineData(600, 20)]    // 21 行 − 1
    public void PageStep_IsViewportRowsMinusOne_AtLeastOne(double height, int expected) =>
        Assert.Equal(expected, GanttHitTest.PageStep(height));

    // ───────── 選択行へのスクロール ─────────

    [Fact] public void ScrollToRow_AlreadyVisible_KeepsTheScroll()
    {
        var rows = GanttLayout.Rows(Enumerable.Range(0, 100).Select(i => Item($"t{i}", "S", D(11, 1), D(11, 2))).ToArray(), false);
        Assert.Equal(100, GanttHitTest.ScrollToRow(rows, 5, 100, 300));      // 行 5 = 140〜168 は 100〜400 の中
    }

    [Fact] public void ScrollToRow_HiddenAbove_AlignsTheRowTop()
    {
        var rows = GanttLayout.Rows(Enumerable.Range(0, 100).Select(i => Item($"t{i}", "S", D(11, 1), D(11, 2))).ToArray(), false);
        Assert.Equal(28, GanttHitTest.ScrollToRow(rows, 1, 500, 300));
    }

    [Fact] public void ScrollToRow_HiddenBelow_AlignsTheRowBottomToTheViewportBottom()
    {
        var rows = GanttLayout.Rows(Enumerable.Range(0, 100).Select(i => Item($"t{i}", "S", D(11, 1), D(11, 2))).ToArray(), false);
        Assert.Equal(50 * 28 + 28 - 300, GanttHitTest.ScrollToRow(rows, 50, 0, 300));
    }

    [Fact] public void ScrollToRow_InvalidRow_KeepsTheScroll()
    {
        var rows = GanttLayout.Rows(new[] { Item("a", "S", D(11, 1), D(11, 2)) }, false);
        Assert.Equal(77, GanttHitTest.ScrollToRow(rows, -1, 77, 300));
        Assert.Equal(77, GanttHitTest.ScrollToRow(rows, 9, 77, 300));
    }

    // ───────── TaskItem からの変換 ─────────

    [Fact] public void From_MapsAllFields()
    {
        var t = new TaskItem
        {
            Title = "設計", StartDate = D(12, 1), DueDate = D(12, 10).AddHours(17), DueHasTime = true,
            Section = new Section { Name = "開発" },
            Status = new Status { Name = "進行中", Color = "#2F7BE0", Kind = StatusKind.InProgress },
        };
        var g = GanttItems.From(t);
        Assert.Equal(t.Id, g.Id);
        Assert.Equal("設計", g.Title);
        Assert.Equal("開発", g.SectionName);
        Assert.Equal(D(12, 1), g.Start);
        Assert.Equal(D(12, 10).AddHours(17), g.Due);
        Assert.True(g.DueHasTime);
        Assert.False(g.IsDone);
        Assert.Equal("#2F7BE0", g.StatusColor);
        Assert.Equal("進行中", g.StatusName);
    }

    [Fact] public void From_DoneStatus_IsDone_AndMissingSectionOrStatusIsEmpty()
    {
        Assert.True(GanttItems.From(new TaskItem { Title = "a", Status = new Status { Kind = StatusKind.Done } }).IsDone);
        var bare = GanttItems.From(new TaskItem { Title = "b" });
        Assert.Equal("", bare.SectionName);
        Assert.Equal("", bare.StatusName);
        Assert.Null(bare.StatusColor);
        Assert.False(bare.IsDone);
    }

    [Fact] public void From_List_KeepsTheOrder()
    {
        var list = GanttItems.From(new[] { new TaskItem { Title = "x" }, new TaskItem { Title = "y" }, new TaskItem { Title = "z" } });
        Assert.Equal(new[] { "x", "y", "z" }, list.Select(i => i.Title).ToArray());
    }

    [Fact] public void FromTasks_ThenLayout_EndToEnd()
    {
        var done = new Status { Name = "完了", Kind = StatusKind.Done };
        var open = new Status { Name = "未着手", Kind = StatusKind.NotStarted, Color = "#8A8A8A" };
        var sec = new Section { Name = "S" };
        var tasks = new[]
        {
            new TaskItem { Title = "dated", Section = sec, Status = open, StartDate = D(12, 1), DueDate = D(12, 3) },
            new TaskItem { Title = "none", Section = sec, Status = open },
            new TaskItem { Title = "finished", Section = sec, Status = done, DueDate = D(12, 2) },
        };
        var (dated, undated) = GanttLayout.Split(GanttItems.From(tasks));
        Assert.Equal(new[] { "dated", "finished" }, dated.Select(i => i.Title).ToArray());
        Assert.Equal(new[] { "none" }, undated.Select(i => i.Title).ToArray());
        Assert.False(GanttEdit.CanEdit(dated[1].IsDone));      // 完了は動かさない
    }
}
