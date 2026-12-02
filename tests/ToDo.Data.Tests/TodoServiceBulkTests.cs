using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.9.0: 一括操作(M10)。</summary>
public sealed class TodoServiceBulkTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private DateTime _utc = new(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);   // ローカル 12:00(UTC + 9)
    private DateTime Local => DateTime.SpecifyKind(_utc.AddHours(9), DateTimeKind.Unspecified);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceBulkTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private async Task<(Group g, Guid section, List<TaskItem> tasks)> Seed(int n, string group = "G")
    {
        var g = await _svc.CreateGroupAsync(group);
        var s = g.Sections[0].Id;
        var tasks = new List<TaskItem>();
        for (var i = 1; i <= n; i++) tasks.Add(await _svc.CreateTaskAsync(s, "T" + i));
        return (g, s, tasks);
    }

    private async Task<TaskItem> Get(Guid id) => (await _svc.GetTaskAsync(id))!;
    private async Task<List<TaskItem>> All() => await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All });

    // ───────── 完了 / 未完了 ─────────

    [Fact]
    public async Task Complete_MarksAllDone_WithCompletedAt()
    {
        var (_, _, ts) = await Seed(3);
        var r = await _svc.CompleteTasksAsync(ts.Select(t => t.Id));
        Assert.Equal(3, r.Changed);
        Assert.Equal(0, r.NextGenerated);
        foreach (var t in ts)
        {
            var f = await Get(t.Id);
            Assert.Equal(StatusKind.Done, f.Status!.Kind);
            Assert.NotNull(f.CompletedAt);
        }
    }

    [Fact]
    public async Task Complete_SkipsAlreadyDone_AndCountsThem()
    {
        var (_, _, ts) = await Seed(3);
        await _svc.CompleteTaskAsync(ts[0].Id);
        var r = await _svc.CompleteTasksAsync(ts.Select(t => t.Id));
        Assert.Equal(2, r.Changed);
        Assert.Equal(1, r.Skipped);
    }

    [Fact]
    public async Task Complete_IgnoresDuplicateAndUnknownIds()
    {
        var (_, _, ts) = await Seed(2);
        var r = await _svc.CompleteTasksAsync(new[] { ts[0].Id, ts[0].Id, Guid.NewGuid() });
        Assert.Equal(1, r.Changed);
        Assert.Equal(1, r.Skipped);   // 見つからない ID
    }

    [Fact]
    public async Task Complete_EmptyList_DoesNothing()
    {
        var r = await _svc.CompleteTasksAsync(Array.Empty<Guid>());
        Assert.Equal(new BulkResult(0, 0), r);
    }

    [Fact]
    public async Task Complete_AssignsDistinctKanbanOrders_InTheDoneColumn()
    {
        var (_, _, ts) = await Seed(4);
        await _svc.CompleteTasksAsync(ts.Select(t => t.Id));
        var orders = new List<int>();
        foreach (var t in ts) orders.Add((await Get(t.Id)).KanbanOrder);
        Assert.Equal(4, orders.Distinct().Count());
    }

    [Fact]
    public async Task Complete_RecurringTasks_GenerateNextForEach_AndReportCount()
    {
        var (_, s, ts) = await Seed(3);
        foreach (var t in ts.Take(2))
        {
            await _svc.SetDueAsync(t.Id, Local.Date, false);
            await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 1 });
        }
        var r = await _svc.CompleteTasksAsync(ts.Select(t => t.Id));
        Assert.Equal(3, r.Changed);
        Assert.Equal(2, r.NextGenerated);
        var all = await All();
        Assert.Equal(5, all.Count);
        Assert.Equal(2, all.Count(t => t.Status!.Kind != StatusKind.Done && t.Recurrence != null));
        // 次回分の並び順が重ならない
        Assert.Equal(all.Count, all.Select(t => (t.SectionId, t.SortOrder)).Distinct().Count());
    }

    [Fact]
    public async Task Reopen_OnlyAffectsDoneTasks()
    {
        var (_, _, ts) = await Seed(3);
        await _svc.CompleteTasksAsync(new[] { ts[0].Id, ts[1].Id });
        var r = await _svc.ReopenTasksAsync(ts.Select(t => t.Id));
        Assert.Equal(2, r.Changed);
        Assert.Equal(1, r.Skipped);
        foreach (var t in ts)
        {
            var f = await Get(t.Id);
            Assert.Equal(StatusKind.NotStarted, f.Status!.Kind);
            Assert.Null(f.CompletedAt);
        }
    }

    [Fact]
    public async Task Reopen_LeavesInProgressTasksAlone()
    {
        var (g, _, ts) = await Seed(2);
        var progress = (await _svc.GetStatusesAsync(g.Id)).First(s => s.Kind == StatusKind.InProgress);
        await _svc.SetTaskStatusAsync(ts[0].Id, progress.Id);
        var r = await _svc.ReopenTasksAsync(ts.Select(t => t.Id));
        Assert.Equal(0, r.Changed);
        Assert.Equal(progress.Id, (await Get(ts[0].Id)).StatusId);
    }

    [Fact]
    public async Task Complete_AcrossGroups_UsesEachGroupsDoneStatus()
    {
        var (g1, _, t1) = await Seed(1, "A");
        var (g2, _, t2) = await Seed(1, "B");
        await _svc.CompleteTasksAsync(new[] { t1[0].Id, t2[0].Id });
        var d1 = (await _svc.GetStatusesAsync(g1.Id)).First(s => s.Kind == StatusKind.Done).Id;
        var d2 = (await _svc.GetStatusesAsync(g2.Id)).First(s => s.Kind == StatusKind.Done).Id;
        Assert.Equal(d1, (await Get(t1[0].Id)).StatusId);
        Assert.Equal(d2, (await Get(t2[0].Id)).StatusId);
    }

    // ───────── 削除 ─────────

    [Fact]
    public async Task Delete_RemovesTasks_WithSubtasks_AndKeepsOthers()
    {
        var (_, _, ts) = await Seed(4);
        await _svc.AddSubtaskAsync(ts[0].Id, "子");
        var r = await _svc.DeleteTasksAsync(new[] { ts[0].Id, ts[1].Id });
        Assert.Equal(2, r.Changed);
        var left = (await All()).Select(t => t.Title).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "T3", "T4" }, left);
        await using var db = _factory.CreateDbContext();
        Assert.Equal(0, await db.Subtasks.CountAsync());
    }

    [Fact]
    public async Task Delete_UnknownIds_AreSkipped()
    {
        var (_, _, ts) = await Seed(1);
        var r = await _svc.DeleteTasksAsync(new[] { ts[0].Id, Guid.NewGuid() });
        Assert.Equal(1, r.Changed);
        Assert.Equal(1, r.Skipped);
    }

    [Fact]
    public async Task Delete_MoreThanOneChunk_DeletesAll()
    {
        var (_, s, _) = await Seed(0);
        var items = Enumerable.Range(1, 900).Select(i => new ParsedTask("X" + i, Array.Empty<string>())).ToList();
        var ids = new List<Guid>();
        ids.AddRange(await _svc.CreateTasksAsync(s, items.Take(450).ToList()));
        ids.AddRange(await _svc.CreateTasksAsync(s, items.Skip(450).ToList()));
        var r = await _svc.DeleteTasksAsync(ids);
        Assert.Equal(900, r.Changed);
        Assert.Empty(await All());
    }

    // ───────── 移動 ─────────

    [Fact]
    public async Task Move_WithinGroup_AppendsInGivenOrder_AndSkipsAlreadyThere()
    {
        var (g, s1, ts) = await Seed(3);
        var s2 = (await _svc.CreateSectionAsync(g.Id, "S2")).Id;
        var existing = await _svc.CreateTaskAsync(s2, "既存");
        var r = await _svc.MoveTasksAsync(new[] { ts[2].Id, ts[0].Id, existing.Id }, s2);
        Assert.Equal(2, r.Changed);
        Assert.Equal(1, r.Skipped);
        var inS2 = (await _svc.GetTasksAsync(s2)).Select(t => t.Title).ToArray();
        Assert.Equal(new[] { "既存", "T3", "T1" }, inS2);
        Assert.Equal(new[] { "T2" }, (await _svc.GetTasksAsync(s1)).Select(t => t.Title).ToArray());
    }

    [Fact]
    public async Task Move_AcrossGroups_MapsStatusByKind()
    {
        var (_, _, ts) = await Seed(2, "A");
        var g2 = await _svc.CreateGroupAsync("B");
        await _svc.CompleteTaskAsync(ts[0].Id);
        await _svc.MoveTasksAsync(ts.Select(t => t.Id), g2.Sections[0].Id);
        var st = await _svc.GetStatusesAsync(g2.Id);
        var done = await Get(ts[0].Id);
        Assert.Equal(g2.Id, done.Section!.GroupId);
        Assert.Equal(st.First(s => s.Kind == StatusKind.Done).Id, done.StatusId);
        Assert.NotNull(done.CompletedAt);
        var open = await Get(ts[1].Id);
        Assert.Equal(st.First(s => s.Kind == StatusKind.NotStarted).Id, open.StatusId);
    }

    [Fact]
    public async Task Move_ToInbox_Works()
    {
        var (_, _, ts) = await Seed(2);
        var inbox = await _svc.GetInboxSectionAsync();
        var r = await _svc.MoveTasksAsync(ts.Select(t => t.Id), inbox.Id);
        Assert.Equal(2, r.Changed);
        Assert.Equal(2, (await _svc.QueryTasksAsync(new TaskFilter { GroupId = inbox.GroupId })).Count);
    }

    [Fact]
    public async Task Move_UnknownTarget_Throws()
    {
        var (_, _, ts) = await Seed(1);
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.MoveTasksAsync(ts.Select(t => t.Id), Guid.NewGuid()));
    }

    // ───────── フラグ・今日のタスク ─────────

    [Fact]
    public async Task Flag_SetAndClear()
    {
        var (_, _, ts) = await Seed(3);
        await _svc.SetTaskFlagAsyncForTest(ts[0].Id);
        var r = await _svc.SetTasksFlagAsync(ts.Select(t => t.Id), true);
        Assert.Equal(2, r.Changed);          // 1 件はすでにフラグ付き
        Assert.Equal(1, r.Skipped);
        foreach (var t in ts) Assert.True((await Get(t.Id)).Flag);
        var r2 = await _svc.SetTasksFlagAsync(ts.Select(t => t.Id), false);
        Assert.Equal(3, r2.Changed);
        foreach (var t in ts) Assert.False((await Get(t.Id)).Flag);
    }

    [Fact]
    public async Task Due_SetAlignsStart_SkipsSame_AndClears()
    {
        var (_, _, ts) = await Seed(3);
        var ids = ts.Select(t => t.Id).ToList();
        await _svc.SetStartAsync(ts[0].Id, new DateTime(2026, 12, 20));   // 新しい期限より後の開始日
        await _svc.SetDueAsync(ts[1].Id, new DateTime(2026, 12, 10), false);   // すでに同じ期限

        var r = await _svc.SetTasksDueAsync(ids, new DateTime(2026, 12, 10), false);
        Assert.Equal(2, r.Changed);
        Assert.Equal(1, r.Skipped);
        foreach (var t in ts) Assert.Equal(new DateTime(2026, 12, 10), (await Get(t.Id)).DueDate);
        Assert.Equal(new DateTime(2026, 12, 10), (await Get(ts[0].Id)).StartDate);   // 開始日を期限の日へ揃える

        var withTime = await _svc.SetTasksDueAsync(ids, new DateTime(2026, 12, 11, 9, 30, 0), true);
        Assert.Equal(3, withTime.Changed);
        var got = await Get(ts[2].Id);
        Assert.True(got.DueHasTime);
        Assert.Equal(new DateTime(2026, 12, 11, 9, 30, 0), got.DueDate);

        var cleared = await _svc.SetTasksDueAsync(ids, null, false);
        Assert.Equal(3, cleared.Changed);
        foreach (var t in ts) { var g = await Get(t.Id); Assert.Null(g.DueDate); Assert.False(g.DueHasTime); }
    }

    [Fact]
    public async Task Today_SetKeepsExistingDay_AndClearRemoves()
    {
        var (_, _, ts) = await Seed(2);
        await _svc.SetTaskTodayAsync(ts[0].Id, true);
        var first = (await Get(ts[0].Id)).TodayOn;
        _utc = _utc.AddDays(1);
        var r = await _svc.SetTasksTodayAsync(ts.Select(t => t.Id), true);
        Assert.Equal(1, r.Changed);
        Assert.Equal(first, (await Get(ts[0].Id)).TodayOn);
        Assert.Equal(Local.Date, (await Get(ts[1].Id)).TodayOn);
        var r2 = await _svc.SetTasksTodayAsync(ts.Select(t => t.Id), false);
        Assert.Equal(2, r2.Changed);
        Assert.All(await All(), t => Assert.Null(t.TodayOn));
    }

    // ───────── 複数件の追加 ─────────

    [Fact]
    public async Task CreateTasks_AddsInOrder_WithSubtasks_AtTheEnd()
    {
        var (_, s, _) = await Seed(1);
        var parsed = BulkTextParser.Parse("A\n  a1\n  a2\nB\nC\n  c1").Tasks;
        var ids = await _svc.CreateTasksAsync(s, parsed);
        Assert.Equal(3, ids.Count);
        var list = await _svc.GetTasksAsync(s);
        Assert.Equal(new[] { "T1", "A", "B", "C" }, list.Select(t => t.Title).ToArray());
        Assert.Equal(new[] { "a1", "a2" }, list[1].Subtasks.Select(x => x.Title).ToArray());
        Assert.Equal(new[] { "c1" }, list[3].Subtasks.Select(x => x.Title).ToArray());
        Assert.All(list, t => Assert.Equal(StatusKind.NotStarted, t.Status!.Kind));
        Assert.Equal(list.Count, list.Select(t => t.KanbanOrder).Distinct().Count());
    }

    [Fact]
    public async Task CreateTasks_Empty_ReturnsEmpty()
    {
        var (_, s, _) = await Seed(0);
        Assert.Empty(await _svc.CreateTasksAsync(s, Array.Empty<ParsedTask>()));
    }

    [Fact]
    public async Task CreateTasks_OverTheLimit_IsRejected_AndNothingIsAdded()
    {
        var (_, s, _) = await Seed(0);
        var items = Enumerable.Range(1, BulkTextParser.MaxTasks + 1).Select(i => new ParsedTask("X" + i, Array.Empty<string>())).ToList();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.CreateTasksAsync(s, items));
        Assert.Empty(await All());
    }

    [Fact]
    public async Task CreateTasks_UnknownSection_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.CreateTasksAsync(Guid.NewGuid(), new[] { new ParsedTask("A", Array.Empty<string>()) }));

    [Fact]
    public async Task CreateInboxTasks_GoToInbox_AndAreTodayWhenRequested()
    {
        var parsed = BulkTextParser.Parse("急ぎ1\n急ぎ2").Tasks;
        await _svc.CreateInboxTasksAsync(parsed, today: true);
        var inbox = await _svc.GetOrCreateInboxAsync();
        var inInbox = await _svc.QueryTasksAsync(new TaskFilter { GroupId = inbox.Id });
        Assert.Equal(2, inInbox.Count);
        Assert.All(inInbox, t => Assert.Equal(Local.Date, t.TodayOn));
        Assert.Equal(2, await _svc.CountAsync(SmartView.Today));

        await _svc.CreateInboxTasksAsync(BulkTextParser.Parse("あとで").Tasks, today: false);
        Assert.Equal(2, await _svc.CountAsync(SmartView.Today));
    }

    // ───────── 性能 ─────────

    [Fact]
    public async Task Complete_AndDelete_ThousandTasks_AreFast()
    {
        var (_, s, _) = await Seed(0);
        var items = Enumerable.Range(1, 1000).Select(i => new ParsedTask("P" + i, Array.Empty<string>())).ToList();
        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++) ids.AddRange(await _svc.CreateTasksAsync(s, items.Skip(i * 500).Take(500).ToList()));

        var sw = Stopwatch.StartNew();
        var r = await _svc.CompleteTasksAsync(ids);
        var completeMs = sw.ElapsedMilliseconds;
        Assert.Equal(1000, r.Changed);
        sw.Restart();
        var d = await _svc.DeleteTasksAsync(ids);
        Assert.Equal(1000, d.Changed);
        Assert.True(completeMs < 10_000 && sw.ElapsedMilliseconds < 10_000, $"complete {completeMs} ms / delete {sw.ElapsedMilliseconds} ms");
    }
}

internal static class TodoServiceBulkTestExtensions
{
    /// <summary>テスト用: 1 件だけ先にフラグを付ける。</summary>
    public static Task SetTaskFlagAsyncForTest(this TodoService svc, Guid id) => svc.SetFlagAsync(id, true);
}
