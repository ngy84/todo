using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>今日の消化状況の集計(M13。D-030)。</summary>
public partial class TodoService
{
    /// <summary>
    /// 「今日」ビューの対象(期限が今日 ∪ 今日のタスク。<see cref="TodayRules"/>)の件数と、そのうち完了した件数。
    /// 完了を隠していても数える(進捗は完了を含めた分母が要るため)。
    /// </summary>
    public async Task<TodayProgress> GetTodayProgressAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var q = ApplyFilter(db.Tasks.AsNoTracking(), new TaskFilter { View = SmartView.Today, HideDone = false });
        var isDone = await q.Select(t => t.Status!.Kind == StatusKind.Done).ToListAsync();
        return TodayProgressRules.Compute(isDone);
    }

    /// <summary>直近の日数(今日を含む。古い日から今日の順)の、ローカル日付ごとの完了数。完了日時(<c>CompletedAt</c>)で数える。</summary>
    public async Task<IReadOnlyList<DayCount>> GetDailyCompletedAsync(int days = TodayProgressRules.DefaultDays)
    {
        var localNow = _localNow();
        var offset = localNow - _now();                         // ローカル = UTC + offset
        var startUtc = localNow.Date.AddDays(-(days - 1)) - offset;   // 範囲の最初の日のローカル 0 時に当たる UTC
        await using var db = await _factory.CreateDbContextAsync();
        var completed = await db.Tasks.AsNoTracking()
            .Where(t => t.CompletedAt != null && t.CompletedAt >= startUtc && t.Status!.Kind == StatusKind.Done)
            .Select(t => t.CompletedAt!.Value).ToListAsync();
        return TodayProgressRules.LastDays(completed.Select(c => c + offset), localNow, days);
    }

    /// <summary>
    /// 期間(<paramref name="from"/>〜<paramref name="to"/>。ローカル日付、両端を含む)の、日ごとの完了数(ヒートマップ。D-031)。
    /// 完了日時(<c>CompletedAt</c>)のローカル日付で数え、いま完了のタスクだけが入る(D-030)。件数のある日だけを返す。
    /// </summary>
    public async Task<IReadOnlyDictionary<DateTime, int>> GetCompletedCountsAsync(DateTime from, DateTime to)
    {
        var offset = _localNow() - _now();                      // ローカル = UTC + offset
        var fromUtc = from.Date - offset;                        // 最初の日のローカル 0 時に当たる UTC
        var toUtc = to.Date.AddDays(1) - offset;                 // 最後の日の翌日のローカル 0 時に当たる UTC(含まない)
        await using var db = await _factory.CreateDbContextAsync();
        var completed = await db.Tasks.AsNoTracking()
            .Where(t => t.CompletedAt != null && t.CompletedAt >= fromUtc && t.CompletedAt < toUtc && t.Status!.Kind == StatusKind.Done)
            .Select(t => t.CompletedAt!.Value).ToListAsync();
        return HeatmapRules.CountByDay(completed.Select(c => c + offset), from, to);
    }

    /// <summary>
    /// 期間の、日ごとの予定作業数(ヒートマップ。D-031): 期限がその日のタスク ∪ 今日のタスクに設定した日(<c>TodayOn</c>)がその日のタスク。
    /// 同じタスクは同じ日に 1 件(完了を含む)。期限・設定日はローカル日付のまま保持しているので変換しない(D-015)。件数のある日だけを返す。
    /// </summary>
    public async Task<IReadOnlyDictionary<DateTime, int>> GetPlannedCountsAsync(DateTime from, DateTime to)
    {
        var f = from.Date;
        var t1 = to.Date.AddDays(1);
        await using var db = await _factory.CreateDbContextAsync();
        var tasks = await db.Tasks.AsNoTracking()
            .Where(t => (t.DueDate != null && t.DueDate >= f && t.DueDate < t1) || (t.TodayOn != null && t.TodayOn >= f && t.TodayOn < t1))
            .Select(t => new { t.DueDate, t.TodayOn }).ToListAsync();
        return HeatmapRules.CountPlanned(tasks.Select(t => (t.DueDate, t.TodayOn)), from, to);
    }
}
