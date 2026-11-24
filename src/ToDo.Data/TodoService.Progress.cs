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
}
