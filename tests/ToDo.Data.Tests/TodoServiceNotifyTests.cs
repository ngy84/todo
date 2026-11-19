using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.5.0: 通知日時・スヌーズ・見逃し・設定。</summary>
public sealed class TodoServiceNotifyTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // 固定の「今」(UTC)。ローカル時刻の「今日」は Now をローカルへ変換した日。
    private static readonly DateTime NowUtc = new(2026, 6, 15, 3, 0, 0, DateTimeKind.Utc);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceNotifyTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => NowUtc, localNow: () => NotifyRules.ToLocal(NowUtc));
    }

    public void Dispose() => _conn.Dispose();

    private async Task<(Group g, Section s)> NewSection(string name = "G")
    {
        var g = await _svc.CreateGroupAsync(name);
        return (g, g.Sections.Single());
    }

    private static DateTime Utc(int h, int m = 0) => new(2026, 6, 15, h, m, 0, DateTimeKind.Utc);

    // ───────── 通知日時の設定・取得 ─────────

    [Fact]
    public async Task Pending_ReturnsOnlyDueAndUnnotified_OldestFirst()
    {
        var (_, s) = await NewSection();
        var past1 = await _svc.CreateTaskAsync(s.Id, "past1");
        var past2 = await _svc.CreateTaskAsync(s.Id, "past2");
        var future = await _svc.CreateTaskAsync(s.Id, "future");
        var none = await _svc.CreateTaskAsync(s.Id, "none");
        await _svc.SetNotifyAtAsync(past1.Id, Utc(2, 0));
        await _svc.SetNotifyAtAsync(past2.Id, Utc(1, 0));
        await _svc.SetNotifyAtAsync(future.Id, Utc(5, 0));

        var pending = await _svc.GetPendingNotificationsAsync(NowUtc);

        Assert.Equal(new[] { "past2", "past1" }, pending.Select(p => p.Title));
    }

    [Fact]
    public async Task Pending_BoundaryIsInclusive()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetNotifyAtAsync(t.Id, NowUtc);
        Assert.Single(await _svc.GetPendingNotificationsAsync(NowUtc));
    }

    [Fact]
    public async Task MarkNotified_RemovesFromPending_AndResettingNotifyAtBringsItBack()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetNotifyAtAsync(t.Id, Utc(1));

        await _svc.MarkNotifiedAsync(new[] { t.Id }, NowUtc);
        Assert.Empty(await _svc.GetPendingNotificationsAsync(NowUtc));
        Assert.NotNull((await _svc.GetTaskAsync(t.Id))!.NotifiedAt);

        await _svc.SetNotifyAtAsync(t.Id, Utc(2));                       // 通知日時の変更で再び対象に
        Assert.Single(await _svc.GetPendingNotificationsAsync(NowUtc));
        Assert.Null((await _svc.GetTaskAsync(t.Id))!.NotifiedAt);
    }

    [Fact]
    public async Task Pending_ExcludesCompletedTasks_AndDeletedTasks()
    {
        var (_, s) = await NewSection();
        var done = await _svc.CreateTaskAsync(s.Id, "done");
        var deleted = await _svc.CreateTaskAsync(s.Id, "deleted");
        var alive = await _svc.CreateTaskAsync(s.Id, "alive");
        foreach (var t in new[] { done, deleted, alive }) await _svc.SetNotifyAtAsync(t.Id, Utc(1));

        await _svc.CompleteTaskAsync(done.Id);      // 完了で予約済み通知は取り消される
        await _svc.DeleteTaskAsync(deleted.Id);     // 削除でも取り消される

        Assert.Equal(new[] { "alive" }, (await _svc.GetPendingNotificationsAsync(NowUtc)).Select(p => p.Title));
    }

    [Fact]
    public async Task ClearingNotifyAt_RemovesFromPending()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetNotifyAtAsync(t.Id, Utc(1));
        await _svc.SetNotifyAtAsync(t.Id, null);
        Assert.Empty(await _svc.GetPendingNotificationsAsync(NowUtc));
        Assert.Null((await _svc.GetTaskAsync(t.Id))!.NotifyAt);
    }

    [Fact]
    public async Task Pending_ContainsDisplayInfo()
    {
        var (_, s) = await NewSection("仕事");
        var t = await _svc.CreateTaskAsync(s.Id, "レポート");
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 6, 20, 17, 0, 0), true);
        await _svc.SetNotifyAtAsync(t.Id, Utc(1));

        var n = Assert.Single(await _svc.GetPendingNotificationsAsync(NowUtc));
        Assert.Equal("レポート", n.Title);
        Assert.Equal("仕事 / 未分類", n.Location);
        Assert.Equal(new DateTime(2026, 6, 20, 17, 0, 0), n.DueDate);
        Assert.True(n.DueHasTime);
    }

    // ───────── 次の通知時刻 ─────────

    [Fact]
    public async Task NextNotifyAt_IsEarliestUnnotified_IncludingOverdueOnes()
    {
        var (_, s) = await NewSection();
        var a = await _svc.CreateTaskAsync(s.Id, "a");
        var b = await _svc.CreateTaskAsync(s.Id, "b");
        var c = await _svc.CreateTaskAsync(s.Id, "c");
        Assert.Null(await _svc.GetNextNotifyAtAsync());

        await _svc.SetNotifyAtAsync(a.Id, Utc(8));
        await _svc.SetNotifyAtAsync(b.Id, Utc(5));
        await _svc.SetNotifyAtAsync(c.Id, Utc(1));
        Assert.Equal(Utc(1), await _svc.GetNextNotifyAtAsync());

        await _svc.MarkNotifiedAsync(new[] { c.Id }, NowUtc);
        Assert.Equal(Utc(5), await _svc.GetNextNotifyAtAsync());
    }

    // ───────── スヌーズ ─────────

    [Fact]
    public async Task Snooze_MovesNotifyAt_AndMakesItPendingAgainLater()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetNotifyAtAsync(t.Id, Utc(1));
        await _svc.MarkNotifiedAsync(new[] { t.Id }, NowUtc);

        await _svc.SnoozeAsync(t.Id, Utc(3, 10));

        Assert.Empty(await _svc.GetPendingNotificationsAsync(NowUtc));                       // まだ先
        Assert.Single(await _svc.GetPendingNotificationsAsync(Utc(3, 10)));                  // 時刻になれば再通知
        Assert.Equal(Utc(3, 10), await _svc.GetNextNotifyAtAsync());
    }

    [Fact]
    public async Task NotifyAt_IsTruncatedToTheMinute()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetNotifyAtAsync(t.Id, new DateTime(2026, 6, 15, 1, 2, 45, DateTimeKind.Utc));
        Assert.Equal(Utc(1, 2), (await _svc.GetTaskAsync(t.Id))!.NotifyAt);
    }

    // ───────── 繰り返しとの連携 ─────────

    [Fact]
    public async Task Recurrence_CarriesNotifyOffsetFromDueToNextOccurrence()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        var due = NotifyRules.ToLocal(NowUtc).Date.AddHours(10);                    // 今日 10:00(ローカル)
        await _svc.SetDueAsync(t.Id, due, true);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });
        await _svc.SetNotifyAtAsync(t.Id, NotifyRules.ToUtc(due.AddMinutes(-30)));    // 期限の 30 分前

        await _svc.CompleteTaskAsync(t.Id);

        var next = (await _svc.QueryTasksAsync(new TaskFilter())).Single(x => x.Id != t.Id);
        Assert.Equal(due.AddDays(1), next.DueDate);
        Assert.Equal(due.AddDays(1).AddMinutes(-30), NotifyRules.ToLocal(next.NotifyAt!.Value));
        Assert.Null(next.NotifiedAt);
    }

    [Fact]
    public async Task Recurrence_WithoutNotify_LeavesNextWithoutNotify()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetDueAsync(t.Id, NotifyRules.ToLocal(NowUtc).Date, false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await _svc.QueryTasksAsync(new TaskFilter())).Single(x => x.Id != t.Id);
        Assert.Null(next.NotifyAt);
    }

    [Fact]
    public async Task Recurrence_NotifiedAlready_NextIsPendingAtItsOwnTime()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        var due = NotifyRules.ToLocal(NowUtc).Date.AddHours(10);
        await _svc.SetDueAsync(t.Id, due, true);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });
        await _svc.SetNotifyAtAsync(t.Id, NotifyRules.ToUtc(due.AddMinutes(-30)));
        await _svc.MarkNotifiedAsync(new[] { t.Id }, NowUtc);          // 通知済みで完了
        await _svc.CompleteTaskAsync(t.Id);

        var next = (await _svc.QueryTasksAsync(new TaskFilter())).Single(x => x.Id != t.Id);
        Assert.Empty((await _svc.GetPendingNotificationsAsync(NowUtc)).Where(p => p.TaskId == next.Id));   // まだ先
        Assert.Contains(await _svc.GetPendingNotificationsAsync(next.NotifyAt!.Value), p => p.TaskId == next.Id);
    }

    // ───────── 設定 ─────────

    [Fact]
    public async Task Settings_DefaultAndPersist()
    {
        Assert.True(await _svc.GetBoolSettingAsync(SettingKeys.Resident, true));
        Assert.Equal("x", await _svc.GetSettingAsync("missing", "x"));

        await _svc.SetBoolSettingAsync(SettingKeys.Resident, false);
        Assert.False(await _svc.GetBoolSettingAsync(SettingKeys.Resident, true));

        await _svc.SetBoolSettingAsync(SettingKeys.Resident, true);
        Assert.True(await _svc.GetBoolSettingAsync(SettingKeys.Resident, false));

        await _svc.SetSettingAsync("k", "v1");
        await _svc.SetSettingAsync("k", "v2");                           // 上書き
        Assert.Equal("v2", await _svc.GetSettingAsync("k"));
    }
}
