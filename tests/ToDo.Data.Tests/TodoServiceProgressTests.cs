using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.13.0: 今日の消化状況の集計(M13。D-030)。</summary>
public sealed class TodoServiceProgressTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // ローカル = UTC + 9 時間(固定)。ローカル 2026-11-24 12:00 から始める。
    private DateTime _utc = new(2026, 11, 24, 3, 0, 0, DateTimeKind.Utc);
    private DateTime Local => DateTime.SpecifyKind(_utc.AddHours(9), DateTimeKind.Unspecified);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly TodoService _svc;

    public TodoServiceProgressTests()
    {
        _conn.Open();
        var factory = new Factory(_conn);
        using (var db = factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private void AdvanceHours(double h) => _utc = _utc.AddHours(h);

    [Fact]
    public async Task Progress_IsZero_WhenNothing()
    {
        var p = await _svc.GetTodayProgressAsync();
        Assert.Equal(new TodayProgress(0, 0), p);
    }

    [Fact]
    public async Task Progress_CountsDueToday_AndMarked_NotOverdueOrFuture()
    {
        var a = await _svc.CreateInboxTaskAsync("a", today: true);     // 今日のタスク
        var b = await _svc.CreateInboxTaskAsync("b", today: false);
        await _svc.SetDueAsync(b.Id, Local.Date, false);               // 期限が今日
        var c = await _svc.CreateInboxTaskAsync("c", today: false);
        await _svc.SetDueAsync(c.Id, Local.Date.AddDays(-1), false);   // 期限切れ: 対象外
        var d = await _svc.CreateInboxTaskAsync("d", today: false);
        await _svc.SetDueAsync(d.Id, Local.Date.AddDays(1), false);    // 明日: 対象外
        await _svc.CreateInboxTaskAsync("e", today: false);            // 何も無い: 対象外

        Assert.Equal(new TodayProgress(2, 0), await _svc.GetTodayProgressAsync());

        await _svc.CompleteTaskAsync(a.Id);
        Assert.Equal(new TodayProgress(2, 1), await _svc.GetTodayProgressAsync());
        await _svc.CompleteTaskAsync(b.Id);
        Assert.Equal(new TodayProgress(2, 2), await _svc.GetTodayProgressAsync());
        await _svc.ReopenTaskAsync(b.Id);
        Assert.Equal(new TodayProgress(2, 1), await _svc.GetTodayProgressAsync());
    }

    [Fact]
    public async Task Progress_ResetsNextDay_ForCompletedMarkedTask_ButCarriesOverOpenOne()
    {
        var done = await _svc.CreateInboxTaskAsync("done", today: true);
        await _svc.CreateInboxTaskAsync("open", today: true);
        await _svc.CompleteTaskAsync(done.Id);
        Assert.Equal(new TodayProgress(2, 1), await _svc.GetTodayProgressAsync());

        AdvanceHours(24);     // 翌日: 完了済みは消え、未完了は持ち越し
        Assert.Equal(new TodayProgress(1, 0), await _svc.GetTodayProgressAsync());
    }

    [Fact]
    public async Task Progress_IncludesDone_EvenWhenHideDoneIsOn()
    {
        // 進捗は表示の「完了を隠す」に関係なく、完了を含めて数える(GetTodayProgressAsync は絞り込みを受け取らない)
        var a = await _svc.CreateInboxTaskAsync("a", today: true);
        await _svc.CompleteTaskAsync(a.Id);
        Assert.Equal(1, (await _svc.GetTodayProgressAsync()).Total);
    }

    [Fact]
    public async Task Daily_Returns7Days_WithZerosForEmptyDays()
    {
        var days = await _svc.GetDailyCompletedAsync();
        Assert.Equal(7, days.Count);
        Assert.Equal(new DateTime(2026, 11, 18), days[0].Date);
        Assert.Equal(new DateTime(2026, 11, 24), days[6].Date);
        Assert.All(days, d => Assert.Equal(0, d.Count));
    }

    [Fact]
    public async Task Daily_CountsCompletionsByLocalDay_AcrossDays()
    {
        var t1 = await _svc.CreateInboxTaskAsync("t1", today: false);
        var t2 = await _svc.CreateInboxTaskAsync("t2", today: false);
        var t3 = await _svc.CreateInboxTaskAsync("t3", today: false);
        await _svc.CompleteTaskAsync(t1.Id);            // 11/24 12:00
        AdvanceHours(-24);
        await _svc.CompleteTaskAsync(t2.Id);            // 11/23 12:00
        AdvanceHours(-24 * 8);
        await _svc.CompleteTaskAsync(t3.Id);            // 11/15: 範囲外
        AdvanceHours(24 * 9);                           // 11/24 に戻す

        var days = await _svc.GetDailyCompletedAsync();
        Assert.Equal(new[] { 0, 0, 0, 0, 0, 1, 1 }, days.Select(d => d.Count).ToArray());
    }

    [Fact]
    public async Task Daily_UsesLocalMidnight_NotUtc()
    {
        // ローカル 11/24 00:30 に完了(UTC では 11/23 15:30)→ ローカルでは今日に数える
        var t = await _svc.CreateInboxTaskAsync("t", today: false);
        _utc = new DateTime(2026, 11, 23, 15, 30, 0, DateTimeKind.Utc);
        await _svc.CompleteTaskAsync(t.Id);
        var days = await _svc.GetDailyCompletedAsync();
        Assert.Equal(1, days[6].Count);
        Assert.Equal(0, days[5].Count);
    }

    [Fact]
    public async Task Daily_DropsReopenedAndDeletedTasks()
    {
        var t1 = await _svc.CreateInboxTaskAsync("t1", today: false);
        var t2 = await _svc.CreateInboxTaskAsync("t2", today: false);
        await _svc.CompleteTaskAsync(t1.Id);
        await _svc.CompleteTaskAsync(t2.Id);
        await _svc.ReopenTaskAsync(t1.Id);
        Assert.Equal(1, (await _svc.GetDailyCompletedAsync())[6].Count);
        await _svc.DeleteTaskAsync(t2.Id);
        Assert.Equal(0, (await _svc.GetDailyCompletedAsync())[6].Count);
    }

    // ───────── ヒートマップ(M16。D-031) ─────────

    [Fact]
    public async Task CompletedCounts_ByLocalDay_InsideRangeOnly_IncludingBoundaryDays()
    {
        var a = await _svc.CreateInboxTaskAsync("a", today: false);
        var b = await _svc.CreateInboxTaskAsync("b", today: false);
        var c = await _svc.CreateInboxTaskAsync("c", today: false);
        var d = await _svc.CreateInboxTaskAsync("d", today: false);
        var e = await _svc.CreateInboxTaskAsync("e", today: false);

        // ローカル = UTC + 9。ローカル 11/24 00:00:30(= UTC 11/23 15:00:30)に a、23:59:30 に b、11/10 12:00 に c、11/9 23:59 に d(範囲外)、11/25 0:00:10 に e(範囲外)
        _utc = new DateTime(2026, 11, 23, 15, 0, 30, DateTimeKind.Utc); await _svc.CompleteTaskAsync(a.Id);
        _utc = new DateTime(2026, 11, 24, 14, 59, 30, DateTimeKind.Utc); await _svc.CompleteTaskAsync(b.Id);
        _utc = new DateTime(2026, 11, 10, 3, 0, 0, DateTimeKind.Utc); await _svc.CompleteTaskAsync(c.Id);
        _utc = new DateTime(2026, 11, 9, 14, 59, 0, DateTimeKind.Utc); await _svc.CompleteTaskAsync(d.Id);
        _utc = new DateTime(2026, 11, 24, 15, 0, 10, DateTimeKind.Utc); await _svc.CompleteTaskAsync(e.Id);
        _utc = new DateTime(2026, 11, 24, 3, 0, 0, DateTimeKind.Utc);   // 現在: ローカル 11/24 12:00

        var m = await _svc.GetCompletedCountsAsync(new DateTime(2026, 11, 10), new DateTime(2026, 11, 24));
        Assert.Equal(2, m[new DateTime(2026, 11, 24)]);
        Assert.Equal(1, m[new DateTime(2026, 11, 10)]);
        Assert.Equal(2, m.Count);
    }

    [Fact]
    public async Task CompletedCounts_DropReopenedAndDeleted()
    {
        var t1 = await _svc.CreateInboxTaskAsync("t1", today: false);
        var t2 = await _svc.CreateInboxTaskAsync("t2", today: false);
        await _svc.CompleteTaskAsync(t1.Id);
        await _svc.CompleteTaskAsync(t2.Id);
        await _svc.ReopenTaskAsync(t1.Id);
        var day = Local.Date;
        Assert.Equal(1, (await _svc.GetCompletedCountsAsync(day, day))[day]);
        await _svc.DeleteTaskAsync(t2.Id);
        Assert.Empty(await _svc.GetCompletedCountsAsync(day, day));
    }

    [Fact]
    public async Task PlannedCounts_UnionOfDueAndTodayOn_SameTaskOncePerDay_AndIncludesDone()
    {
        var day = Local.Date;   // 11/24
        var due = await _svc.CreateInboxTaskAsync("due", today: false);
        await _svc.SetDueAsync(due.Id, day.AddHours(9), true);                  // 期限(時刻つき)
        var mark = await _svc.CreateInboxTaskAsync("mark", today: true);        // 今日のタスク(設定日 = 今日)
        var both = await _svc.CreateInboxTaskAsync("both", today: true);
        await _svc.SetDueAsync(both.Id, day, false);                            // 期限 = 設定日 → 1 件
        var split = await _svc.CreateInboxTaskAsync("split", today: true);
        await _svc.SetDueAsync(split.Id, day.AddDays(3), false);                // 設定日は今日、期限は 3 日後 → 両方の日に 1 件
        var done = await _svc.CreateInboxTaskAsync("done", today: false);
        await _svc.SetDueAsync(done.Id, day, false);
        await _svc.CompleteTaskAsync(done.Id);                                  // 完了しても予定に数える
        await _svc.CreateInboxTaskAsync("none", today: false);                  // 期限も設定日も無い
        var old = await _svc.CreateInboxTaskAsync("old", today: false);
        await _svc.SetDueAsync(old.Id, day.AddDays(-40), false);                // 範囲外

        var m = await _svc.GetPlannedCountsAsync(day.AddDays(-7), day.AddDays(28));
        Assert.Equal(5, m[day]);                 // due + mark + both + split(設定日) + done
        Assert.Equal(1, m[day.AddDays(3)]);      // split(期限)
        Assert.Equal(2, m.Count);
        _ = mark;
    }

    [Fact]
    public async Task PlannedCounts_IncludeFutureDays_AndRespectTheEnds()
    {
        var day = Local.Date;
        foreach (var offset in new[] { -8, -7, 0, 28, 29 })
        {
            var t = await _svc.CreateInboxTaskAsync($"t{offset}", today: false);
            await _svc.SetDueAsync(t.Id, day.AddDays(offset), false);
        }
        var m = await _svc.GetPlannedCountsAsync(day.AddDays(-7), day.AddDays(28));
        Assert.Equal(new[] { day.AddDays(-7), day, day.AddDays(28) }, m.Keys.OrderBy(x => x).ToArray());
    }

    // ───────── 日付での絞り込み(D-032) ─────────

    private async Task<List<string>> Titles(TaskFilter f) =>
        (await _svc.QueryTasksAsync(f)).Select(t => t.Title).OrderBy(x => x).ToList();

    [Fact]
    public async Task CompletedOn_ReturnsOnlyTasksCompletedThatLocalDay_AndMatchesTheHeatmapCount()
    {
        var a = await _svc.CreateInboxTaskAsync("a", today: false);
        var b = await _svc.CreateInboxTaskAsync("b", today: false);
        var c = await _svc.CreateInboxTaskAsync("c", today: false);
        var d = await _svc.CreateInboxTaskAsync("d", today: false);
        // ローカル = UTC + 9。ローカル 11/24 00:00:30 に a、23:59:30 に b、11/23 23:59 に c、11/25 00:00:10 に d
        _utc = new DateTime(2026, 11, 23, 15, 0, 30, DateTimeKind.Utc); await _svc.CompleteTaskAsync(a.Id);
        _utc = new DateTime(2026, 11, 24, 14, 59, 30, DateTimeKind.Utc); await _svc.CompleteTaskAsync(b.Id);
        _utc = new DateTime(2026, 11, 23, 14, 59, 0, DateTimeKind.Utc); await _svc.CompleteTaskAsync(c.Id);
        _utc = new DateTime(2026, 11, 24, 15, 0, 10, DateTimeKind.Utc); await _svc.CompleteTaskAsync(d.Id);
        _utc = new DateTime(2026, 11, 24, 3, 0, 0, DateTimeKind.Utc);   // 現在: ローカル 11/24 12:00

        var day = new DateTime(2026, 11, 24);
        Assert.Equal(new List<string> { "a", "b" }, await Titles(new TaskFilter { CompletedOn = day }));
        var counts = await _svc.GetCompletedCountsAsync(day, day);
        Assert.Equal(2, counts[day]);                                              // ヒートマップの件数と一覧が一致する
        Assert.Equal(new List<string> { "c" }, await Titles(new TaskFilter { CompletedOn = day.AddDays(-1) }));
        Assert.Empty(await Titles(new TaskFilter { CompletedOn = day.AddDays(5) }));
    }

    [Fact]
    public async Task CompletedOn_ExcludesReopened_AndIgnoresHideDone()
    {
        var a = await _svc.CreateInboxTaskAsync("a", today: false);
        var b = await _svc.CreateInboxTaskAsync("b", today: false);
        await _svc.CompleteTaskAsync(a.Id);
        await _svc.CompleteTaskAsync(b.Id);
        await _svc.ReopenTaskAsync(b.Id);
        var day = Local.Date;
        Assert.Equal(new List<string> { "a" }, await Titles(new TaskFilter { CompletedOn = day }));
    }

    [Fact]
    public async Task PlannedOn_UnionOfDueAndTodayOn_IncludesDone_AndMatchesTheHeatmapCount()
    {
        var day = Local.Date;
        var due = await _svc.CreateInboxTaskAsync("due", today: false);
        await _svc.SetDueAsync(due.Id, day.AddHours(9), true);
        await _svc.CreateInboxTaskAsync("mark", today: true);
        var both = await _svc.CreateInboxTaskAsync("both", today: true);
        await _svc.SetDueAsync(both.Id, day, false);
        var split = await _svc.CreateInboxTaskAsync("split", today: true);
        await _svc.SetDueAsync(split.Id, day.AddDays(3), false);
        var done = await _svc.CreateInboxTaskAsync("done", today: false);
        await _svc.SetDueAsync(done.Id, day, false);
        await _svc.CompleteTaskAsync(done.Id);
        await _svc.CreateInboxTaskAsync("none", today: false);

        Assert.Equal(new List<string> { "both", "done", "due", "mark", "split" }, await Titles(new TaskFilter { PlannedOn = day }));
        Assert.Equal(5, (await _svc.GetPlannedCountsAsync(day, day))[day]);        // ヒートマップの件数と一覧が一致する
        Assert.Equal(new List<string> { "split" }, await Titles(new TaskFilter { PlannedOn = day.AddDays(3) }));
        Assert.Empty(await Titles(new TaskFilter { PlannedOn = day.AddDays(1) }));
    }

    [Fact]
    public async Task DayFilter_CombinesWithKeyword()
    {
        var a = await _svc.CreateInboxTaskAsync("apple", today: false);
        var b = await _svc.CreateInboxTaskAsync("banana", today: false);
        await _svc.CompleteTaskAsync(a.Id);
        await _svc.CompleteTaskAsync(b.Id);
        Assert.Equal(new List<string> { "apple" }, await Titles(new TaskFilter { CompletedOn = Local.Date, Keyword = "app" }));
    }
}
