using System.Diagnostics;
using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>ガントの行と見えている範囲(M14 G2。D-033)。</summary>
public class GanttLayoutTests
{
    private static readonly DateTime Today = new(2026, 11, 25);
    private static DateTime D(int m, int d) => new(2026, m, d);

    private static GanttItem Item(string title, string section = "S", DateTime? start = null, DateTime? due = null, bool done = false) =>
        new(Guid.NewGuid(), title, section, start, due, done);

    // ───────── 日付あり / なし ─────────

    [Fact] public void Split_SeparatesUndated_KeepingTheOrder()
    {
        var (dated, undated) = GanttLayout.Split(new[]
        {
            Item("a", due: D(12, 1)), Item("b"), Item("c", start: D(12, 2)), Item("d"), Item("e", start: D(12, 1), due: D(12, 3)),
        });
        Assert.Equal(new[] { "a", "c", "e" }, dated.Select(x => x.Title).ToArray());
        Assert.Equal(new[] { "b", "d" }, undated.Select(x => x.Title).ToArray());
    }

    [Fact] public void Split_Empty()
    {
        var (dated, undated) = GanttLayout.Split(Array.Empty<GanttItem>());
        Assert.Empty(dated);
        Assert.Empty(undated);
    }

    // ───────── 行 ─────────

    [Fact] public void Rows_WithoutSections_AreOnlyTaskRows_StackedFromTheTop()
    {
        var dated = new[] { Item("a", due: D(12, 1)), Item("b", due: D(12, 2)), Item("c", due: D(12, 3)) };
        var rows = GanttLayout.Rows(dated, bySection: false);
        Assert.All(rows, r => Assert.Equal(GanttRowKind.Task, r.Kind));
        Assert.Equal(new[] { 0.0, 28, 56 }, rows.Select(r => r.Y).ToArray());
        Assert.Equal(new[] { 0, 1, 2 }, rows.Select(r => r.Index).ToArray());
        Assert.Equal(84, GanttLayout.TotalHeight(rows));
    }

    [Fact] public void Rows_BySection_InsertsAHeaderWhereTheSectionChanges()
    {
        var dated = new[]
        {
            Item("a", "企画", due: D(12, 1)), Item("b", "企画", due: D(12, 2)),
            Item("c", "開発", due: D(12, 3)), Item("d", "リリース", due: D(12, 4)),
        };
        var rows = GanttLayout.Rows(dated, bySection: true);
        Assert.Equal(new[] { GanttRowKind.Section, GanttRowKind.Task, GanttRowKind.Task, GanttRowKind.Section, GanttRowKind.Task, GanttRowKind.Section, GanttRowKind.Task },
            rows.Select(r => r.Kind).ToArray());
        Assert.Equal(new[] { "企画", "企画", "企画", "開発", "開発", "リリース", "リリース" }, rows.Select(r => r.SectionName).ToArray());
        Assert.Equal(new[] { -1, 0, 1, -1, 2, -1, 3 }, rows.Select(r => r.Index).ToArray());
        Assert.Equal(7 * 28, GanttLayout.TotalHeight(rows));
        for (var i = 1; i < rows.Count; i++) Assert.Equal(rows[i - 1].Bottom, rows[i].Y);      // すき間なく並ぶ
    }

    [Fact] public void Rows_BySection_SectionWithOnlyUndatedTasks_HasNoHeader()
    {
        var (dated, _) = GanttLayout.Split(new[] { Item("a", "企画", due: D(12, 1)), Item("x", "空", null, null), Item("c", "開発", due: D(12, 3)) });
        var rows = GanttLayout.Rows(dated, bySection: true);
        Assert.DoesNotContain(rows, r => r.Kind == GanttRowKind.Section && r.SectionName == "空");
    }

    [Fact] public void Rows_Empty_HasNoHeight()
    {
        var rows = GanttLayout.Rows(Array.Empty<GanttItem>(), bySection: true);
        Assert.Empty(rows);
        Assert.Equal(0, GanttLayout.TotalHeight(rows));
    }

    [Fact] public void Rows_SameSectionNameNonAdjacent_GetsAHeaderEachTime()
    {
        var dated = new[] { Item("a", "A", due: D(12, 1)), Item("b", "B", due: D(12, 2)), Item("c", "A", due: D(12, 3)) };
        Assert.Equal(3, GanttLayout.Rows(dated, true).Count(r => r.Kind == GanttRowKind.Section));
    }

    // ───────── 行の位置 ─────────

