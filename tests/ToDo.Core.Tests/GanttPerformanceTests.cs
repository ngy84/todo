using System.Diagnostics;
using ToDo.Core;
using Xunit.Abstractions;

namespace ToDo.Core.Tests;

/// <summary>
/// ガントの計算の性能(M14 G5。仕様 6 章・V-123)。5,000 件のバーで、行の組み立て・範囲・見えている行と日・当たり判定が速いこと。
/// 画面の描画は含まない(描画は見えている行と日だけなので、件数にほぼ依存しない)。閾値は環境差を見込んだ緩い値(退行の検出用)。
/// </summary>
public sealed class GanttPerformanceTests
{
    private const int Count = 5_000;
    private readonly ITestOutputHelper _out;
    public GanttPerformanceTests(ITestOutputHelper output) => _out = output;

    private static List<GanttItem> Items()
    {
        var baseDay = new DateTime(2026, 1, 1);
        var list = new List<GanttItem>(Count);
        for (var i = 0; i < Count; i++)
        {
            var start = baseDay.AddDays(i % 300);
            var due = start.AddDays(1 + i % 20);
            list.Add((i % 10) switch
            {
                0 => new GanttItem(Guid.NewGuid(), $"T{i}", $"S{i % 7}", null, null, false, false, null, "未着手"),   // 日付なし
                1 => new GanttItem(Guid.NewGuid(), $"T{i}", $"S{i % 7}", null, due, false, false, null, "未着手"),    // ◆
                2 => new GanttItem(Guid.NewGuid(), $"T{i}", $"S{i % 7}", start, null, false, false, null, "未着手"),  // ▶
                _ => new GanttItem(Guid.NewGuid(), $"T{i}", $"S{i % 7}", start, due, i % 5 == 0, false, null, "未着手"),
            });
        }
        return list;
    }

    [Fact]
    public void Gantt_5000_bars_layout_and_hit_test_are_fast()
    {
        var items = Items();
        var sw = Stopwatch.StartNew();

        var (dated, undated) = GanttLayout.Split(items);
        foreach (var bySection in new[] { false, true })
        {
            var rows = GanttLayout.Rows(dated, bySection);
            var range = GanttRules.Range(dated.Select(i => (i.Start, i.Due)), new DateTime(2026, 6, 1));
            foreach (var scale in new[] { GanttScale.Day, GanttScale.Week, GanttScale.Month })
            {
                var fit = GanttRules.FitScale(range, scale);
                var days = GanttLayout.VisibleDays(range, fit, 0, 1200);
                Assert.True(days.LastDay >= days.FirstDay);
                // スクロールしながら、見えている行を求めて、バーの位置と当たり判定を計算する(描画 1 回ぶんを 200 回)
                for (var step = 0; step < 200; step++)
                {
                    var y = step * 400.0 % Math.Max(1, GanttLayout.TotalHeight(rows));
                    var win = GanttLayout.VisibleRows(rows, y, 700);
                    for (var r = win.First; r <= win.Last && !win.IsEmpty; r++)
                    {
                        if (rows[r].Kind != GanttRowKind.Task) continue;
                        var item = dated[rows[r].Index];
                        var rect = GanttRules.Rect(range, GanttRules.Bar(item.Start, item.Due), fit);
                        if (rect is { } rc) GanttHitTest.Test(rows, dated, range, fit, rc.X + 1, rows[r].Y + 8);
                    }
                }
            }
        }

        sw.Stop();
        _out.WriteLine($"ガント 5,000 件(日付なし {undated.Count} 件): 行・範囲・見えている行と日・当たり判定の計算 {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2), $"遅すぎる: {sw.ElapsedMilliseconds} ms");
    }
}
