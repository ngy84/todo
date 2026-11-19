using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.8.0: 未分類(システムグループ)と「今日のタスク」(D-025)。</summary>
public sealed class TodoServiceInboxTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // 時計は日を進められる。ローカル = UTC + 9 時間(固定)。
    private DateTime _utc = new(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);   // ローカル 12:00
    private DateTime Local => DateTime.SpecifyKind(_utc.AddHours(9), DateTimeKind.Unspecified);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceInboxTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private void NextDay() => _utc = _utc.AddDays(1);

    private async Task<List<string>> TodayTitles(bool hideDone = false) =>
        (await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today, HideDone = hideDone })).Select(t => t.Title).OrderBy(x => x).ToList();

    // ───────── 未分類グループ ─────────

    [Fact]
    public async Task Inbox_IsCreatedOnce_WithDefaultStatusesAndOneSection()
    {
        var a = await _svc.GetOrCreateInboxAsync();
        var b = await _svc.GetOrCreateInboxAsync();
        Assert.Equal(a.Id, b.Id);
        Assert.True(a.IsSystem);
        Assert.Equal("未分類", a.Name);
        Assert.Single(a.Sections);
        Assert.Equal("未分類", a.Sections[0].Name);
        Assert.Equal(StatusRules.Defaults.Count, (await _svc.GetStatusesAsync(a.Id)).Count);
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task Inbox_IsAlwaysFirst_EvenAfterOtherGroups()
    {
        var g1 = await _svc.CreateGroupAsync("A");
        var inbox = await _svc.GetOrCreateInboxAsync();
        var g2 = await _svc.CreateGroupAsync("B");
        var groups = await _svc.GetGroupsAsync();
        Assert.Equal(new[] { inbox.Id, g1.Id, g2.Id }, groups.Select(g => g.Id).ToArray());
    }

    [Fact]
    public async Task Inbox_CannotBeRenamed_Deleted_OrHaveSectionsChanged()
    {
        var inbox = await _svc.GetOrCreateInboxAsync();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.RenameGroupAsync(inbox.Id, "x"));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.DeleteGroupAsync(inbox.Id));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.CreateSectionAsync(inbox.Id, "s"));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.RenameSectionAsync(inbox.Sections[0].Id, "s"));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.DeleteSectionAsync(inbox.Sections[0].Id));
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task ReorderGroups_IgnoresInbox_AndKeepsItFirst()
    {
        var inbox = await _svc.GetOrCreateInboxAsync();
        var a = await _svc.CreateGroupAsync("A");
        var b = await _svc.CreateGroupAsync("B");
        await _svc.ReorderGroupsAsync(new[] { b.Id, inbox.Id, a.Id });
        var ids = (await _svc.GetGroupsAsync()).Select(g => g.Id).ToArray();
        Assert.Equal(new[] { inbox.Id, b.Id, a.Id }, ids);
    }

    [Fact]
    public async Task CreateInboxTask_GoesToInbox_NotToday_ByDefault()
    {
        var t = await _svc.CreateInboxTaskAsync("突発", today: false);
        var inbox = await _svc.GetOrCreateInboxAsync();
        var full = await _svc.GetTaskAsync(t.Id);
        Assert.Equal(inbox.Id, full!.Section!.GroupId);
        Assert.Null(full.TodayOn);
        Assert.Empty(await TodayTitles());
    }

    [Fact]
    public async Task CreateInboxTask_Today_SetsTodayOn_AndAppearsInTodayView()
    {
        var t = await _svc.CreateInboxTaskAsync("急ぎ", today: true);
        Assert.Equal(Local.Date, t.TodayOn);
        Assert.Equal(new List<string> { "急ぎ" }, await TodayTitles());
    }

    [Fact]
    public async Task InboxTask_CanBeFilteredByGroup_AndAppearsInAll()
    {
        var inbox = await _svc.GetOrCreateInboxAsync();
        var g = await _svc.CreateGroupAsync("G");
        await _svc.CreateTaskAsync(g.Sections[0].Id, "通常");
        await _svc.CreateInboxTaskAsync("未分類の仕事", today: false);
        var inInbox = await _svc.QueryTasksAsync(new TaskFilter { GroupId = inbox.Id });
        Assert.Equal(new[] { "未分類の仕事" }, inInbox.Select(t => t.Title).ToArray());
        var all = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All });
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task InboxTask_CanMoveToAnotherGroup_AndBack()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateInboxTaskAsync("振り分け", today: false);
        await _svc.MoveTaskAsync(t.Id, g.Sections[0].Id, 0);
        Assert.Equal(g.Id, (await _svc.GetTaskAsync(t.Id))!.Section!.GroupId);
        var inboxSection = await _svc.GetInboxSectionAsync();
        await _svc.MoveTaskAsync(t.Id, inboxSection.Id, 0);
        Assert.Equal(inboxSection.GroupId, (await _svc.GetTaskAsync(t.Id))!.Section!.GroupId);
    }

    // ───────── 今日のタスク ─────────

    [Fact]
    public async Task SetToday_AddsTaskWithoutDue_AndUnsetRemovesIt()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "期限なし");
        Assert.Empty(await TodayTitles());
        await _svc.SetTaskTodayAsync(t.Id, true);
        Assert.Equal(new List<string> { "期限なし" }, await TodayTitles());
        await _svc.SetTaskTodayAsync(t.Id, false);
        Assert.Empty(await TodayTitles());
    }

    [Fact]
    public async Task Today_IsDueToday_UnionMarked_NotOverdueAlone()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s = g.Sections[0].Id;
        var dueToday = await _svc.CreateTaskAsync(s, "期限今日");
        var marked = await _svc.CreateTaskAsync(s, "設定");
        var overdue = await _svc.CreateTaskAsync(s, "期限切れ");
        var future = await _svc.CreateTaskAsync(s, "将来");
        await _svc.SetDueAsync(dueToday.Id, Local.Date, false);
        await _svc.SetDueAsync(overdue.Id, Local.Date.AddDays(-2), false);
        await _svc.SetDueAsync(future.Id, Local.Date.AddDays(3), false);
        await _svc.SetTaskTodayAsync(marked.Id, true);
        Assert.Equal(new List<string> { "期限今日", "設定" }, await TodayTitles());
    }

    [Fact]
    public async Task Marked_Task_IsCarriedOverToNextDay_UntilCompleted()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "持ち越し");
        await _svc.SetTaskTodayAsync(t.Id, true);
        NextDay();
        NextDay();
        Assert.Equal(new List<string> { "持ち越し" }, await TodayTitles());
        Assert.Equal(1, await _svc.CountAsync(SmartView.Today));
    }

    [Fact]
    public async Task SetToday_AlreadyMarked_KeepsOriginalDay()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "x");
        await _svc.SetTaskTodayAsync(t.Id, true);
        var first = (await _svc.GetTaskAsync(t.Id))!.TodayOn;
        NextDay();
        await _svc.SetTaskTodayAsync(t.Id, true);
        Assert.Equal(first, (await _svc.GetTaskAsync(t.Id))!.TodayOn);
    }

    [Fact]
    public async Task Completed_MarkedTask_StaysToday_ThenDisappearsNextDay()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "完了する");
        await _svc.SetTaskTodayAsync(t.Id, true);
        await _svc.CompleteTaskAsync(t.Id);
        Assert.Equal(new List<string> { "完了する" }, await TodayTitles());   // 今日完了したものは今日に残る
        Assert.Empty(await TodayTitles(hideDone: true));                      // 完了を隠すと消える
        Assert.Equal(0, await _svc.CountAsync(SmartView.Today));              // 件数は未完了のみ
        NextDay();
        Assert.Empty(await TodayTitles());                                    // 翌日には出ない
    }

    [Fact]
    public async Task Reopen_AfterNextDay_ReturnsAsCarriedOver()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "戻す");
        await _svc.SetTaskTodayAsync(t.Id, true);
        await _svc.CompleteTaskAsync(t.Id);
        NextDay();
        await _svc.ReopenTaskAsync(t.Id);
        Assert.Equal(new List<string> { "戻す" }, await TodayTitles());
    }

    [Fact]
    public async Task TodayView_IncludesTasksFromAllGroups_IncludingInbox()
    {
        var g = await _svc.CreateGroupAsync("G");
        var a = await _svc.CreateTaskAsync(g.Sections[0].Id, "グループ内");
        await _svc.SetTaskTodayAsync(a.Id, true);
        await _svc.CreateInboxTaskAsync("未分類", today: true);
        Assert.Equal(new List<string> { "グループ内", "未分類" }, await TodayTitles());
        Assert.Equal(2, await _svc.CountAsync(SmartView.Today));
    }

    [Fact]
    public async Task TodayView_SupportsKeywordFilter()
    {
        var g = await _svc.CreateGroupAsync("G");
        var a = await _svc.CreateTaskAsync(g.Sections[0].Id, "買い物");
        var b = await _svc.CreateTaskAsync(g.Sections[0].Id, "会議");
        await _svc.SetTaskTodayAsync(a.Id, true);
        await _svc.SetTaskTodayAsync(b.Id, true);
        var r = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today, Keyword = "買い" });
        Assert.Equal(new[] { "買い物" }, r.Select(t => t.Title).ToArray());
    }

    [Fact]
    public async Task RecurringTask_NextOccurrence_DoesNotInheritToday()
    {
        var g = await _svc.CreateGroupAsync("G");
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "毎日");
        await _svc.SetDueAsync(t.Id, Local.Date, false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 1 });
        await _svc.SetTaskTodayAsync(t.Id, true);
        await _svc.CompleteTaskAsync(t.Id);
        var all = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All });
        var next = all.Single(x => x.Id != t.Id);
        Assert.Null(next.TodayOn);
    }

    [Fact]
    public async Task SetToday_UnknownTask_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetTaskTodayAsync(Guid.NewGuid(), true));
}