    [Fact] public void RowAt_FindsTheRow_AtBoundaries()
    {
        var rows = GanttLayout.Rows(Enumerable.Range(0, 10).Select(i => Item($"t{i}", due: D(12, 1))).ToArray(), false);   // 28 x 10 = 280
        Assert.Equal(0, GanttLayout.RowAt(rows, 0));
        Assert.Equal(0, GanttLayout.RowAt(rows, 27.9));
        Assert.Equal(1, GanttLayout.RowAt(rows, 28));
        Assert.Equal(9, GanttLayout.RowAt(rows, 279.9));
        Assert.Equal(-1, GanttLayout.RowAt(rows, 280));
        Assert.Equal(-1, GanttLayout.RowAt(rows, -1));
        Assert.Equal(-1, GanttLayout.RowAt(Array.Empty<GanttRow>(), 0));
    }

    // ───────── 見えている行(縦) ─────────

    private static IReadOnlyList<GanttRow> Many(int n) =>
        GanttLayout.Rows(Enumerable.Range(0, n).Select(i => Item($"t{i}", due: D(12, 1))).ToArray(), false);

    [Fact] public void VisibleRows_AtTop_CoversTheViewportPlusOverscan()
    {
        var rows = Many(1000);
        var w = GanttLayout.VisibleRows(rows, 0, 280, overscan: 0);       // 280 DIP = ちょうど 10 行
        Assert.Equal(new GanttRowWindow(0, 9), w);
        var w3 = GanttLayout.VisibleRows(rows, 0, 280);                    // 既定の余白 3 行
        Assert.Equal(new GanttRowWindow(0, 12), w3);
    }

    [Fact] public void VisibleRows_Scrolled_ShiftsTheWindow_AndPartialRowsCount()
    {
        var rows = Many(1000);
        var w = GanttLayout.VisibleRows(rows, 100, 100, overscan: 0);      // 100〜200: 行 3(84〜112)〜行 7(196〜224)
        Assert.Equal(new GanttRowWindow(3, 7), w);
    }

    [Fact] public void VisibleRows_NearTheBottom_IsClampedToTheLastRow()
    {
        var rows = Many(1000);                                              // 28,000 DIP
        var w = GanttLayout.VisibleRows(rows, 27_900, 500);
        Assert.Equal(999, w.Last);
        Assert.True(w.First <= 999 && w.First >= 990);
    }

    [Fact] public void VisibleRows_BeyondTheEnd_OrNoRows_OrNoViewport_IsEmpty()
    {
        var rows = Many(10);
        Assert.True(GanttLayout.VisibleRows(rows, 5000, 300).IsEmpty);
        Assert.True(GanttLayout.VisibleRows(Array.Empty<GanttRow>(), 0, 300).IsEmpty);
        Assert.True(GanttLayout.VisibleRows(rows, 0, 0).IsEmpty);
        Assert.Equal(0, GanttLayout.VisibleRows(rows, 5000, 300).Count);
    }

    [Fact] public void VisibleRows_NegativeScroll_IsTreatedAsTop() =>
        Assert.Equal(GanttLayout.VisibleRows(Many(100), 0, 280), GanttLayout.VisibleRows(Many(100), -50, 280));

    [Fact] public void VisibleRows_FewRows_ShowsAllOfThem()
    {
        var w = GanttLayout.VisibleRows(Many(4), 0, 600);
        Assert.Equal(new GanttRowWindow(0, 3), w);
    }

    [Fact] public void VisibleRows_WithSectionRows_CountsThemToo()
    {
        var dated = new[] { Item("a", "A", due: D(12, 1)), Item("b", "A", due: D(12, 1)), Item("c", "B", due: D(12, 1)) };
        var rows = GanttLayout.Rows(dated, true);                           // 見出し A, a, b, 見出し B, c = 5 行
        var w = GanttLayout.VisibleRows(rows, 0, 56, overscan: 0);         // 2 行ぶん
        Assert.Equal(new GanttRowWindow(0, 1), w);
    }

    // ───────── 見えている日(横) ─────────

    private static readonly GanttRange Range = new(D(11, 1), D(12, 31));   // 61 日

    [Fact] public void VisibleDays_AtLeft_AndOverscanStaysInTheRange()
    {
        var w = GanttLayout.VisibleDays(Range, GanttScale.Week, 0, 80, overscan: 0);   // 8 DIP/日: 10 日
        Assert.Equal(new GanttDayWindow(0, 9), w);
        Assert.Equal(new GanttDayWindow(0, 12), GanttLayout.VisibleDays(Range, GanttScale.Week, 0, 80));   // 後ろに 3 日
    }

