using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.10.0: CSV のインポート / エクスポートと Markdown 出力用のデータ(M10-4・M11)。</summary>
public sealed class TodoServiceCsvTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private DateTime _utc = new(2026, 11, 19, 3, 0, 0, DateTimeKind.Utc);
    private DateTime Local => DateTime.SpecifyKind(_utc.AddHours(9), DateTimeKind.Unspecified);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceCsvTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private static CsvImportRow Row(string title, string section = "", string status = "", DateTime? due = null, bool hasTime = false,
        DateTime? notify = null, string[]? tags = null, bool flag = false, bool today = false, string memo = "", string[]? subs = null, int line = 2) =>
        new(line, new CsvTask(title, section, status, due, hasTime, notify, tags ?? Array.Empty<string>(), flag, today, memo, subs ?? Array.Empty<string>()));

    private async Task<List<TaskItem>> InGroup(Guid groupId) => await _svc.QueryTasksAsync(new TaskFilter { GroupId = groupId });

    // ───────── 取り込み ─────────

    [Fact]
    public async Task Import_CreatesTasks_WithAllFields()
    {
        var g = await _svc.CreateGroupAsync("G");
        var due = new DateTime(2026, 12, 1, 17, 0, 0);
        var notify = new DateTime(2026, 12, 1, 9, 0, 0);
        var r = await _svc.ImportCsvAsync(g.Id, new[]
        {
            Row("レポート", "仕事", "進行中", due, true, notify, new[] { "重要", "報告" }, flag: true, today: true, memo: "メモ", subs: new[] { "a", "b" }),
        });
        Assert.Equal(new CsvImportResult(1, 1, 0), r);

        var t = (await InGroup(g.Id)).Single();
        Assert.Equal("レポート", t.Title);
        Assert.Equal("仕事", t.Section!.Name);
        Assert.Equal("進行中", t.Status!.Name);
        Assert.Equal(due, t.DueDate);
        Assert.True(t.DueHasTime);
        Assert.Equal(NotifyRules.ToUtc(notify), t.NotifyAt);
        Assert.Equal(new[] { "報告", "重要" }, t.Tags.Select(x => x.Name).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        Assert.True(t.Flag);
        Assert.Equal(Local.Date, t.TodayOn);
        Assert.Equal("メモ", t.Description);
        Assert.Equal(new[] { "a", "b" }, t.Subtasks.OrderBy(s => s.SortOrder).Select(s => s.Title).ToArray());
    }

    [Fact]
    public async Task Import_MatchesSectionsByName_IgnoringCase_AndCreatesMissingOnes()
    {
        var g = await _svc.CreateGroupAsync("G");
        var existing = await _svc.CreateSectionAsync(g.Id, "Design");
        var r = await _svc.ImportCsvAsync(g.Id, new[] { Row("A", "design"), Row("B", "New"), Row("C", "NEW"), Row("D") });
        Assert.Equal(4, r.Created);
        Assert.Equal(1, r.SectionsCreated);                  // New だけ作る。Design は既存、空欄は既定の「未分類」
        var tasks = await InGroup(g.Id);
        Assert.Equal(existing.Id, tasks.Single(t => t.Title == "A").SectionId);
        Assert.Equal(tasks.Single(t => t.Title == "B").SectionId, tasks.Single(t => t.Title == "C").SectionId);
        Assert.Equal("未分類", tasks.Single(t => t.Title == "D").Section!.Name);
    }

    [Fact]
    public async Task Import_EmptySection_CreatesTheDefaultSection_WhenTheGroupHasNone()
    {
        var g = await _svc.CreateGroupAsync("G");
        await _svc.RenameSectionAsync(g.Sections[0].Id, "別名");
        var r = await _svc.ImportCsvAsync(g.Id, new[] { Row("A") });
        Assert.Equal(1, r.SectionsCreated);
        Assert.Equal("未分類", (await InGroup(g.Id)).Single().Section!.Name);
    }

    [Fact]
    public async Task Import_StatusByName_UnknownFallsBackToNotStarted_AndDoneGetsCompletedAt()
    {
        var g = await _svc.CreateGroupAsync("G");
        var statuses = await _svc.GetStatusesAsync(g.Id);
        var done = statuses.First(s => s.Kind == StatusKind.Done);
        var r = await _svc.ImportCsvAsync(g.Id, new[] { Row("A", status: done.Name.ToLowerInvariant()), Row("B", status: "存在しない"), Row("C") });
        Assert.Equal(1, r.UnknownStatuses);
        var tasks = await InGroup(g.Id);
        var a = tasks.Single(t => t.Title == "A");
        Assert.Equal(done.Id, a.StatusId);
        Assert.NotNull(a.CompletedAt);
        Assert.Equal(StatusKind.NotStarted, tasks.Single(t => t.Title == "B").Status!.Kind);
        Assert.Null(tasks.Single(t => t.Title == "C").CompletedAt);
    }

    [Fact]
    public async Task Import_ReusesExistingTags_IgnoringCase_AndCreatesNewOnes()
    {
        var g = await _svc.CreateGroupAsync("G");
        var seed = await _svc.CreateTaskAsync(g.Sections[0].Id, "既存");
        await _svc.AddTagToTaskAsync(seed.Id, "Urgent");
        await _svc.ImportCsvAsync(g.Id, new[] { Row("A", tags: new[] { "urgent", "新規" }), Row("B", tags: new[] { "新規" }) });
        var tags = await _svc.GetTagsAsync();
        Assert.Equal(2, tags.Count);                           // Urgent(再利用)と 新規
        Assert.Equal(2, (await InGroup(g.Id)).Count(t => t.Tags.Any(x => x.Name == "新規")));
    }

    [Fact]
    public async Task Import_AppendsAfterExistingTasks_InFileOrder()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s = g.Sections[0];
        await _svc.CreateTaskAsync(s.Id, "既存");
        await _svc.ImportCsvAsync(g.Id, new[] { Row("A"), Row("B"), Row("C") });
        var list = await _svc.GetTasksAsync(s.Id);
        Assert.Equal(new[] { "既存", "A", "B", "C" }, list.Select(t => t.Title).ToArray());
        Assert.Equal(list.Count, list.Select(t => t.KanbanOrder).Distinct().Count());
    }

    [Fact]
    public async Task Import_IntoInbox_UsesTheOnlySection_IgnoringSectionNames()
    {
        var inbox = await _svc.GetOrCreateInboxAsync();
        var r = await _svc.ImportCsvAsync(inbox.Id, new[] { Row("A", "どこか"), Row("B") });
        Assert.Equal(0, r.SectionsCreated);
        Assert.Equal(2, (await InGroup(inbox.Id)).Count);
        Assert.Single((await _svc.GetGroupsAsync()).Single(x => x.Id == inbox.Id).Sections);
    }

    [Fact]
    public async Task Import_Empty_DoesNothing()
    {
        var g = await _svc.CreateGroupAsync("G");
        Assert.Equal(new CsvImportResult(0, 0, 0), await _svc.ImportCsvAsync(g.Id, Array.Empty<CsvImportRow>()));
    }

    [Fact]
    public async Task Import_OverTheLimit_IsRejected_AndNothingIsAdded()
    {
        var g = await _svc.CreateGroupAsync("G");
        var rows = Enumerable.Range(1, TaskCsv.MaxRows + 1).Select(i => Row("T" + i)).ToList();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.ImportCsvAsync(g.Id, rows));
        Assert.Empty(await InGroup(g.Id));
    }

    [Fact]
    public async Task Import_UnknownGroup_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.ImportCsvAsync(Guid.NewGuid(), new[] { Row("A") }));

    [Fact]
    public async Task Import_ThousandRows_IsFast()
    {
        var g = await _svc.CreateGroupAsync("G");
        var rows = Enumerable.Range(1, TaskCsv.MaxRows).Select(i => Row("T" + i, "S" + (i % 5), tags: new[] { "t" + (i % 7) }, subs: new[] { "x" })).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await _svc.ImportCsvAsync(g.Id, rows);
        Assert.Equal(TaskCsv.MaxRows, r.Created);
        Assert.True(sw.ElapsedMilliseconds < 10_000, $"{sw.ElapsedMilliseconds} ms");
    }

    // ───────── 書き出しと往復 ─────────

    [Fact]
    public async Task Export_ReturnsTasksInSectionThenManualOrder_IncludingDone()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s1 = g.Sections[0].Id;
        var s2 = (await _svc.CreateSectionAsync(g.Id, "S2")).Id;
        var b = await _svc.CreateTaskAsync(s2, "B");
        var a = await _svc.CreateTaskAsync(s1, "A");
        var c = await _svc.CreateTaskAsync(s1, "C");
        await _svc.CompleteTaskAsync(c.Id);
        var rows = await _svc.GetCsvTasksAsync(g.Id);
        Assert.Equal(new[] { "A", "C", "B" }, rows.Select(r => r.Title).ToArray());
        Assert.Equal(new[] { "未分類", "未分類", "S2" }, rows.Select(r => r.Section).ToArray());
    }

    [Fact]
    public async Task Export_SingleSection_OnlyThatSection()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s2 = (await _svc.CreateSectionAsync(g.Id, "S2")).Id;
        await _svc.CreateTaskAsync(g.Sections[0].Id, "A");
        await _svc.CreateTaskAsync(s2, "B");
        Assert.Equal(new[] { "B" }, (await _svc.GetCsvTasksAsync(g.Id, s2)).Select(r => r.Title).ToArray());
    }

    [Fact]
    public async Task Export_Inbox_HasNoSectionNames()
    {
        await _svc.CreateInboxTaskAsync("突発", today: true);
        var inbox = await _svc.GetOrCreateInboxAsync();
        var rows = await _svc.GetCsvTasksAsync(inbox.Id);
        Assert.Equal("", rows.Single().Section);
        Assert.True(rows.Single().Today);
    }

    [Fact]
    public async Task Export_ThenImportIntoAnotherGroup_RoundTripsThroughCsvText()
    {
        var g = await _svc.CreateGroupAsync("元");
        var s2 = (await _svc.CreateSectionAsync(g.Id, "設計")).Id;
        var t = await _svc.CreateTaskAsync(s2, "レポート, \"重要\"");
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 12, 1, 17, 0, 0), true);
        await _svc.SetNotifyAtAsync(t.Id, NotifyRules.ToUtc(new DateTime(2026, 12, 1, 9, 0, 0)));
        await _svc.SetFlagAsync(t.Id, true);
        await _svc.SetTaskTodayAsync(t.Id, true);
        await _svc.AddTagToTaskAsync(t.Id, "重要");
        await _svc.AddSubtaskAsync(t.Id, "構成");
        await _svc.AddSubtaskAsync(t.Id, "下書き");
        await _svc.UpdateTaskAsync(t.Id, "レポート, \"重要\"", "1 行目\n2 行目");
        await _svc.CompleteTaskAsync((await _svc.CreateTaskAsync(s2, "済んだ")).Id);

        var csv = TaskCsv.Write(await _svc.GetCsvTasksAsync(g.Id));
        var preview = TaskCsv.Parse(csv);
        Assert.Empty(preview.Errors);

        var g2 = await _svc.CreateGroupAsync("先");
        var r = await _svc.ImportCsvAsync(g2.Id, preview.Rows);
        Assert.Equal(2, r.Created);
        Assert.Equal(0, r.UnknownStatuses);

        var copy = (await InGroup(g2.Id)).Single(x => x.Title == "レポート, \"重要\"");
        Assert.Equal("設計", copy.Section!.Name);
        Assert.Equal(new DateTime(2026, 12, 1, 17, 0, 0), copy.DueDate);
        Assert.Equal(NotifyRules.ToUtc(new DateTime(2026, 12, 1, 9, 0, 0)), copy.NotifyAt);
        Assert.True(copy.Flag);
        Assert.NotNull(copy.TodayOn);
        Assert.Equal("1 行目\n2 行目", copy.Description);
        Assert.Equal(new[] { "構成", "下書き" }, copy.Subtasks.OrderBy(s => s.SortOrder).Select(s => s.Title).ToArray());
        Assert.Equal(new[] { "重要" }, copy.Tags.Select(x => x.Name).ToArray());
        Assert.Equal(StatusKind.Done, (await InGroup(g2.Id)).Single(x => x.Title == "済んだ").Status!.Kind);
    }

    // ───────── Markdown 用のデータ ─────────

    [Fact]
    public async Task MarkdownGroup_HasAllSections_WithTasksSubtasksAndMarks()
    {
        var g = await _svc.CreateGroupAsync("仕事");
        var s2 = (await _svc.CreateSectionAsync(g.Id, "空")).Id;
        var t = await _svc.CreateTaskAsync(g.Sections[0].Id, "A");
        await _svc.AddSubtaskAsync(t.Id, "子");
        await _svc.SetFlagAsync(t.Id, true);
        await _svc.AddTagToTaskAsync(t.Id, "x");
        await _svc.CompleteTaskAsync(t.Id);

        var md = await _svc.GetMarkdownGroupAsync(g.Id);
        Assert.Equal("仕事", md.Name);
        Assert.False(md.IsInbox);
        Assert.Equal(new[] { "未分類", "空" }, md.Sections.Select(s => s.Name).ToArray());
        var task = md.Sections[0].Tasks.Single();
        Assert.True(task.IsDone);
        Assert.True(task.Flag);
        Assert.Equal(new[] { "x" }, task.Tags);
        Assert.Equal("子", task.Subtasks.Single().Title);
        Assert.Empty(md.Sections[1].Tasks);

        var text = MarkdownExporter.Write(md);
        Assert.Contains("- [x] ⚑ A #x", text);
        Assert.Contains("  - [ ] 子", text);
    }

    [Fact]
    public async Task MarkdownGroup_SingleSection_OnlyThatOne()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s2 = (await _svc.CreateSectionAsync(g.Id, "S2")).Id;
        await _svc.CreateTaskAsync(g.Sections[0].Id, "A");
        await _svc.CreateTaskAsync(s2, "B");
        var md = await _svc.GetMarkdownGroupAsync(g.Id, s2);
        Assert.Equal("S2", md.Sections.Single().Name);
        Assert.Equal("B", md.Sections.Single().Tasks.Single().Title);
    }

    [Fact]
    public async Task MarkdownGroup_Inbox_IsMarkedAsInbox()
    {
        await _svc.CreateInboxTaskAsync("突発", today: true);
        var inbox = await _svc.GetOrCreateInboxAsync();
        var md = await _svc.GetMarkdownGroupAsync(inbox.Id);
        Assert.True(md.IsInbox);
        Assert.Equal("# 未分類\n\n- [ ] ☀ 突発\n", MarkdownExporter.Write(md));
    }

    [Fact]
    public async Task MarkdownGroup_UnknownGroup_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.GetMarkdownGroupAsync(Guid.NewGuid()));
}
