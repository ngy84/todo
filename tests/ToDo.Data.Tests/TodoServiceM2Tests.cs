using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.2.0: フラグ・期限・タグ・スマートビュー・検索。</summary>
public sealed class TodoServiceM2Tests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // 固定の「現在」: 2026-06-15(月) 12:00 ローカル
    private static readonly DateTime LocalNow = new(2026, 6, 15, 12, 0, 0);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceM2Tests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        // 実アプリと同じくマイグレーションでスキーマを作る(NOCASE 照合順序なども検証される)
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, localNow: () => LocalNow);
    }

    public void Dispose() => _conn.Dispose();

    private async Task<Section> NewSection(string group = "G")
    {
        var g = await _svc.CreateGroupAsync(group);
        return g.Sections.Single();
    }

    // ───────── DueRules (純粋ロジック) ─────────

    [Fact]
    public void DueRules_DateOnly_IsOverdueOnlyAfterThatDay()
    {
        var today = new DateTime(2026, 6, 15);
        Assert.False(DueRules.IsOverdue(today, false, LocalNow, false));
        Assert.True(DueRules.IsOverdue(today.AddDays(-1), false, LocalNow, false));
    }

    [Fact]
    public void DueRules_WithTime_IsOverdueOnceTimePassed()
    {
        Assert.True(DueRules.IsOverdue(new DateTime(2026, 6, 15, 11, 59, 0), true, LocalNow, false));
        Assert.False(DueRules.IsOverdue(new DateTime(2026, 6, 15, 12, 1, 0), true, LocalNow, false));
    }

    [Fact]
    public void DueRules_DoneOrNoDue_IsNeverOverdue()
    {
        Assert.False(DueRules.IsOverdue(new DateTime(2020, 1, 1), false, LocalNow, true));
        Assert.False(DueRules.IsOverdue(null, false, LocalNow, false));
    }

    // ───────── フラグ・期限 ─────────

    [Fact]
    public async Task Flag_TogglesAndPersists()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetFlagAsync(t.Id, true);
        Assert.True((await _svc.GetTaskAsync(t.Id))!.Flag);
        await _svc.SetFlagAsync(t.Id, false);
        Assert.False((await _svc.GetTaskAsync(t.Id))!.Flag);
    }

    [Fact]
    public async Task Due_DateOnly_DropsTimePart_AndCanBeCleared()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");

        await _svc.SetDueAsync(t.Id, new DateTime(2026, 7, 1, 15, 30, 0), hasTime: false);
        var a = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(new DateTime(2026, 7, 1), a.DueDate);
        Assert.False(a.DueHasTime);

        await _svc.SetDueAsync(t.Id, new DateTime(2026, 7, 1, 15, 30, 45), hasTime: true);
        var b = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(new DateTime(2026, 7, 1, 15, 30, 0), b.DueDate);
        Assert.True(b.DueHasTime);

        await _svc.SetDueAsync(t.Id, null, hasTime: true);
        var c = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Null(c.DueDate);
        Assert.False(c.DueHasTime);
    }

    // ───────── スマートビュー ─────────

    private async Task<(TaskItem today, TaskItem overdueDate, TaskItem overdueTime, TaskItem future, TaskItem none, TaskItem doneOverdue)> Seed()
    {
        var s = await NewSection();
        var today = await _svc.CreateTaskAsync(s.Id, "today");
        var overdueDate = await _svc.CreateTaskAsync(s.Id, "overdueDate");
        var overdueTime = await _svc.CreateTaskAsync(s.Id, "overdueTime");
        var future = await _svc.CreateTaskAsync(s.Id, "future");
        var none = await _svc.CreateTaskAsync(s.Id, "none");
        var doneOverdue = await _svc.CreateTaskAsync(s.Id, "doneOverdue");

        await _svc.SetDueAsync(today.Id, new DateTime(2026, 6, 15), false);
        await _svc.SetDueAsync(overdueDate.Id, new DateTime(2026, 6, 14), false);
        await _svc.SetDueAsync(overdueTime.Id, new DateTime(2026, 6, 15, 9, 0, 0), true);
        await _svc.SetDueAsync(future.Id, new DateTime(2026, 6, 20), false);
        await _svc.SetDueAsync(doneOverdue.Id, new DateTime(2026, 6, 1), false);
        await _svc.CompleteTaskAsync(doneOverdue.Id);
        return (today, overdueDate, overdueTime, future, none, doneOverdue);
    }

    [Fact]
    public async Task SmartView_Today_ReturnsTasksDueToday()
    {
        var x = await Seed();
        var r = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today });
        // 今日(日付のみ)と今日の 9:00(時刻あり)
        Assert.Equal(new[] { "overdueTime", "today" }.OrderBy(v => v), r.Select(t => t.Title).OrderBy(v => v));
    }

    [Fact]
    public async Task SmartView_Overdue_ExcludesDoneAndFuture()
    {
        var x = await Seed();
        var r = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Overdue });
        Assert.Equal(new[] { "overdueDate", "overdueTime" }, r.Select(t => t.Title).OrderBy(v => v));
    }

    [Fact]
    public async Task SmartView_All_SortsByDueAscendingThenNoDueLast()
    {
        var x = await Seed();
        var r = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All });
        var titles = r.Select(t => t.Title).ToList();
        Assert.Equal("doneOverdue", titles[0]);          // 6/1
        Assert.Equal("overdueDate", titles[1]);          // 6/14
        Assert.Equal("today", titles[2]);                // 6/15(日付のみ = 当日 00:00 として並ぶ)
        Assert.Equal("overdueTime", titles[3]);          // 6/15 09:00
        Assert.Equal("future", titles[4]);               // 6/20
        Assert.Equal("none", titles[5]);                 // 期限なし
    }

    [Fact]
    public async Task SmartView_Flagged_AndHideDone()
    {
        var x = await Seed();
        await _svc.SetFlagAsync(x.today.Id, true);
        await _svc.SetFlagAsync(x.doneOverdue.Id, true);

        var all = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Flagged });
        Assert.Equal(2, all.Count);

        var hidden = await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Flagged, HideDone = true });
        Assert.Equal("today", Assert.Single(hidden).Title);
    }

    [Fact]
    public async Task Count_ReturnsUndoneCountsPerView()
    {
        await Seed();
        Assert.Equal(2, await _svc.CountAsync(SmartView.Today));
        Assert.Equal(2, await _svc.CountAsync(SmartView.Overdue));
        Assert.Equal(5, await _svc.CountAsync(SmartView.All));   // doneOverdue は除く
        Assert.Equal(0, await _svc.CountAsync(SmartView.Flagged));
    }

    // ───────── タグ ─────────

    [Fact]
    public async Task Tags_AddCreatesOnce_CaseInsensitive_AndNoDuplicatesOnTask()
    {
        var s = await NewSection();
        var t1 = await _svc.CreateTaskAsync(s.Id, "a");
        var t2 = await _svc.CreateTaskAsync(s.Id, "b");

        var x = await _svc.AddTagToTaskAsync(t1.Id, "Work");
        var y = await _svc.AddTagToTaskAsync(t2.Id, "work");   // 大文字小文字違いは同一タグ
        await _svc.AddTagToTaskAsync(t1.Id, "WORK");           // 重複付与は無視

        Assert.Equal(x.Id, y.Id);
        Assert.Single(await _svc.GetTagsAsync());
        Assert.Single((await _svc.GetTaskAsync(t1.Id))!.Tags);
    }

    [Fact]
    public async Task Tags_AreOptional_TasksWorkWithoutThem()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "no tags");
        Assert.Empty((await _svc.GetTaskAsync(t.Id))!.Tags);
        Assert.Empty(await _svc.GetTagsAsync());
    }

    [Fact]
    public async Task Tags_RemoveFromTask_KeepsTagDefinition()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "a");
        var tag = await _svc.AddTagToTaskAsync(t.Id, "x");
        await _svc.RemoveTagFromTaskAsync(t.Id, tag.Id);
        Assert.Empty((await _svc.GetTaskAsync(t.Id))!.Tags);
        Assert.Single(await _svc.GetTagsAsync());
    }

    [Fact]
    public async Task Tags_DeleteTag_DetachesFromTasks()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "a");
        var tag = await _svc.AddTagToTaskAsync(t.Id, "x");
        await _svc.DeleteTagAsync(tag.Id);
        Assert.Empty((await _svc.GetTaskAsync(t.Id))!.Tags);
        Assert.Empty(await _svc.GetTagsAsync());
    }

    [Fact]
    public async Task Tags_DeleteTask_DoesNotDeleteTag()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "a");
        await _svc.AddTagToTaskAsync(t.Id, "x");
        await _svc.DeleteTaskAsync(t.Id);
        Assert.Single(await _svc.GetTagsAsync());
    }

    [Fact]
    public async Task Tags_Rename_RejectsDuplicates()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "a");
        var a = await _svc.AddTagToTaskAsync(t.Id, "alpha");
        await _svc.AddTagToTaskAsync(t.Id, "beta");
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.UpdateTagAsync(a.Id, "BETA", "#fff"));
    }

    [Fact]
    public async Task Tags_Rename_AppliesToAllTasksThatHaveIt_AndKeepsColor()
    {
        var s = await NewSection();
        var t1 = await _svc.CreateTaskAsync(s.Id, "a");
        var t2 = await _svc.CreateTaskAsync(s.Id, "b");
        var tag = await _svc.AddTagToTaskAsync(t1.Id, "old");
        await _svc.AddTagToTaskAsync(t2.Id, "old");
        await _svc.UpdateTagAsync(tag.Id, "old", "#112233");

        await _svc.RenameTagAsync(tag.Id, " new ");

        Assert.Equal("new", Assert.Single((await _svc.GetTaskAsync(t1.Id))!.Tags).Name);
        Assert.Equal("new", Assert.Single((await _svc.GetTaskAsync(t2.Id))!.Tags).Name);
        var renamed = Assert.Single(await _svc.GetTagsAsync());
        Assert.Equal("#112233", renamed.Color);
    }

    [Fact]
    public async Task Tags_Rename_AllowsChangingOnlyTheCase_AndRejectsExistingNames()
    {
        var s = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "a");
        var a = await _svc.AddTagToTaskAsync(t.Id, "alpha");
        await _svc.AddTagToTaskAsync(t.Id, "beta");

        await _svc.RenameTagAsync(a.Id, "ALPHA");
        Assert.Contains(await _svc.GetTagsAsync(), x => x.Name == "ALPHA");
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.RenameTagAsync(a.Id, "Beta"));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.RenameTagAsync(a.Id, "  "));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.RenameTagAsync(Guid.NewGuid(), "x"));
    }

    [Fact]
    public async Task Tags_Usage_CountsTasksPerTag_IncludingUnusedAndDone()
    {
        var s = await NewSection();
        var t1 = await _svc.CreateTaskAsync(s.Id, "a");
        var t2 = await _svc.CreateTaskAsync(s.Id, "b");
        var hot = await _svc.AddTagToTaskAsync(t1.Id, "hot");
        await _svc.AddTagToTaskAsync(t2.Id, "hot");
        var once = await _svc.AddTagToTaskAsync(t1.Id, "once");
        var unused = await _svc.CreateTagAsync("unused");
        await _svc.CompleteTaskAsync(t2.Id);

        var usage = await _svc.GetTagUsageAsync();
        Assert.Equal(2, usage[hot.Id]);
        Assert.Equal(1, usage[once.Id]);
        Assert.Equal(0, usage[unused.Id]);
    }

    [Fact]
    public async Task Tags_Delete_RemovesItFromEveryTask_AndFromUsage()
    {
        var s = await NewSection();
        var t1 = await _svc.CreateTaskAsync(s.Id, "a");
        var t2 = await _svc.CreateTaskAsync(s.Id, "b");
        var tag = await _svc.AddTagToTaskAsync(t1.Id, "x");
        await _svc.AddTagToTaskAsync(t2.Id, "x");
        var keep = await _svc.AddTagToTaskAsync(t2.Id, "keep");

        await _svc.DeleteTagAsync(tag.Id);

        Assert.Empty((await _svc.GetTaskAsync(t1.Id))!.Tags);
        Assert.Equal("keep", Assert.Single((await _svc.GetTaskAsync(t2.Id))!.Tags).Name);
        Assert.Equal(new[] { keep.Id }, (await _svc.GetTagUsageAsync()).Keys.ToArray());
    }
    // ───────── グループ単位の一覧・グループ上からの追加(v0.7.6 / M8 8-3) ─────────

    [Fact]
    public async Task GroupList_ReturnsAllSections_OrderedBySectionThenTask_AndExcludesOtherGroups()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s1 = g.Sections.Single();
        var s2 = await _svc.CreateSectionAsync(g.Id, "二つ目");
        var other = (await _svc.CreateGroupAsync("他")).Sections.Single();

        await _svc.CreateTaskAsync(s2.Id, "s2-a");
        await _svc.CreateTaskAsync(s1.Id, "s1-a");
        await _svc.CreateTaskAsync(s2.Id, "s2-b");
        await _svc.CreateTaskAsync(s1.Id, "s1-b");
        await _svc.CreateTaskAsync(other.Id, "other");

        var list = await _svc.QueryTasksAsync(new TaskFilter { GroupId = g.Id });
        Assert.Equal(new[] { "s1-a", "s1-b", "s2-a", "s2-b" }, list.Select(t => t.Title));
        Assert.All(list, t => Assert.NotNull(t.Section));
    }

    [Fact]
    public async Task GroupList_FollowsSectionOrder_WhenSectionsAreReordered()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s1 = g.Sections.Single();
        var s2 = await _svc.CreateSectionAsync(g.Id, "二つ目");
        await _svc.CreateTaskAsync(s1.Id, "first");
        await _svc.CreateTaskAsync(s2.Id, "second");
        await _svc.ReorderSectionsAsync(g.Id, new[] { s2.Id, s1.Id });

        var list = await _svc.QueryTasksAsync(new TaskFilter { GroupId = g.Id });
        Assert.Equal(new[] { "second", "first" }, list.Select(t => t.Title));
    }

    [Fact]
    public async Task GroupList_HonorsHideDoneAndKeyword()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s = g.Sections.Single();
        var a = await _svc.CreateTaskAsync(s.Id, "apple");
        await _svc.CreateTaskAsync(s.Id, "banana");
        await _svc.CompleteTaskAsync(a.Id);

        Assert.Single(await _svc.QueryTasksAsync(new TaskFilter { GroupId = g.Id, HideDone = true }));
        Assert.Equal("banana", (await _svc.QueryTasksAsync(new TaskFilter { GroupId = g.Id, Keyword = "ban" })).Single().Title);
    }

    [Fact]
    public async Task DefaultSection_ReturnsTheExistingUncategorizedSection_WithoutCreatingOne()
    {
        var g = await _svc.CreateGroupAsync("G");
        var section = await _svc.GetOrCreateDefaultSectionAsync(g.Id);
        Assert.Equal(g.Sections.Single().Id, section.Id);
        Assert.Equal("未分類", section.Name);
        Assert.Single((await _svc.GetGroupsAsync()).Single().Sections);
    }

    [Fact]
    public async Task DefaultSection_IsCreatedAtTheEnd_WhenTheGroupHasNone()
    {
        var g = await _svc.CreateGroupAsync("G");
        var first = g.Sections.Single();
        await _svc.RenameSectionAsync(first.Id, "仕事");
        await _svc.CreateSectionAsync(g.Id, "家庭");

        var created = await _svc.GetOrCreateDefaultSectionAsync(g.Id);
        Assert.Equal("未分類", created.Name);
        var sections = (await _svc.GetGroupsAsync()).Single().Sections;
        Assert.Equal(new[] { "仕事", "家庭", "未分類" }, sections.Select(s => s.Name));

        // 2 回目は作らず、同じものを返す
        Assert.Equal(created.Id, (await _svc.GetOrCreateDefaultSectionAsync(g.Id)).Id);
        Assert.Equal(3, (await _svc.GetGroupsAsync()).Single().Sections.Count);
    }

    [Fact]
    public async Task DefaultSection_PicksTheFirstWhenThereAreSeveral()
    {
        var g = await _svc.CreateGroupAsync("G");
        await _svc.CreateSectionAsync(g.Id, "未分類");
        var section = await _svc.GetOrCreateDefaultSectionAsync(g.Id);
        Assert.Equal(g.Sections.Single().Id, section.Id);
    }

    [Fact]
    public async Task DefaultSection_UnknownGroup_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.GetOrCreateDefaultSectionAsync(Guid.NewGuid()));
    [Fact]
    public async Task Tags_AreSharedAcrossGroups_AndFilterAnyAll()
    {
        var s1 = await NewSection("G1");
        var s2 = await NewSection("G2");
        var a = await _svc.CreateTaskAsync(s1.Id, "a");   // tag x,y
        var b = await _svc.CreateTaskAsync(s2.Id, "b");   // tag x
        var c = await _svc.CreateTaskAsync(s2.Id, "c");   // tag y
        var x = await _svc.AddTagToTaskAsync(a.Id, "x");
        var y = await _svc.AddTagToTaskAsync(a.Id, "y");
        await _svc.AddTagToTaskAsync(b.Id, "x");
        await _svc.AddTagToTaskAsync(c.Id, "y");

        var any = await _svc.QueryTasksAsync(new TaskFilter { TagIds = new[] { x.Id, y.Id }, TagMode = TagMatchMode.Any });
        Assert.Equal(new[] { "a", "b", "c" }, any.Select(t => t.Title).OrderBy(v => v));

        var all = await _svc.QueryTasksAsync(new TaskFilter { TagIds = new[] { x.Id, y.Id }, TagMode = TagMatchMode.All });
        Assert.Equal("a", Assert.Single(all).Title);

        var onlyX = await _svc.QueryTasksAsync(new TaskFilter { TagIds = new[] { x.Id } });
        Assert.Equal(new[] { "a", "b" }, onlyX.Select(t => t.Title).OrderBy(v => v));
    }

    // ───────── 検索 ─────────

    [Fact]
    public async Task Search_MatchesTitleDescriptionSubtaskAndTag()
    {
        var s = await NewSection();
        var byTitle = await _svc.CreateTaskAsync(s.Id, "設計レビュー");
        var byDesc = await _svc.CreateTaskAsync(s.Id, "x1");
        await _svc.UpdateTaskAsync(byDesc.Id, "x1", "メモ: 設計の見直し");
        var bySub = await _svc.CreateTaskAsync(s.Id, "x2");
        await _svc.AddSubtaskAsync(bySub.Id, "設計資料を集める");
        var byTag = await _svc.CreateTaskAsync(s.Id, "x3");
        await _svc.AddTagToTaskAsync(byTag.Id, "設計");
        await _svc.CreateTaskAsync(s.Id, "無関係");

        var r = await _svc.QueryTasksAsync(new TaskFilter { Keyword = "設計" });
        Assert.Equal(new[] { "x1", "x2", "x3", "設計レビュー" }, r.Select(t => t.Title).OrderBy(v => v, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Search_MultipleTerms_AreAnded_AndCaseInsensitiveForAscii()
    {
        var s = await NewSection();
        await _svc.CreateTaskAsync(s.Id, "Write Report");
        await _svc.CreateTaskAsync(s.Id, "Write Code");
        var r = await _svc.QueryTasksAsync(new TaskFilter { Keyword = "write REPORT" });
        Assert.Equal("Write Report", Assert.Single(r).Title);
    }

    [Fact]
    public async Task Search_TreatsWildcardCharsLiterally()
    {
        var s = await NewSection();
        await _svc.CreateTaskAsync(s.Id, "100% done");
        await _svc.CreateTaskAsync(s.Id, "1000 done");
        var r = await _svc.QueryTasksAsync(new TaskFilter { Keyword = "100%" });
        Assert.Equal("100% done", Assert.Single(r).Title);
    }

    [Fact]
    public async Task Query_BySection_KeepsManualOrder_AndAppliesOtherFilters()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s1 = g.Sections.Single();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        var a = await _svc.CreateTaskAsync(s1.Id, "apple");
        var b = await _svc.CreateTaskAsync(s1.Id, "banana");
        await _svc.CreateTaskAsync(s2.Id, "apple in s2");
        await _svc.SetDueAsync(a.Id, new DateTime(2026, 12, 1), false);   // 期限順なら a が先、手動順なら b が先
        await _svc.ReorderTasksAsync(s1.Id, new[] { b.Id, a.Id });

        var r = await _svc.QueryTasksAsync(new TaskFilter { SectionId = s1.Id });
        Assert.Equal(new[] { "banana", "apple" }, r.Select(t => t.Title));

        var filtered = await _svc.QueryTasksAsync(new TaskFilter { SectionId = s1.Id, Keyword = "apple" });
        Assert.Equal("apple", Assert.Single(filtered).Title);
    }

    [Fact]
    public async Task Query_ReturnsGroupAndSectionNamesForDisplay()
    {
        var s = await NewSection("仕事");
        await _svc.CreateTaskAsync(s.Id, "t");
        var t = (await _svc.QueryTasksAsync(new TaskFilter())).Single();
        Assert.Equal("仕事", t.Section!.Group!.Name);
        Assert.Equal("未分類", t.Section.Name);
    }
}
