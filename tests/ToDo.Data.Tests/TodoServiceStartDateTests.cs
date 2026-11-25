using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>M14 G1: 開始日(D-033)。整合・「今日」からの除外・繰り返し・CSV・Markdown・マイグレーション。</summary>
public sealed class TodoServiceStartDateTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // ローカル = UTC + 9 時間(固定)。今日 = 2026-11-25
    private DateTime _utc = new(2026, 11, 25, 3, 0, 0, DateTimeKind.Utc);
    private DateTime Local => DateTime.SpecifyKind(_utc.AddHours(9), DateTimeKind.Unspecified);
    private static DateTime D(int month, int day) => new(2026, month, day);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;
    private Group _g = null!;
    private Section _s = null!;

    public TodoServiceStartDateTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private async Task<TaskItem> NewTask(string title = "t")
    {
        if (_g == null) { _g = await _svc.CreateGroupAsync("G"); _s = _g.Sections.Single(); }
        return await _svc.CreateTaskAsync(_s.Id, title);
    }

    private async Task<TaskItem> Get(Guid id) => (await _svc.GetTaskAsync(id))!;

    private async Task<List<string>> TodayTitles() =>
        (await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today })).Select(t => t.Title).OrderBy(x => x).ToList();

    // ───────── 設定・整合 ─────────

    [Fact] public async Task NewTask_HasNoStart() => Assert.Null((await NewTask()).StartDate);

    [Fact] public async Task SetStart_StoresTheDateOnly_AndClears()
    {
        var t = await NewTask();
        await _svc.SetStartAsync(t.Id, new DateTime(2026, 12, 3, 14, 30, 0));
        Assert.Equal(D(12, 3), (await Get(t.Id)).StartDate);
        await _svc.SetStartAsync(t.Id, null);
        Assert.Null((await Get(t.Id)).StartDate);
    }

    [Fact] public async Task SetStart_AfterDue_MovesDueToTheStartDay_KeepingTheTime()
    {
        var t = await NewTask();
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 12, 10, 17, 0, 0), hasTime: true);
        var adjusted = await _svc.SetStartAsync(t.Id, D(12, 15));
        Assert.Equal(DateAdjustment.DueAlignedToStart, adjusted);
        var full = await Get(t.Id);
        Assert.Equal(D(12, 15), full.StartDate);
        Assert.Equal(new DateTime(2026, 12, 15, 17, 0, 0), full.DueDate);
        Assert.True(full.DueHasTime);
    }

    [Fact] public async Task SetStart_BeforeDue_MovesNothing()
    {
        var t = await NewTask();
        await _svc.SetDueAsync(t.Id, D(12, 10), hasTime: false);
        Assert.Equal(DateAdjustment.None, await _svc.SetStartAsync(t.Id, D(12, 1)));
        Assert.Equal(D(12, 10), (await Get(t.Id)).DueDate);
    }

    [Fact] public async Task SetDue_BeforeStart_MovesStartToTheDueDay()
    {
        var t = await NewTask();
        await _svc.SetStartAsync(t.Id, D(12, 15));
        var adjusted = await _svc.SetDueAsync(t.Id, D(12, 10), hasTime: false);
        Assert.Equal(DateAdjustment.StartAlignedToDue, adjusted);
        var full = await Get(t.Id);
        Assert.Equal(D(12, 10), full.StartDate);
        Assert.Equal(D(12, 10), full.DueDate);
    }

    [Fact] public async Task SetDue_Cleared_KeepsTheStart()
    {
        var t = await NewTask();
        await _svc.SetStartAsync(t.Id, D(12, 3));
        await _svc.SetDueAsync(t.Id, D(12, 10), false);
        await _svc.SetDueAsync(t.Id, null, false);
        var full = await Get(t.Id);
        Assert.Null(full.DueDate);
        Assert.Equal(D(12, 3), full.StartDate);
    }

    // ───────── 「今日」からの除外 ─────────

    [Fact] public async Task Today_ExcludesFutureStart_EvenWhenDueToday()
    {
        var a = await NewTask("まだ");
        // 開始日は期限以前でなければならないので、期限も未来(12/1)・開始日は明日(11/26)にする
        await _svc.SetDueAsync(a.Id, D(12, 1), false);
        await _svc.SetStartAsync(a.Id, D(11, 26));
        await _svc.SetTaskTodayAsync(a.Id, true);                          // 「今日のタスク」でも、開始日が来るまでは出ない
        var b = await NewTask("普通");
        await _svc.SetDueAsync(b.Id, Local.Date, false);
        Assert.Equal(new List<string> { "普通" }, await TodayTitles());
    }

    [Fact] public async Task Today_IncludesTaskOnceTheStartDayArrives()
    {
        var a = await NewTask("a");
        await _svc.SetDueAsync(a.Id, D(11, 30), false);
        await _svc.SetStartAsync(a.Id, D(11, 26));
        await _svc.SetTaskTodayAsync(a.Id, true);
        Assert.Empty(await TodayTitles());
        _utc = _utc.AddDays(1);                                        // 11/26(開始日)
        Assert.Equal(new List<string> { "a" }, await TodayTitles());
    }

    [Fact] public async Task Today_StartToday_OrPast_OrNone_AreIncluded()
    {
        var today = await NewTask("今日開始"); await _svc.SetStartAsync(today.Id, Local.Date); await _svc.SetDueAsync(today.Id, Local.Date, false);
        var past = await NewTask("過去開始"); await _svc.SetStartAsync(past.Id, D(11, 20)); await _svc.SetDueAsync(past.Id, Local.Date, false);
        var none = await NewTask("開始なし"); await _svc.SetDueAsync(none.Id, Local.Date, false);
        Assert.Equal(new List<string> { "今日開始", "過去開始", "開始なし" }.OrderBy(x => x).ToList(), await TodayTitles());
    }

    [Fact] public async Task TodayCountAndProgress_DoNotCountFutureStart()
    {
        var a = await NewTask("a"); await _svc.SetDueAsync(a.Id, Local.Date, false);
        var b = await NewTask("b"); await _svc.SetDueAsync(b.Id, D(12, 1), false); await _svc.SetStartAsync(b.Id, D(11, 27)); await _svc.SetTaskTodayAsync(b.Id, true);
        Assert.Equal(1, await _svc.CountAsync(SmartView.Today));
        var p = await _svc.GetTodayProgressAsync();
        Assert.Equal(1, p.Total);
    }

    [Fact] public async Task Planned_Heatmap_IsNotAffectedByStart()
    {
        var b = await NewTask("b"); await _svc.SetDueAsync(b.Id, D(11, 28), false); await _svc.SetStartAsync(b.Id, D(11, 27));
        var counts = await _svc.GetPlannedCountsAsync(D(11, 20), D(12, 5));
        Assert.Equal(1, counts[D(11, 28)]);
        Assert.False(counts.ContainsKey(D(11, 27)));                   // 期間の全日を予定に数えない(D-031)
    }

    [Fact] public async Task Other_Views_IgnoreStart()
    {
        var a = await NewTask("a"); await _svc.SetDueAsync(a.Id, D(12, 1), false); await _svc.SetStartAsync(a.Id, D(11, 27)); await _svc.SetFlagAsync(a.Id, true);
        Assert.Single(await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All }));
        Assert.Single(await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Flagged }));
    }

    // ───────── 繰り返し ─────────

    [Fact] public async Task Recurrence_NextTask_ShiftsTheStartBySameDaysAsTheDue()
    {
        var t = await NewTask("日報");
        await _svc.SetDueAsync(t.Id, D(11, 25), false);
        await _svc.SetStartAsync(t.Id, D(11, 22));                     // 期限の 3 日前から
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Weekly, Interval = 1 });
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All })).Single(x => x.Id != t.Id);
        Assert.Equal(D(12, 2), next.DueDate!.Value.Date);
        Assert.Equal(D(11, 29), next.StartDate);                       // 期限と同じ 7 日ぶんずれる(3 日前のまま)
        Assert.Equal(D(11, 22), (await Get(t.Id)).StartDate);          // 完了した回は変えない
    }

    [Fact] public async Task Recurrence_NoStart_StaysNoStart()
    {
        var t = await NewTask();
        await _svc.SetDueAsync(t.Id, D(11, 25), false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 1 });
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All })).Single(x => x.Id != t.Id);
        Assert.Null(next.StartDate);
    }

    // ───────── CSV・Markdown ─────────

    [Fact] public async Task Csv_ExportThenImport_KeepsTheStart()
    {
        var t = await NewTask("A");
        await _svc.SetDueAsync(t.Id, D(12, 10), false);
        await _svc.SetStartAsync(t.Id, D(12, 1));
        var csvTasks = await _svc.GetCsvTasksAsync(_g.Id);
        Assert.Equal(D(12, 1), csvTasks.Single().Start);

        var preview = TaskCsv.Parse(TaskCsv.Write(csvTasks));
        var g2 = await _svc.CreateGroupAsync("G2");
        await _svc.ImportCsvAsync(g2.Id, preview.Rows);
        var imported = (await _svc.QueryTasksAsync(new TaskFilter { GroupId = g2.Id })).Single();
        Assert.Equal(D(12, 1), imported.StartDate);
        Assert.Equal(D(12, 10), imported.DueDate);
    }

    [Fact] public async Task Markdown_ShowsStartToDue()
    {
        var t = await NewTask("A");
        await _svc.SetDueAsync(t.Id, D(12, 10), false);
        await _svc.SetStartAsync(t.Id, D(12, 1));
        var md = MarkdownExporter.Write(await _svc.GetMarkdownGroupAsync(_g.Id));
        Assert.Contains("📅 2026-12-01 〜 2026-12-10", md);
    }

    // ───────── マイグレーション ─────────

    [Fact] public async Task Migration_AddsAnEmptyStartColumn_ForExistingRows()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(conn).Options;
        await using var db = new TodoDbContext(options);
        var migrator = db.GetService<Microsoft.EntityFrameworkCore.Migrations.IMigrator>();
        await migrator.MigrateAsync("20261119095256_InboxAndTodayTask");     // 開始日の前の版まで
        const string g = "11111111-1111-1111-1111-111111111111", st = "22222222-2222-2222-2222-222222222222",
            sec = "33333333-3333-3333-3333-333333333333", task = "44444444-4444-4444-4444-444444444444";
        const string ts = "2026-11-19 00:00:00";
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO Groups(Id,Name,Color,SortOrder,CreatedAt,UpdatedAt,IsSystem) VALUES('{g}','g','#808080',0,'{ts}','{ts}',0)");
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO Statuses(Id,GroupId,Name,Color,Kind,SortOrder) VALUES('{st}','{g}','未着手','#808080',0,0)");
        await db.Database.ExecuteSqlRawAsync($"INSERT INTO Sections(Id,GroupId,Name,SortOrder) VALUES('{sec}','{g}','s',0)");
        await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO Tasks(Id,SectionId,StatusId,Title,Description,SortOrder,CreatedAt,UpdatedAt) VALUES('{task}','{sec}','{st}','旧','',0,'{ts}','{ts}')");
        await db.Database.MigrateAsync();                                       // 最新まで(開始日の追加)
        var t = await db.Tasks.AsNoTracking().SingleAsync();
        Assert.Equal("旧", t.Title);
        Assert.Null(t.StartDate);
    }
}
