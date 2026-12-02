using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>一括操作の結果。</summary>
/// <param name="Changed">実際に変更・追加・削除した件数。</param>
/// <param name="Skipped">すでに目的の状態だった、または対象が見つからなかった件数。</param>
/// <param name="NextGenerated">完了に伴って繰り返しタスクの次回分を生成した件数。</param>
public sealed record BulkResult(int Changed, int Skipped, int NextGenerated = 0);

/// <summary>v0.9.0: 一括操作(M10。複数選択した完了・未完了・削除・移動・フラグ・今日のタスク、複数件の追加)。1 トランザクションで行う。</summary>
public partial class TodoService
{
    // SQLite の変数の上限(既定 999)に収めるための、IN 句に渡す ID の件数
    private const int BulkChunk = 400;

    private static List<Guid> DistinctIds(IEnumerable<Guid> ids) => ids.Distinct().ToList();

    /// <summary>
    /// 完了にする。すでに完了のタスクは変更しない。繰り返しタスクは、完了した各タスクで次回分を生成する(単体の完了と同じ規則)。
    /// </summary>
    public Task<BulkResult> CompleteTasksAsync(IEnumerable<Guid> taskIds) => SetKindBulkAsync(taskIds, StatusKind.Done);

    /// <summary>未完了(種別「未着手」の先頭ステータス)へ戻す。完了済みでないタスクは変更しない。</summary>
    public Task<BulkResult> ReopenTasksAsync(IEnumerable<Guid> taskIds) => SetKindBulkAsync(taskIds, StatusKind.NotStarted);

