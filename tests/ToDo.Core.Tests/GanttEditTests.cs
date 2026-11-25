using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>ガントの日付の編集(M14 G4。D-033)。</summary>
public class GanttEditTests
{
    private static DateTime D(int m, int d) => new(2026, m, d);

    // ───────── 完了・スナップ ─────────

    [Fact] public void CanEdit_NotForDoneTasks()
    {
        Assert.True(GanttEdit.CanEdit(false));
        Assert.False(GanttEdit.CanEdit(true));
    }

    [Theory]
    [InlineData(0, GanttScale.Week, 0)]
    [InlineData(3.9, GanttScale.Week, 0)]      // 8 DIP/日: 半日(4)未満は動かない
    [InlineData(4, GanttScale.Week, 1)]        // ちょうど半日は遠い方へ
    [InlineData(11.9, GanttScale.Week, 1)]
    [InlineData(12, GanttScale.Week, 2)]
    [InlineData(-4, GanttScale.Week, -1)]
    [InlineData(-3.9, GanttScale.Week, 0)]
    [InlineData(-100, GanttScale.Week, -13)]   // -12.5 → -13(遠い方へ)
    [InlineData(48, GanttScale.Day, 2)]        // 24 DIP/日
    [InlineData(9, GanttScale.Month, 3)]       // 3 DIP/日
    public void DaysForDelta_SnapsToTheNearestDay(double dx, GanttScale scale, int expected) =>
        Assert.Equal(expected, GanttEdit.DaysForDelta(dx, scale));

    // ───────── 移動 ─────────

    [Fact] public void MoveBy_Span_ShiftsBothByTheSameDays()
    {
        var r = GanttEdit.MoveBy(D(12, 1), D(12, 10), 3);
        Assert.Equal(new GanttDates(D(12, 4), D(12, 13)), r);
    }

    [Fact] public void MoveBy_KeepsTheDueTime()
    {
        var r = GanttEdit.MoveBy(D(12, 1), D(12, 10).AddHours(17), -2);
        Assert.Equal(D(11, 29), r.Start);                               // 月またぎ
        Assert.Equal(D(12, 8).AddHours(17), r.Due);
    }

    [Fact] public void MoveBy_DueOnly_And_StartOnly_MoveTheOneThatExists()
    {
        Assert.Equal(new GanttDates(null, D(12, 11)), GanttEdit.MoveBy(null, D(12, 10), 1));
        Assert.Equal(new GanttDates(D(12, 2), null), GanttEdit.MoveBy(D(12, 1), null, 1));
        Assert.Equal(new GanttDates(null, null), GanttEdit.MoveBy(null, null, 5));
    }

    [Fact] public void MoveBy_ZeroDays_IsUnchanged_AndStartBecomesDateOnly() =>
        Assert.Equal(new GanttDates(D(12, 1), D(12, 10)), GanttEdit.MoveBy(D(12, 1).AddHours(5), D(12, 10), 0));

    [Fact] public void MoveBy_AcrossTheLeapDay()
    {
        var r = GanttEdit.MoveBy(new DateTime(2028, 2, 27), new DateTime(2028, 2, 28), 2);
        Assert.Equal(new GanttDates(new DateTime(2028, 2, 29), new DateTime(2028, 3, 1)), r);
    }

    // ───────── 左端(開始日) ─────────

    [Fact] public void ResizeStart_MovesTheStart_KeepingTheDue()
    {
        var r = GanttEdit.ResizeStart(D(12, 1), D(12, 10), D(11, 28));
        Assert.Equal(new GanttDates(D(11, 28), D(12, 10)), r);
    }

    [Fact] public void ResizeStart_PastTheDue_StopsAtTheDueDay()
    {
        var r = GanttEdit.ResizeStart(D(12, 1), D(12, 10).AddHours(17), D(12, 20));
        Assert.Equal(D(12, 10), r.Start);                               // 期限の日で止まる(期限は動かさない)
        Assert.Equal(D(12, 10).AddHours(17), r.Due);
    }

    [Fact] public void ResizeStart_OnDueOnly_CreatesASpan()
    {
        var r = GanttEdit.ResizeStart(null, D(12, 10), D(12, 7).AddHours(14));
        Assert.Equal(new GanttDates(D(12, 7), D(12, 10)), r);
    }

    [Fact] public void ResizeStart_OnStartOnly_JustMovesIt() =>
        Assert.Equal(new GanttDates(D(12, 5), null), GanttEdit.ResizeStart(D(12, 1), null, D(12, 5)));

    // ───────── 右端(期限) ─────────

