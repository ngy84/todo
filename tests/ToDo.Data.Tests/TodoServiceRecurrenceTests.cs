using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.4.0: 繰り返しタスク(完了時の次回生成)。</summary>
public sealed class TodoServiceRecurrenceTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    // 固定の「今」: 2026-06-15(月) 12:00
    private static readonly DateTime LocalNow = new(2026, 6, 15, 12, 0, 0);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceRecurrenceTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, localNow: () => LocalNow);
    }

    public void Dispose() => _conn.Dispose();

    private static Recurrence Daily(int interval = 1) => new() { Pattern = RecurrencePattern.Daily, Interval = interval };

    private async Task<(Group g, Section s)> NewSection()
    {
        var g = await _svc.CreateGroupAsync("G");
        return (g, g.Sections.Single());
    }

    private async Task<TaskItem> RecurringTask(Section s, Recurrence rule, DateTime due, bool hasTime = false, string title = "t")
    {
        var t = await _svc.CreateTaskAsync(s.Id, title);
        await _svc.SetDueAsync(t.Id, due, hasTime);
        await _svc.SetRecurrenceAsync(t.Id, rule);
        return t;
    }

    private async Task<List<TaskItem>> All() => await _svc.QueryTasksAsync(new TaskFilter());

    // ───────── 設定 ─────────

    [Fact]
    public async Task SetRecurrence_RequiresDueDate()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        var ex = await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetRecurrenceAsync(t.Id, Daily()));
        Assert.Contains("期限", ex.Message);
    }

    [Fact]
    public async Task SetRecurrence_RejectsInvalidRule()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await Assert.ThrowsAsync<TodoRuleException>(() =>
            _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 0 }));
    }

    [Fact]
    public async Task DueCannotBeClearedWhileRecurring_ButCanAfterRemoval()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetDueAsync(t.Id, null, false));

        await _svc.SetRecurrenceAsync(t.Id, null);
        await _svc.SetDueAsync(t.Id, null, false);
        Assert.Null((await _svc.GetTaskAsync(t.Id))!.DueDate);
    }

    [Fact]
    public async Task SetRecurrence_ReplacesRuleButKeepsIndex()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await _svc.CompleteTaskAsync(t.Id);
        var second = (await All()).Single(x => x.Id != t.Id);
        Assert.Equal(2, second.Recurrence!.Index);

        await _svc.SetRecurrenceAsync(second.Id, new Recurrence { Pattern = RecurrencePattern.Weekly, Interval = 2 });
        var changed = (await _svc.GetTaskAsync(second.Id))!.Recurrence!;
        Assert.Equal(RecurrencePattern.Weekly, changed.Pattern);
        Assert.Equal(2, changed.Interval);
        Assert.Equal(2, changed.Index);
    }

    // ───────── 完了時の次回生成 ─────────

    [Fact]
    public async Task Complete_GeneratesNextTask_AndKeepsCompletedOneAsHistory()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15), title: "日報");
        await _svc.UpdateTaskAsync(t.Id, "日報", "メモ");
        await _svc.SetFlagAsync(t.Id, true);
        await _svc.AddTagToTaskAsync(t.Id, "仕事");
        var sub1 = await _svc.AddSubtaskAsync(t.Id, "a");
        await _svc.AddSubtaskAsync(t.Id, "b");
        await _svc.SetSubtaskDoneAsync(sub1.Id, true);

        await _svc.CompleteTaskAsync(t.Id);

        var tasks = await All();
        Assert.Equal(2, tasks.Count);

        var done = tasks.Single(x => x.Id == t.Id);
        Assert.Equal(StatusKind.Done, done.Status!.Kind);
        Assert.NotNull(done.SeriesId);

        var next = tasks.Single(x => x.Id != t.Id);
        Assert.Equal("日報", next.Title);
        Assert.Equal("メモ", next.Description);
        Assert.True(next.Flag);
        Assert.Equal(new[] { "仕事" }, next.Tags.Select(x => x.Name));
        Assert.Equal(StatusKind.NotStarted, next.Status!.Kind);
        Assert.Null(next.CompletedAt);
        Assert.Equal(new DateTime(2026, 6, 16), next.DueDate);
        Assert.Equal(s.Id, next.SectionId);
        Assert.Equal(done.SeriesId, next.SeriesId);
        Assert.Equal(2, next.Recurrence!.Index);

        // サブタスクは未完了に戻して引き継ぐ
        Assert.Equal(new[] { "a", "b" }, next.Subtasks.Select(x => x.Title));
        Assert.All(next.Subtasks, x => Assert.False(x.IsDone));
        // 元のタスクのサブタスクはそのまま
        Assert.Equal(1, done.Subtasks.Count(x => x.IsDone));
    }

    [Fact]
    public async Task Complete_NonRecurringTask_GeneratesNothing()
    {
        var (_, s) = await NewSection();
        var t = await _svc.CreateTaskAsync(s.Id, "t");
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 6, 15), false);
        await _svc.CompleteTaskAsync(t.Id);
        Assert.Single(await All());
    }

    [Fact]
    public async Task Complete_KeepsTimeOfDayOfDueDate()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15, 9, 30, 0), hasTime: true);
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await All()).Single(x => x.Id != t.Id);
        Assert.Equal(new DateTime(2026, 6, 16, 9, 30, 0), next.DueDate);
        Assert.True(next.DueHasTime);
    }

    [Fact]
    public async Task Complete_Late_DoesNotCreatePastDueDate()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 1));   // 「今日」は 6/15
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await All()).Single(x => x.Id != t.Id);
        Assert.Equal(new DateTime(2026, 6, 15), next.DueDate);
    }

    [Fact]
    public async Task Complete_CompletionBasis_CountsFromToday()
    {
        var (_, s) = await NewSection();
        var rule = new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 7, Basis = RecurrenceBasis.CompletionDate };
        var t = await RecurringTask(s, rule, new DateTime(2026, 6, 10));
        await _svc.CompleteTaskAsync(t.Id);
        var next = (await All()).Single(x => x.Id != t.Id);
        Assert.Equal(new DateTime(2026, 6, 22), next.DueDate);
    }

    [Fact]
    public async Task Complete_CountLimit_StopsAfterTheTotalNumberOfOccurrences()
    {
        var (_, s) = await NewSection();
        var rule = new Recurrence { Pattern = RecurrencePattern.Daily, EndType = RecurrenceEnd.Count, EndCount = 2 };
        var first = await RecurringTask(s, rule, new DateTime(2026, 6, 15));

        await _svc.CompleteTaskAsync(first.Id);               // 2 回目を生成
        var second = (await All()).Single(x => x.Id != first.Id);
        await _svc.CompleteTaskAsync(second.Id);              // 3 回目は生成しない

        Assert.Equal(2, (await All()).Count);
    }

    [Fact]
    public async Task Complete_UntilLimit_StopsAfterEndDate()
    {
        var (_, s) = await NewSection();
        var rule = new Recurrence { Pattern = RecurrencePattern.Daily, EndType = RecurrenceEnd.Until, EndUntil = new DateTime(2026, 6, 16) };
        var first = await RecurringTask(s, rule, new DateTime(2026, 6, 15));

        await _svc.CompleteTaskAsync(first.Id);               // 6/16 は終了日以内 → 生成
        var second = (await All()).Single(x => x.Id != first.Id);
        Assert.Equal(new DateTime(2026, 6, 16), second.DueDate);

        await _svc.CompleteTaskAsync(second.Id);              // 6/17 は終了日の後 → 生成しない
        Assert.Equal(2, (await All()).Count);
    }

    [Fact]
    public async Task Complete_AfterRemovingRecurrence_GeneratesNothing()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await _svc.SetRecurrenceAsync(t.Id, null);
        await _svc.CompleteTaskAsync(t.Id);
        Assert.Single(await All());
    }

    // ───────── どの経路で完了しても生成される ─────────

    [Fact]
    public async Task KanbanMoveToDoneColumn_Generates()
    {
        var (g, s) = await NewSection();
        var done = (await _svc.GetStatusesAsync(g.Id)).Single(x => x.Kind == StatusKind.Done);
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));

        await _svc.MoveTaskInKanbanAsync(t.Id, done.Id, null);

        Assert.Equal(2, (await All()).Count);
    }

    [Fact]
    public async Task StatusChangeToCustomDoneStatus_Generates()
    {
        var (g, s) = await NewSection();
        var shipped = await _svc.AddStatusAsync(g.Id, "リリース済み", StatusKind.Done);
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));

        await _svc.SetTaskStatusAsync(t.Id, shipped.Id);

        Assert.Equal(2, (await All()).Count);
    }

    [Fact]
    public async Task MovingBetweenNonDoneStatuses_DoesNotGenerate()
    {
        var (g, s) = await NewSection();
        var doing = (await _svc.GetStatusesAsync(g.Id)).Single(x => x.Kind == StatusKind.InProgress);
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await _svc.SetTaskStatusAsync(t.Id, doing.Id);
        Assert.Single(await All());
    }

    // ───────── 未完了に戻した場合 ─────────

    [Fact]
    public async Task ReopenAndCompleteAgain_DoesNotDuplicateTheNextTask()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        Assert.False(await _svc.HasSuccessorAsync(t.Id));

        await _svc.CompleteTaskAsync(t.Id);
        Assert.True(await _svc.HasSuccessorAsync(t.Id));

        await _svc.ReopenTaskAsync(t.Id);                      // 生成済みの次回タスクは自動では削除しない
        Assert.Equal(2, (await All()).Count);

        await _svc.CompleteTaskAsync(t.Id);                    // 再完了しても重複して生成しない
        Assert.Equal(2, (await All()).Count);
    }

    // ───────── 削除・その他 ─────────

    [Fact]
    public async Task DeleteTask_RemovesItsRecurrence()
    {
        var (_, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15));
        await _svc.DeleteTaskAsync(t.Id);
        await using var db = _factory.CreateDbContext();
        Assert.Empty(db.Recurrences);
    }

    [Fact]
    public async Task GeneratedTask_AppearsAtEndOfSectionAndNotStartedColumn()
    {
        var (g, s) = await NewSection();
        var t = await RecurringTask(s, Daily(), new DateTime(2026, 6, 15), title: "rec");
        var other = await _svc.CreateTaskAsync(s.Id, "other");
        await _svc.CompleteTaskAsync(t.Id);

        var inSection = await _svc.GetTasksAsync(s.Id);
        Assert.Equal("rec", inSection.Last().Title);               // 末尾に追加される
        Assert.Equal(StatusKind.NotStarted, inSection.Last().Status!.Kind);

        var column = (await _svc.QueryTasksAsync(new TaskFilter { GroupId = g.Id, OrderForKanban = true }))
            .Where(x => x.Status!.Kind == StatusKind.NotStarted).Select(x => x.Title).ToList();
        Assert.Equal("rec", column.Last());
    }

    [Fact]
    public async Task WeeklyRule_GeneratesOnNextSelectedWeekday()
    {
        var (_, s) = await NewSection();
        var rule = new Recurrence
        {
            Pattern = RecurrencePattern.Weekly,
            WeekdayMask = Recurrence.MaskOf(DayOfWeek.Monday) | Recurrence.MaskOf(DayOfWeek.Wednesday),
        };
        var t = await RecurringTask(s, rule, new DateTime(2026, 6, 15));    // 月
        await _svc.CompleteTaskAsync(t.Id);                                  // 今日 6/15 に完了 → 次は水 6/17
        var next = (await All()).Single(x => x.Id != t.Id);
        Assert.Equal(new DateTime(2026, 6, 17), next.DueDate);
    }
}