    private async Task<BulkResult> SetKindBulkAsync(IEnumerable<Guid> taskIds, StatusKind kind)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);

        await using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var statusesByGroup = new Dictionary<Guid, List<Status>>();
        var nextKanban = new Dictionary<Guid, int>();
        var changed = 0;
        var found = 0;
        var generated = 0;

        foreach (var chunk in ids.Chunk(BulkChunk))
        {
            var tasks = await db.Tasks.Include(t => t.Section).Include(t => t.Status).Include(t => t.Recurrence)
                .Where(t => chunk.Contains(t.Id)).ToListAsync();
            found += tasks.Count;
            foreach (var t in tasks)
            {
                var wasDone = t.Status!.Kind == StatusKind.Done;
                if (kind == StatusKind.Done ? wasDone : !wasDone) continue;   // すでに目的の状態

                var groupId = t.Section!.GroupId;
                if (!statusesByGroup.TryGetValue(groupId, out var statuses))
                    statusesByGroup[groupId] = statuses = await db.Statuses.Where(s => s.GroupId == groupId).ToListAsync();
                var st = StatusRules.FirstOfKind(statuses, kind) ?? throw new TodoRuleException("対応するステータスがありません。");

                if (t.StatusId != st.Id)
                {
                    if (!nextKanban.TryGetValue(st.Id, out var next)) next = await NextKanbanOrder(db, st.Id);
                    t.KanbanOrder = next;
                    nextKanban[st.Id] = next + 1;
                }
                ApplyStatus(t, st);
                changed++;

                if (kind == StatusKind.Done && t.Recurrence != null)
                {
                    // 次回分の並び順は DB の最大値から決めるため、直前までの変更を保存してから生成する
                    await db.SaveChangesAsync();
                    var before = db.ChangeTracker.Entries<TaskItem>().Count(e => e.State == EntityState.Added);
                    await GenerateNextOccurrenceAsync(db, t);
                    generated += db.ChangeTracker.Entries<TaskItem>().Count(e => e.State == EntityState.Added) - before;
                    await db.SaveChangesAsync();
                    nextKanban.Clear();   // 生成したタスクの分だけ最大値が進んだ
                }
            }
            await db.SaveChangesAsync();
        }

        await tx.CommitAsync();
        return new BulkResult(changed, ids.Count - changed, generated);
    }

    /// <summary>タスクを削除する(サブタスク・添付も一緒に)。添付の実体は最後にまとめて整理する。</summary>
    public async Task<BulkResult> DeleteTasksAsync(IEnumerable<Guid> taskIds)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);

        await using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var deleted = 0;
        foreach (var chunk in ids.Chunk(BulkChunk))
            deleted += await db.Tasks.Where(t => chunk.Contains(t.Id)).ExecuteDeleteAsync();
        await tx.CommitAsync();
        await PurgeOrphanAttachmentsAsync();
        return new BulkResult(deleted, ids.Count - deleted);
    }

    /// <summary>
    /// タスクを別のセクション(別グループ可)の末尾へ移す。渡した順に並べる。すでにそのセクションにあるタスクは動かさない。
    /// 別グループへ移すときはステータスを種別で対応づける(対応するものが無ければ全体を取り消して例外)。
    /// </summary>
    public async Task<BulkResult> MoveTasksAsync(IEnumerable<Guid> taskIds, Guid targetSectionId)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);

        await using var db = await _factory.CreateDbContextAsync();
        var target = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == targetSectionId) ?? throw NotFound("移動先セクション");
        var targetStatuses = await db.Statuses.Where(s => s.GroupId == target.GroupId).ToListAsync();
        await using var tx = await db.Database.BeginTransactionAsync();

        var order = await NextOrder(db.Tasks.Where(t => t.SectionId == targetSectionId).Select(t => (int?)t.SortOrder));
        var nextKanban = new Dictionary<Guid, int>();
        var tasksById = new Dictionary<Guid, TaskItem>();
        foreach (var chunk in ids.Chunk(BulkChunk))
            foreach (var t in await db.Tasks.Include(x => x.Section).Include(x => x.Status).Where(x => chunk.Contains(x.Id)).ToListAsync())
                tasksById[t.Id] = t;

        var changed = 0;
        foreach (var id in ids)   // 渡された順に末尾へ並べる
        {
            if (!tasksById.TryGetValue(id, out var t) || t.SectionId == targetSectionId) continue;
            if (t.Section!.GroupId != target.GroupId)
            {
                var mapped = StatusRules.MapToGroup(t.Status!, targetStatuses) ?? throw new TodoRuleException("移動先に対応するステータスがありません。");
                if (!nextKanban.TryGetValue(mapped.Id, out var next)) next = await NextKanbanOrder(db, mapped.Id);
                t.KanbanOrder = next;
                nextKanban[mapped.Id] = next + 1;
                ApplyStatus(t, mapped);
            }
            t.Section = null;
            t.SectionId = targetSectionId;
            t.SortOrder = order++;
            t.UpdatedAt = _now();
            changed++;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new BulkResult(changed, ids.Count - changed);
    }

    /// <summary>フラグを付ける / 外す。</summary>
    public async Task<BulkResult> SetTasksFlagAsync(IEnumerable<Guid> taskIds, bool flag)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);
        await using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var changed = 0;
        foreach (var chunk in ids.Chunk(BulkChunk))
            changed += await db.Tasks.Where(t => chunk.Contains(t.Id) && t.Flag != flag)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.Flag, flag).SetProperty(t => t.UpdatedAt, now));
        await tx.CommitAsync();
        return new BulkResult(changed, ids.Count - changed);
    }

    /// <summary>
    /// 期限を一括で設定する(null で解除)。単体の <see cref="SetDueAsync"/> と同じ規則: 開始日より前の期限にしたときは開始日を期限の日へ揃える(D-033)。
    /// 期限を解除するとき、繰り返しタスクは解除できないので変更せず「スキップ」に数える。すでに同じ期限のタスクも変更しない。
    /// 通知日時など、日付以外は変えない。
    /// </summary>
    public async Task<BulkResult> SetTasksDueAsync(IEnumerable<Guid> taskIds, DateTime? due, bool hasTime)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);

        DateTime? newDue = due is { } d
            ? DateTime.SpecifyKind(hasTime ? new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0) : d.Date, DateTimeKind.Unspecified)
            : null;
        var newHasTime = newDue != null && hasTime;

        await using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var changed = 0;
        foreach (var chunk in ids.Chunk(BulkChunk))
        {
            foreach (var t in await db.Tasks.Include(x => x.Recurrence).Where(x => chunk.Contains(x.Id)).ToListAsync())
            {
                if (newDue == null && t.Recurrence != null) continue;   // 繰り返しタスクの期限は解除できない
                var start = t.StartDate;
                if (newDue != null) start = TaskDateRules.Normalize(t.StartDate, newDue, DateEdited.Due).Start;
                if (t.DueDate == newDue && t.DueHasTime == newHasTime && t.StartDate == start) continue;

                t.DueDate = newDue;
                t.DueHasTime = newHasTime;
                t.StartDate = start is { } s ? DateTime.SpecifyKind(s, DateTimeKind.Unspecified) : null;
                t.UpdatedAt = now;
                changed++;
            }
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return new BulkResult(changed, ids.Count - changed);
    }

    /// <summary>「今日のタスク」に設定する / 外す。設定済みのタスクは設定日を変えない(単体の設定と同じ)。</summary>
    public async Task<BulkResult> SetTasksTodayAsync(IEnumerable<Guid> taskIds, bool on)
    {
        var ids = DistinctIds(taskIds);
        if (ids.Count == 0) return new BulkResult(0, 0);
        await using var db = await _factory.CreateDbContextAsync();
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var day = TodayRules.SetValue(_localNow());
        var changed = 0;
        foreach (var chunk in ids.Chunk(BulkChunk))
        {
            changed += on
                ? await db.Tasks.Where(t => chunk.Contains(t.Id) && t.TodayOn == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.TodayOn, (DateTime?)day).SetProperty(t => t.UpdatedAt, now))
                : await db.Tasks.Where(t => chunk.Contains(t.Id) && t.TodayOn != null)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.TodayOn, (DateTime?)null).SetProperty(t => t.UpdatedAt, now));
        }
        await tx.CommitAsync();
        return new BulkResult(changed, ids.Count - changed);
    }

    // ───────── 複数件の追加(貼り付けたテキスト。M10-3) ─────────

    /// <summary>セクションの末尾へ、複数のタスク(サブタスクつき)を 1 トランザクションで追加する。追加したタスクの ID を順に返す。</summary>
    public Task<List<Guid>> CreateTasksAsync(Guid sectionId, IReadOnlyList<ParsedTask> items) =>
        CreateTasksCoreAsync(sectionId, items, today: false);

    /// <summary>未分類へ複数のタスクを追加する(「今日」で貼り付けたときは today = true で今日のタスクにも設定)。</summary>
    public async Task<List<Guid>> CreateInboxTasksAsync(IReadOnlyList<ParsedTask> items, bool today)
    {
        var section = await GetInboxSectionAsync();
        return await CreateTasksCoreAsync(section.Id, items, today);
    }

    private async Task<List<Guid>> CreateTasksCoreAsync(Guid sectionId, IReadOnlyList<ParsedTask> items, bool today)
    {
        if (items.Count == 0) return new List<Guid>();
        if (items.Count > BulkTextParser.MaxTasks)
            throw new TodoRuleException($"一度に追加できるのは {BulkTextParser.MaxTasks} 件までです。");

        await using var db = await _factory.CreateDbContextAsync();
        var section = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sectionId) ?? throw NotFound("セクション");
        var statuses = await db.Statuses.Where(s => s.GroupId == section.GroupId).ToListAsync();
        var initial = StatusRules.FirstOfKind(statuses, StatusKind.NotStarted) ?? throw new TodoRuleException("未着手ステータスがありません。");

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var order = await NextOrder(db.Tasks.Where(t => t.SectionId == sectionId).Select(t => (int?)t.SortOrder));
        var kanban = await NextKanbanOrder(db, initial.Id);
        var day = today ? TodayRules.SetValue(_localNow()) : (DateTime?)null;

        var created = new List<Guid>(items.Count);
        foreach (var item in items)
        {
            var task = new TaskItem
            {
                SectionId = sectionId, StatusId = initial.Id, Title = RequireName(item.Title),
                SortOrder = order++, KanbanOrder = kanban++, CreatedAt = now, UpdatedAt = now, TodayOn = day,
            };
            var i = 0;
            foreach (var sub in item.Subtasks)
                task.Subtasks.Add(new Subtask { Title = RequireName(sub), SortOrder = i++ });
            db.Tasks.Add(task);
            created.Add(task.Id);
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return created;
    }
}
