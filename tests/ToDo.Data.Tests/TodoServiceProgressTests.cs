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
}
