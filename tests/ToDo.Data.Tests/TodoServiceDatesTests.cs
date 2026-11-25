using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.18.6: ガントのドラッグ編集の保存(開始日と期限を一度に保存し、直前の値を返す。D-033)。</summary>
public sealed class TodoServiceDatesTests : IDisposable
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
    private static DateTime D(int m, int d) => new(2026, m, d);

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;
    private Group? _g;
    private Section _s = null!;

    public TodoServiceDatesTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, now: () => _utc, localNow: () => Local);
    }

    public void Dispose() => _conn.Dispose();

    private async Task<TaskItem> NewTask(string title = "t", DateTime? start = null, DateTime? due = null, bool hasTime = false)
    {
        if (_g == null) { _g = await _svc.CreateGroupAsync("G"); _s = _g.Sections.Single(); }
        var t = await _svc.CreateTaskAsync(_s.Id, title);
        if (due != null) await _svc.SetDueAsync(t.Id, due, hasTime);
        if (start != null) await _svc.SetStartAsync(t.Id, start);
        return t;
    }

    private async Task<TaskItem> Get(Guid id) => (await _svc.GetTaskAsync(id))!;

    // ───────── 取得・保存・直前の値 ─────────

    [Fact] public async Task Get_ReturnsStartDueAndTimeFlag()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10).AddHours(17), hasTime: true);
        Assert.Equal(new TaskDates(D(12, 1), D(12, 10).AddHours(17), true), await _svc.GetTaskDatesAsync(t.Id));
    }

    [Fact] public async Task Get_TaskWithoutDates_IsAllEmpty()
    {
        var t = await NewTask();
        Assert.Equal(new TaskDates(null, null, false), await _svc.GetTaskDatesAsync(t.Id));
    }

    [Fact] public async Task Set_SavesBothAtOnce_AndReturnsThePreviousValues()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10));
        var previous = await _svc.SetTaskDatesAsync(t.Id, D(12, 4), D(12, 13));
        Assert.Equal(new TaskDates(D(12, 1), D(12, 10), false), previous);
        Assert.Equal(new TaskDates(D(12, 4), D(12, 13), false), await _svc.GetTaskDatesAsync(t.Id));
    }

    [Fact] public async Task Undo_RestoresExactly_IncludingTheDueTime_AndRedoWorks()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10).AddHours(17), hasTime: true);
        var before = await _svc.GetTaskDatesAsync(t.Id);
        var undo = await _svc.SetTaskDatesAsync(t.Id, D(12, 4), D(12, 13).AddHours(17));       // 3 日動かす
        Assert.Equal(before, undo);
        var redo = await _svc.SetTaskDatesAsync(t.Id, undo);                                    // 元に戻す
        Assert.Equal(before, await _svc.GetTaskDatesAsync(t.Id));
        Assert.Equal(new TaskDates(D(12, 4), D(12, 13).AddHours(17), true), redo);              // やり直し用の値
    }

    [Fact] public async Task Undo_OfSpanCreatedFromDueOnly_RemovesTheStart()
    {
        var t = await NewTask(due: D(12, 10));
        var undo = await _svc.SetTaskDatesAsync(t.Id, D(12, 7), D(12, 10));
        Assert.Equal(new TaskDates(null, D(12, 10), false), undo);
        await _svc.SetTaskDatesAsync(t.Id, undo);
        Assert.Null((await Get(t.Id)).StartDate);
    }

    // ───────── 期限の時刻 ─────────

    [Fact] public async Task MovingATimedDue_KeepsItTimed()
    {
        var t = await NewTask(due: D(12, 10).AddHours(17), hasTime: true);
        await _svc.SetTaskDatesAsync(t.Id, null, D(12, 12).AddHours(17));
        var full = await Get(t.Id);
        Assert.True(full.DueHasTime);
        Assert.Equal(D(12, 12).AddHours(17), full.DueDate);
    }

    [Fact] public async Task CreatingADueFromStartOnly_IsDateOnly()
    {
        var t = await NewTask(start: D(12, 1));
        await _svc.SetTaskDatesAsync(t.Id, D(12, 1), D(12, 6).AddHours(9));        // 時刻は捨てる(期限が無かったので日付だけ)
        var full = await Get(t.Id);
        Assert.False(full.DueHasTime);
        Assert.Equal(D(12, 6), full.DueDate);
    }

    [Fact] public async Task ExplicitHasTime_Overrides()
    {
        var t = await NewTask(due: D(12, 10));
        await _svc.SetTaskDatesAsync(t.Id, null, D(12, 10).AddHours(8).AddMinutes(30), dueHasTime: true);
        var full = await Get(t.Id);
        Assert.True(full.DueHasTime);
        Assert.Equal(D(12, 10).AddHours(8).AddMinutes(30), full.DueDate);
    }

    [Fact] public async Task ClearingTheDue_ClearsTheTimeFlag()
    {
        var t = await NewTask(due: D(12, 10).AddHours(17), hasTime: true);
        await _svc.SetTaskDatesAsync(t.Id, null, null);
        var full = await Get(t.Id);
        Assert.Null(full.DueDate);
        Assert.False(full.DueHasTime);
    }

    // ───────── 規則 ─────────

    [Fact] public async Task RecurringTask_CannotLoseItsDue()
    {
        var t = await NewTask(due: D(12, 10));
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily, Interval = 1 });
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetTaskDatesAsync(t.Id, null, null));
        Assert.Equal(D(12, 10), (await Get(t.Id)).DueDate);                          // 変わっていない
        await _svc.SetTaskDatesAsync(t.Id, D(12, 8), D(12, 12));                      // 動かすのはよい
        Assert.Equal(D(12, 12), (await Get(t.Id)).DueDate);
    }

    [Fact] public async Task StartAfterDue_IsAlignedLikeTheDetailPane()
    {
        var t = await NewTask();
        await _svc.SetTaskDatesAsync(t.Id, D(12, 15), D(12, 10).AddHours(17), dueHasTime: true);
        var full = await Get(t.Id);
        Assert.Equal(D(12, 15), full.StartDate);
        Assert.Equal(D(12, 15).AddHours(17), full.DueDate);                          // 期限を開始日の日へ(時刻は保つ)
    }

    [Fact] public async Task StartIsStoredAsDateOnly()
    {
        var t = await NewTask();
        await _svc.SetTaskDatesAsync(t.Id, D(12, 1).AddHours(14), D(12, 5));
        Assert.Equal(D(12, 1), (await Get(t.Id)).StartDate);
    }

    [Fact] public async Task UnknownTask_Throws()
    {
        await NewTask();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetTaskDatesAsync(Guid.NewGuid(), D(12, 1), D(12, 2)));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.GetTaskDatesAsync(Guid.NewGuid()));
    }

    [Fact] public async Task OnlyDatesChange_NotifyTitleStatusAndUpdatedAtIsRefreshed()
    {
        var t = await NewTask("題名", due: D(12, 10));
        await _svc.SetNotifyAtAsync(t.Id, new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc));
        var before = await Get(t.Id);
        _utc = _utc.AddMinutes(5);
        await _svc.SetTaskDatesAsync(t.Id, D(12, 5), D(12, 12));
        var after = await Get(t.Id);
        Assert.Equal(before.NotifyAt, after.NotifyAt);
        Assert.Equal("題名", after.Title);
        Assert.Equal(before.StatusId, after.StatusId);
        Assert.Equal(before.Flag, after.Flag);
        Assert.True(after.UpdatedAt > before.UpdatedAt);
    }

    [Fact] public async Task CompletedTask_CanBeSavedByTheService_TheScreenDoesTheGating()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10));
        await _svc.CompleteTaskAsync(t.Id);
        await _svc.SetTaskDatesAsync(t.Id, D(12, 2), D(12, 11));
        Assert.Equal(new TaskDates(D(12, 2), D(12, 11), false), await _svc.GetTaskDatesAsync(t.Id));
    }

    // ───────── GanttEdit の結果をそのまま保存できる ─────────

    [Fact] public async Task GanttMove_SavesAndUndoes()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10).AddHours(17), hasTime: true);
        var cur = await _svc.GetTaskDatesAsync(t.Id);
        var moved = GanttEdit.MoveBy(cur.Start, cur.Due, GanttEdit.DaysForDelta(24, GanttScale.Day));   // 24 DIP = 1 日(日の段階)
        var undo = await _svc.SetTaskDatesAsync(t.Id, moved.Start, moved.Due);
        Assert.Equal(new TaskDates(D(12, 2), D(12, 11).AddHours(17), true), await _svc.GetTaskDatesAsync(t.Id));
        await _svc.SetTaskDatesAsync(t.Id, undo);
        Assert.Equal(cur, await _svc.GetTaskDatesAsync(t.Id));
    }

    [Fact] public async Task GanttResize_ClampedResultsAreStoredAsIs()
    {
        var t = await NewTask(start: D(12, 5), due: D(12, 10));
        var cur = await _svc.GetTaskDatesAsync(t.Id);
        var a = GanttEdit.ResizeStart(cur.Start, cur.Due, D(12, 20));              // 期限を越える → 期限の日で止まる
        await _svc.SetTaskDatesAsync(t.Id, a.Start, a.Due);
        Assert.Equal(new TaskDates(D(12, 10), D(12, 10), false), await _svc.GetTaskDatesAsync(t.Id));

        var b = GanttEdit.ResizeEndBy(D(12, 10), D(12, 10), 3);                    // キーボードで期限を 3 日後ろへ
        await _svc.SetTaskDatesAsync(t.Id, b.Start, b.Due);
        Assert.Equal(new TaskDates(D(12, 10), D(12, 13), false), await _svc.GetTaskDatesAsync(t.Id));
    }

    [Fact] public async Task GanttResizeOnStartOnly_CreatesASpan()
    {
        var t = await NewTask(start: D(12, 1));
        var r = GanttEdit.ResizeEnd(D(12, 1), null, D(12, 6));
        await _svc.SetTaskDatesAsync(t.Id, r.Start, r.Due);
        Assert.Equal(new TaskDates(D(12, 1), D(12, 6), false), await _svc.GetTaskDatesAsync(t.Id));
    }

    // ───────── 他の機能との関係 ─────────

    [Fact] public async Task MovingTheStartIntoTheFuture_RemovesTheTaskFromToday_AndBackBringsItBack()
    {
        var t = await NewTask(due: Local.Date, start: Local.Date);                  // 期限も開始日も今日
        Assert.Single(await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today }));
        // 開始日と期限を 3 日後へ動かす(全体の移動)→ 期限が今日ではなくなる
        var moved = GanttEdit.MoveBy(Local.Date, Local.Date, 3);
        await _svc.SetTaskDatesAsync(t.Id, moved.Start, moved.Due);
        Assert.Empty(await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today }));
        // 元に戻す
        await _svc.SetTaskDatesAsync(t.Id, Local.Date, Local.Date);
        Assert.Single(await _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today }));
    }

    [Fact] public async Task GanttEdit_ResultsNeverTriggerANormalizeAdjustment()
    {
        var t = await NewTask(start: D(12, 1), due: D(12, 10));
        var cur = await _svc.GetTaskDatesAsync(t.Id);
        foreach (var r in new[]
        {
            GanttEdit.MoveBy(cur.Start, cur.Due, -5),
            GanttEdit.ResizeStart(cur.Start, cur.Due, D(12, 30)),
            GanttEdit.ResizeEnd(cur.Start, cur.Due, D(11, 1)),
        })
        {
            await _svc.SetTaskDatesAsync(t.Id, r.Start, r.Due);
            var saved = await _svc.GetTaskDatesAsync(t.Id);
            Assert.Equal(r.Start, saved.Start);               // 保存で動かされていない
            Assert.Equal(r.Due, saved.Due);
        }
    }
}