    [Fact] public void VisibleDays_Scrolled()
    {
        var w = GanttLayout.VisibleDays(Range, GanttScale.Day, 240, 240, overscan: 0);   // 24 DIP/日: 10 日目から 10 日
        Assert.Equal(new GanttDayWindow(10, 19), w);
        Assert.Equal(10, w.Count);
    }

    [Fact] public void VisibleDays_AtRight_IsClampedToTheLastDay()
    {
        var total = GanttRules.TotalWidth(Range, GanttScale.Week);          // 488
        var w = GanttLayout.VisibleDays(Range, GanttScale.Week, total - 80, 80);
        Assert.Equal(Range.Days - 1, w.LastDay);
    }

    [Fact] public void VisibleDays_BeyondTheEnd_OrNoViewport_IsEmpty()
    {
        Assert.Equal(0, GanttLayout.VisibleDays(Range, GanttScale.Week, 10_000, 80).Count);
        Assert.Equal(0, GanttLayout.VisibleDays(Range, GanttScale.Week, 0, 0).Count);
    }

    [Fact] public void VisibleDays_MonthScale_ShowsManyDays()
    {
        var w = GanttLayout.VisibleDays(Range, GanttScale.Month, 0, 300, overscan: 0);   // 3 DIP/日 → 100 日だが範囲は 61 日
        Assert.Equal(new GanttDayWindow(0, 60), w);
    }

    // ───────── 今日 ─────────

    [Fact] public void TodayLineX_IsTheCenterOfTheTodayColumn()
    {
        // 11/25 は範囲の最初(11/1)から 24 日目
        Assert.Equal(24 * 8 + 4, GanttLayout.TodayLineX(Range, Today, GanttScale.Week));
        Assert.Equal(24 * 24 + 12, GanttLayout.TodayLineX(Range, Today, GanttScale.Day));
        Assert.Null(GanttLayout.TodayLineX(Range, new DateTime(2027, 1, 5), GanttScale.Week));
    }

    [Fact] public void ScrollToToday_PutsTodayAQuarterFromTheLeft()
    {
        var x = GanttLayout.ScrollToToday(Range, Today, GanttScale.Day, 400);          // 今日の中央 = 588 → 588 − 100
        Assert.Equal(24 * 24 + 12 - 100, x);
    }

    [Fact] public void ScrollToToday_ClampsToTheEnds()
    {
        // 範囲の最初の日が今日: 負にならず 0
        var r0 = new GanttRange(Today, Today.AddDays(60));
        Assert.Equal(0, GanttLayout.ScrollToToday(r0, Today, GanttScale.Week, 400));
        // 範囲の最後の日が今日: 時間軸の幅 − ビューポートの幅 を超えない
        var r1 = new GanttRange(Today.AddDays(-60), Today);
        Assert.Equal(GanttRules.TotalWidth(r1, GanttScale.Week) - 400, GanttLayout.ScrollToToday(r1, Today, GanttScale.Week, 400));
        // 時間軸がビューポートより狭い: 0
        Assert.Equal(0, GanttLayout.ScrollToToday(new GanttRange(Today, Today.AddDays(5)), Today, GanttScale.Month, 800));
    }

    // ───────── 性能 ─────────

    [Fact] public void FiveThousandItems_RowsAndWindows_AreFast()
    {
        var items = Enumerable.Range(0, 5000).Select(i => Item($"t{i}", $"S{i / 50}", D(11, 1).AddDays(i % 40), D(11, 1).AddDays(i % 40 + 3))).ToArray();
        var sw = Stopwatch.StartNew();
        var (dated, _) = GanttLayout.Split(items);
        var rows = GanttLayout.Rows(dated, bySection: true);
        var windows = 0;
        for (var y = 0.0; y < GanttLayout.TotalHeight(rows); y += 137) windows += GanttLayout.VisibleRows(rows, y, 600).Count;     // スクロールを模す
        sw.Stop();

        Assert.Equal(5000 + 100, rows.Count);                               // 見出し 100 行
        Assert.True(windows > 0);
        Assert.True(sw.ElapsedMilliseconds < 500, $"計算に {sw.ElapsedMilliseconds} ms かかった(上限 500 ms)");
        // 見える範囲だけを描く: ビューポート 600 DIP ≒ 22 行 + 余白 6 行
        Assert.True(GanttLayout.VisibleRows(rows, 70_000, 600).Count <= 30);
    }
}