    [Fact] public void ResizeEnd_MovesTheDue_KeepingTheStart() =>
        Assert.Equal(new GanttDates(D(12, 1), D(12, 14)), GanttEdit.ResizeEnd(D(12, 1), D(12, 10), D(12, 14)));

    [Fact] public void ResizeEnd_KeepsTheDueTime() =>
        Assert.Equal(D(12, 14).AddHours(17), GanttEdit.ResizeEnd(D(12, 1), D(12, 10).AddHours(17), D(12, 14)).Due);

    [Fact] public void ResizeEnd_BeforeTheStart_StopsAtTheStartDay()
    {
        var r = GanttEdit.ResizeEnd(D(12, 5), D(12, 10), D(12, 1));
        Assert.Equal(new GanttDates(D(12, 5), D(12, 5)), r);            // 開始日で止まる(開始日は動かさない)
    }

    [Fact] public void ResizeEnd_OnStartOnly_CreatesASpan() =>
        Assert.Equal(new GanttDates(D(12, 1), D(12, 6)), GanttEdit.ResizeEnd(D(12, 1), null, D(12, 6).AddHours(9)));

    [Fact] public void ResizeEnd_OnDueOnly_JustMovesIt() =>
        Assert.Equal(new GanttDates(null, D(12, 12)), GanttEdit.ResizeEnd(null, D(12, 10), D(12, 12)));

    // ───────── キーボード ─────────

    [Fact] public void ResizeEndBy_MovesTheDueByDays()
    {
        Assert.Equal(D(12, 11), GanttEdit.ResizeEndBy(D(12, 1), D(12, 10), 1).Due);
        Assert.Equal(D(12, 9), GanttEdit.ResizeEndBy(D(12, 1), D(12, 10), -1).Due);
    }

    [Fact] public void ResizeEndBy_CannotGoBeforeTheStart() =>
        Assert.Equal(D(12, 10), GanttEdit.ResizeEndBy(D(12, 10), D(12, 10), -1).Due);

    [Fact] public void ResizeEndBy_OnStartOnly_CreatesTheDueFromTheStart()
    {
        Assert.Equal(new GanttDates(D(12, 1), D(12, 2)), GanttEdit.ResizeEndBy(D(12, 1), null, 1));
        Assert.Equal(new GanttDates(D(12, 1), D(12, 1)), GanttEdit.ResizeEndBy(D(12, 1), null, -1));   // 開始日より前にはならない
    }

    [Fact] public void ResizeEndBy_WithoutAnyDate_IsUnchanged() =>
        Assert.Equal(new GanttDates(null, null), GanttEdit.ResizeEndBy(null, null, 1));

    // ───────── ツールチップ ─────────

    [Fact] public void DragLabel_Formats()
    {
        Assert.Equal("2026/12/1(火) 〜 2026/12/10(木)", GanttEdit.DragLabel(D(12, 1), D(12, 10).AddHours(17)));
        Assert.Equal("2026/12/1(火) 〜", GanttEdit.DragLabel(D(12, 1), null));
        Assert.Equal("〜 2026/12/10(木)", GanttEdit.DragLabel(null, D(12, 10)));
        Assert.Equal("", GanttEdit.DragLabel(null, null));
    }

    // ───────── 結果は常に「開始日 ≦ 期限」(Normalize を通しても動かない) ─────────

    [Fact] public void EveryResult_KeepsStartOnOrBeforeDue_AndIsStableUnderNormalize()
    {
        var rnd = new Random(7);
        DateTime? Pick(bool allowNull) => allowNull && rnd.Next(4) == 0 ? null : D(12, 1).AddDays(rnd.Next(0, 20)).AddHours(rnd.Next(0, 24));
        for (var n = 0; n < 5000; n++)
        {
            var start = Pick(true);
            var due = Pick(true);
            if (start is { } s0 && due is { } d0 && s0.Date > d0.Date) start = d0.Date;     // 入力は整合した組
            var target = D(11, 20).AddDays(rnd.Next(0, 50));
            var days = rnd.Next(-30, 31);

            foreach (var r in new[]
            {
                GanttEdit.MoveBy(start, due, days),
                GanttEdit.ResizeStart(start, due, target),
                GanttEdit.ResizeEnd(start, due, target),
                GanttEdit.ResizeEndBy(start, due, rnd.Next(-3, 4)),
            })
            {
                if (r.Start is { } s && r.Due is { } d) Assert.True(s.Date <= d.Date, $"開始日 {s} が期限 {d} より後");
                var normalized = TaskDateRules.Normalize(r.Start, r.Due, DateEdited.Start);
                Assert.Equal(DateAdjustment.None, normalized.Adjusted);
                Assert.Equal(r.Due, normalized.Due);
            }
        }
    }
}
