using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>SQLite インメモリ DB(接続を保持して共有)を使うサービステスト。</summary>
public sealed class TodoServiceTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly TodoService _svc;
    private readonly Factory _factory;
    private DateTime _clock = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public TodoServiceTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.EnsureCreated();
        _svc = new TodoService(_factory, () => _clock = _clock.AddMinutes(1));
    }

    public void Dispose() => _conn.Dispose();

    private async Task<(Group g, Section s)> NewGroup(string name = "G")
    {
        var g = await _svc.CreateGroupAsync(name);
        return (g, g.Sections.Single());
    }

    // V-001
    [Fact]
    public async Task CreateGroup_SeedsDefaultSectionAndStatuses()
    {
        var (g, s) = await NewGroup();
        Assert.Equal("未分類", s.Name);
        var statuses = await _svc.GetStatusesAsync(g.Id);
        Assert.Equal(new[] { "未着手", "進行中", "完了" }, statuses.Select(x => x.Name));
    }

    [Fact]
    public async Task CreateGroup_EmptyName_Throws()
    {
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.CreateGroupAsync("  "));
    }

    // V-002
    [Fact]
    public async Task DeleteGroup_RemovesAllDescendants()
    {
        var (g, s) = await NewGroup();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.AddSubtaskAsync(t.Id, "sub");

        await _svc.DeleteGroupAsync(g.Id);

        await using var db = _factory.CreateDbContext();
        Assert.Empty(db.Groups);
        Assert.Empty(db.Sections);
        Assert.Empty(db.Statuses);
        Assert.Empty(db.Tasks);
        Assert.Empty(db.Subtasks);
    }

    [Fact]
    public async Task DeleteSection_RemovesTasks_ButNotLastSection()
    {
        var (g, s1) = await NewGroup();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        await _svc.CreateTaskAsync(s2.Id, "t");

        await _svc.DeleteSectionAsync(s2.Id);
        await using (var db = _factory.CreateDbContext()) Assert.Empty(db.Tasks);

        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.DeleteSectionAsync(s1.Id));
    }

    [Fact]
    public async Task NewTask_GetsNotStartedStatus_AndIncrementingOrder()
    {
        var (_, s) = await NewGroup();
        var a = await _svc.CreateTaskAsync(s.Id, "a");
        var b = await _svc.CreateTaskAsync(s.Id, "b");
        Assert.Equal("未着手", a.Status!.Name);
        Assert.True(b.SortOrder > a.SortOrder);
    }

    [Fact]
    public async Task CompleteAndReopen_SetsAndClearsCompletedAt()
    {
        var (_, s) = await NewGroup();
        var t = await _svc.CreateTaskAsync(s.Id, "a");

        await _svc.CompleteTaskAsync(t.Id);
        var done = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(StatusKind.Done, done.Status!.Kind);
        Assert.NotNull(done.CompletedAt);

        await _svc.ReopenTaskAsync(t.Id);
        var reopened = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(StatusKind.NotStarted, reopened.Status!.Kind);
        Assert.Null(reopened.CompletedAt);
    }

    // V-004
    [Fact]
    public async Task Subtasks_AddToggleReorderDelete()
    {
        var (_, s) = await NewGroup();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        var a = await _svc.AddSubtaskAsync(t.Id, "a");
        var b = await _svc.AddSubtaskAsync(t.Id, "b");

        await _svc.SetSubtaskDoneAsync(a.Id, true);
        await _svc.ReorderSubtasksAsync(t.Id, new[] { b.Id, a.Id });

        var loaded = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(new[] { "b", "a" }, loaded.Subtasks.Select(x => x.Title));
        Assert.Equal(1, loaded.Subtasks.Count(x => x.IsDone));

        await _svc.DeleteSubtaskAsync(a.Id);
        Assert.Single((await _svc.GetTaskAsync(t.Id))!.Subtasks);
    }

    // V-005
    [Fact]
    public async Task CompletingAllSubtasks_DoesNotCompleteParent()
    {
        var (_, s) = await NewGroup();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        var a = await _svc.AddSubtaskAsync(t.Id, "a");
        await _svc.SetSubtaskDoneAsync(a.Id, true);
        Assert.Equal(StatusKind.NotStarted, (await _svc.GetTaskAsync(t.Id))!.Status!.Kind);
    }

    // V-006
    [Fact]
    public async Task Reorder_PersistsOrderAcrossLevels()
    {
        var g1 = await _svc.CreateGroupAsync("1");
        var g2 = await _svc.CreateGroupAsync("2");
        await _svc.ReorderGroupsAsync(new[] { g2.Id, g1.Id });
        Assert.Equal(new[] { "2", "1" }, (await _svc.GetGroupsAsync()).Select(g => g.Name));

        var s2 = await _svc.CreateSectionAsync(g1.Id, "B");
        var s1 = g1.Sections.Single();
        await _svc.ReorderSectionsAsync(g1.Id, new[] { s2.Id, s1.Id });
        var g1Loaded = (await _svc.GetGroupsAsync()).Single(g => g.Id == g1.Id);
        Assert.Equal(new[] { "B", "未分類" }, g1Loaded.Sections.Select(s => s.Name));

        var t1 = await _svc.CreateTaskAsync(s1.Id, "t1");
        var t2 = await _svc.CreateTaskAsync(s1.Id, "t2");
        await _svc.ReorderTasksAsync(s1.Id, new[] { t2.Id, t1.Id });
        Assert.Equal(new[] { "t2", "t1" }, (await _svc.GetTasksAsync(s1.Id)).Select(t => t.Title));
    }

    // V-003
    [Fact]
    public async Task MoveTask_WithinGroup_PlacesAtIndex()
    {
        var (g, s1) = await NewGroup();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        var a = await _svc.CreateTaskAsync(s2.Id, "a");
        var b = await _svc.CreateTaskAsync(s2.Id, "b");
        var m = await _svc.CreateTaskAsync(s1.Id, "m");

        await _svc.MoveTaskAsync(m.Id, s2.Id, 1);

        Assert.Equal(new[] { "a", "m", "b" }, (await _svc.GetTasksAsync(s2.Id)).Select(t => t.Title));
        Assert.Empty(await _svc.GetTasksAsync(s1.Id));
    }

    // V-003
    [Fact]
    public async Task MoveTask_AcrossGroups_MapsStatusByKind()
    {
        var (g1, s1) = await NewGroup("A");
        var (g2, s2) = await NewGroup("B");
        var t = await _svc.CreateTaskAsync(s1.Id, "t");
        await _svc.CompleteTaskAsync(t.Id);

        await _svc.MoveTaskAsync(t.Id, s2.Id, 0);

        var moved = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(s2.Id, moved.SectionId);
        Assert.Equal(StatusKind.Done, moved.Status!.Kind);
        Assert.Equal(g2.Id, moved.Status.GroupId);
        Assert.NotEqual(g1.Id, moved.Status.GroupId);
    }

    // V-010
    [Fact]
    public async Task UpdateStatus_CannotRemoveLastDone()
    {
        var (g, _) = await NewGroup();
        var done = (await _svc.GetStatusesAsync(g.Id)).Single(x => x.Kind == StatusKind.Done);
        await Assert.ThrowsAsync<TodoRuleException>(() =>
            _svc.UpdateStatusAsync(done.Id, "完了", StatusKind.InProgress, done.Color));
    }

    // V-011
    [Fact]
    public async Task Status_AddRenameReorder()
    {
        var (g, _) = await NewGroup();
        var review = await _svc.AddStatusAsync(g.Id, "レビュー", StatusKind.InProgress, "#aa00aa");
        await _svc.UpdateStatusAsync(review.Id, "レビュー中", StatusKind.InProgress, "#bb00bb");
        var all = await _svc.GetStatusesAsync(g.Id);
        await _svc.ReorderStatusesAsync(g.Id, new[] { review.Id }.Concat(all.Where(x => x.Id != review.Id).Select(x => x.Id)).ToList());

        var reloaded = await _svc.GetStatusesAsync(g.Id);
        Assert.Equal("レビュー中", reloaded.First().Name);
        Assert.Equal(4, reloaded.Count);
    }

    // V-012
    [Fact]
    public async Task DeleteStatus_MigratesTasks()
    {
        var (g, s) = await NewGroup();
        var statuses = await _svc.GetStatusesAsync(g.Id);
        var inProgress = statuses.Single(x => x.Kind == StatusKind.InProgress);
        var notStarted = statuses.Single(x => x.Kind == StatusKind.NotStarted);
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetTaskStatusAsync(t.Id, inProgress.Id);

        await _svc.DeleteStatusAsync(inProgress.Id, notStarted.Id);

        Assert.Equal(notStarted.Id, (await _svc.GetTaskAsync(t.Id))!.StatusId);
        Assert.Equal(2, (await _svc.GetStatusesAsync(g.Id)).Count);
    }

    [Fact]
    public async Task DeleteStatus_LastDone_IsRejected()
    {
        var (g, _) = await NewGroup();
        var statuses = await _svc.GetStatusesAsync(g.Id);
        var done = statuses.Single(x => x.Kind == StatusKind.Done);
        var other = statuses.First(x => x.Kind == StatusKind.NotStarted);
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.DeleteStatusAsync(done.Id, other.Id));
    }

    [Fact]
    public async Task CustomDoneStatus_UsedWhenCompleting()
    {
        var (g, s) = await NewGroup();
        var statuses = await _svc.GetStatusesAsync(g.Id);
        // 先頭に新しい Done を作る
        var shipped = await _svc.AddStatusAsync(g.Id, "リリース済み", StatusKind.Done);
        await _svc.ReorderStatusesAsync(g.Id, new[] { shipped.Id }.Concat(statuses.Select(x => x.Id)).ToList());
        var t = await _svc.CreateTaskAsync(s.Id, "t");

        await _svc.CompleteTaskAsync(t.Id);

        Assert.Equal("リリース済み", (await _svc.GetTaskAsync(t.Id))!.Status!.Name);
    }

    // V-072: 再起動(新しいコンテキスト)後も保持
    [Fact]
    public async Task Data_PersistsAcrossContexts()
    {
        var (_, s) = await NewGroup();
        var t = await _svc.CreateTaskAsync(s.Id, "persist");
        await _svc.UpdateTaskAsync(t.Id, "persist2", "desc");

        var fresh = new TodoService(_factory);
        var loaded = (await fresh.GetTaskAsync(t.Id))!;
        Assert.Equal("persist2", loaded.Title);
        Assert.Equal("desc", loaded.Description);
    }
}
