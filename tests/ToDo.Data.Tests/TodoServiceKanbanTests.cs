using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.3.0: かんばん(列=ステータス)とステータス編集。</summary>
public sealed class TodoServiceKanbanTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceKanbanTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory);
    }

    public void Dispose() => _conn.Dispose();

    private async Task<(Group g, Section s1, Section s2, Status todo, Status doing, Status done)> Setup()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s1 = g.Sections.Single();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        var st = await _svc.GetStatusesAsync(g.Id);
        return (g, s1, s2,
            st.Single(x => x.Kind == StatusKind.NotStarted),
            st.Single(x => x.Kind == StatusKind.InProgress),
            st.Single(x => x.Kind == StatusKind.Done));
    }

    private async Task<List<string>> Column(Guid groupId, Guid statusId)
    {
        var r = await _svc.QueryTasksAsync(new TaskFilter { GroupId = groupId, OrderForKanban = true });
        return r.Where(t => t.StatusId == statusId).Select(t => t.Title).ToList();
    }

    [Fact]
    public async Task Query_ByGroup_SpansAllSections_AndExcludesOtherGroups()
    {
        var x = await Setup();
        var other = await _svc.CreateGroupAsync("Other");
        await _svc.CreateTaskAsync(x.s1.Id, "a");
        await _svc.CreateTaskAsync(x.s2.Id, "b");
        await _svc.CreateTaskAsync(other.Sections.Single().Id, "z");

        var r = await _svc.QueryTasksAsync(new TaskFilter { GroupId = x.g.Id, OrderForKanban = true });
        Assert.Equal(new[] { "a", "b" }, r.Select(t => t.Title).OrderBy(v => v));
    }

    [Fact]
    public async Task NewTasks_AppendToEndOfTheirColumn()
    {
        var x = await Setup();
        await _svc.CreateTaskAsync(x.s1.Id, "a");
        await _svc.CreateTaskAsync(x.s2.Id, "b");
        await _svc.CreateTaskAsync(x.s1.Id, "c");
        Assert.Equal(new[] { "a", "b", "c" }, await Column(x.g.Id, x.todo.Id));
    }

    [Fact]
    public async Task MoveToOtherColumn_ChangesStatus_AndAppendsAtEnd()
    {
        var x = await Setup();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        var b = await _svc.CreateTaskAsync(x.s1.Id, "b");
        var c = await _svc.CreateTaskAsync(x.s1.Id, "c");
        await _svc.MoveTaskInKanbanAsync(a.Id, x.doing.Id, null);
        await _svc.MoveTaskInKanbanAsync(b.Id, x.doing.Id, null);

        Assert.Equal(new[] { "c" }, await Column(x.g.Id, x.todo.Id));
        Assert.Equal(new[] { "a", "b" }, await Column(x.g.Id, x.doing.Id));
        Assert.Equal(x.doing.Id, (await _svc.GetTaskAsync(a.Id))!.StatusId);
    }

    [Fact]
    public async Task MoveBeforeTarget_InsertsAtThatPosition()
    {
        var x = await Setup();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        var b = await _svc.CreateTaskAsync(x.s1.Id, "b");
        var c = await _svc.CreateTaskAsync(x.s1.Id, "c");
        var d = await _svc.CreateTaskAsync(x.s1.Id, "d");
        await _svc.MoveTaskInKanbanAsync(d.Id, x.todo.Id, b.Id);     // 同じ列での並べ替え: a, d, b, c
        Assert.Equal(new[] { "a", "d", "b", "c" }, await Column(x.g.Id, x.todo.Id));

        await _svc.MoveTaskInKanbanAsync(a.Id, x.todo.Id, null);     // 末尾へ: d, b, c, a
        Assert.Equal(new[] { "d", "b", "c", "a" }, await Column(x.g.Id, x.todo.Id));
    }

    [Fact]
    public async Task MoveFromAnotherColumn_InsertsBeforeTarget()
    {
        var x = await Setup();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        var b = await _svc.CreateTaskAsync(x.s1.Id, "b");
        var c = await _svc.CreateTaskAsync(x.s1.Id, "c");
        await _svc.MoveTaskInKanbanAsync(b.Id, x.doing.Id, null);
        await _svc.MoveTaskInKanbanAsync(c.Id, x.doing.Id, null);

        await _svc.MoveTaskInKanbanAsync(a.Id, x.doing.Id, c.Id);    // doing: b, a, c
        Assert.Equal(new[] { "b", "a", "c" }, await Column(x.g.Id, x.doing.Id));
        Assert.Empty(await Column(x.g.Id, x.todo.Id));
    }

    [Fact]
    public async Task MoveToDoneColumn_SetsCompletedAt_AndBackClearsIt()
    {
        var x = await Setup();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        await _svc.MoveTaskInKanbanAsync(a.Id, x.done.Id, null);
        Assert.NotNull((await _svc.GetTaskAsync(a.Id))!.CompletedAt);

        await _svc.MoveTaskInKanbanAsync(a.Id, x.todo.Id, null);
        Assert.Null((await _svc.GetTaskAsync(a.Id))!.CompletedAt);
    }

    [Fact]
    public async Task MoveToStatusOfAnotherGroup_IsRejected()
    {
        var x = await Setup();
        var other = await _svc.CreateGroupAsync("Other");
        var foreign = (await _svc.GetStatusesAsync(other.Id)).First();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.MoveTaskInKanbanAsync(a.Id, foreign.Id, null));
    }

    [Fact]
    public async Task StatusChangeFromDetail_AppendsToEndOfNewColumn()
    {
        var x = await Setup();
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        var b = await _svc.CreateTaskAsync(x.s1.Id, "b");
        await _svc.MoveTaskInKanbanAsync(b.Id, x.doing.Id, null);
        await _svc.SetTaskStatusAsync(a.Id, x.doing.Id);
        Assert.Equal(new[] { "b", "a" }, await Column(x.g.Id, x.doing.Id));

        await _svc.CompleteTaskAsync(b.Id);
        Assert.Equal(new[] { "b" }, await Column(x.g.Id, x.done.Id));
    }

    // ───────── ステータス編集(カスタマイズ)がかんばんに反映される ─────────

    [Fact]
    public async Task CustomStatus_BecomesAColumn_AndCanReceiveCards()
    {
        var x = await Setup();
        var review = await _svc.AddStatusAsync(x.g.Id, "レビュー", StatusKind.InProgress, "#aa00aa");
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");

        await _svc.MoveTaskInKanbanAsync(a.Id, review.Id, null);

        Assert.Equal(new[] { "a" }, await Column(x.g.Id, review.Id));
        Assert.Equal(4, (await _svc.GetStatusesAsync(x.g.Id)).Count);
    }

    [Fact]
    public async Task ColumnOrder_FollowsStatusReorder()
    {
        var x = await Setup();
        var statuses = await _svc.GetStatusesAsync(x.g.Id);
        await _svc.ReorderStatusesAsync(x.g.Id, statuses.AsEnumerable().Reverse().Select(s => s.Id).ToList());
        var after = await _svc.GetStatusesAsync(x.g.Id);
        Assert.Equal(new[] { "完了", "進行中", "未着手" }, after.Select(s => s.Name));
    }

    [Fact]
    public async Task DeleteStatus_MovesCardsToTargetColumnAndKeepsOrderUnique()
    {
        var x = await Setup();
        var review = await _svc.AddStatusAsync(x.g.Id, "レビュー", StatusKind.InProgress);
        var a = await _svc.CreateTaskAsync(x.s1.Id, "a");
        var b = await _svc.CreateTaskAsync(x.s1.Id, "b");
        await _svc.MoveTaskInKanbanAsync(a.Id, review.Id, null);

        await _svc.DeleteStatusAsync(review.Id, x.todo.Id);

        Assert.Equal(new[] { "a", "b" }, (await Column(x.g.Id, x.todo.Id)).OrderBy(v => v));
    }
}
