using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>業務ルール違反(最後のセクションの削除など)。</summary>
public class TodoRuleException : Exception
{
    public TodoRuleException(string message) : base(message) { }
}

/// <summary>グループ/セクション/ステータス/タスク/サブタスクのユースケース。</summary>
public partial class TodoService
{
    private readonly IDbContextFactory<TodoDbContext> _factory;
    private readonly Func<DateTime> _now;

    private readonly Func<DateTime> _localNow;

    /// <summary>添付ファイルの保存先(未設定なら null)。</summary>
    public AttachmentStore? Attachments { get; }

    /// <param name="now">更新日時などに使う UTC 現在時刻。</param>
    /// <param name="localNow">期限判定(今日・期限切れ)に使うローカル現在時刻。</param>
    /// <param name="attachments">添付ファイルの保存先。null の場合は添付機能を使えない(テスト・移行用)。</param>
    public TodoService(IDbContextFactory<TodoDbContext> factory, Func<DateTime>? now = null, Func<DateTime>? localNow = null,
        AttachmentStore? attachments = null)
    {
        _factory = factory;
        _now = now ?? (() => DateTime.UtcNow);
        _localNow = localNow ?? (() => DateTime.Now);
        Attachments = attachments;
    }

    // ───────── Group ─────────

    public async Task<List<Group>> GetGroupsAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var groups = await db.Groups.AsNoTracking().Include(g => g.Sections).ToListAsync();
        foreach (var g in groups) g.Sections = g.Sections.OrderBy(s => s.SortOrder).ToList();
        // システムグループ(未分類)は常に先頭
        return groups.OrderByDescending(g => g.IsSystem).ThenBy(g => g.SortOrder).ToList();
    }

    public async Task<Group> CreateGroupAsync(string name, string? color = null)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var now = _now();
        var order = await NextOrder(db.Groups.Select(g => (int?)g.SortOrder));
        var group = new Group { Name = name, SortOrder = order, CreatedAt = now, UpdatedAt = now };
        if (color != null) group.Color = color;

        var i = 0;
        foreach (var (sname, scolor, kind) in StatusRules.Defaults)
            group.Statuses.Add(new Status { Name = sname, Color = scolor, Kind = kind, SortOrder = i++ });
        group.Sections.Add(new Section { Name = StatusRules.DefaultSectionName, SortOrder = 0 });

        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return group;
    }

    /// <summary>
    /// グループの「未分類」セクションを返す。無ければ末尾に作成する(グループ上からタスクを追加するときの追加先。D-022)。
    /// 同名のセクションが複数あれば、並び順が先頭のもの。
    /// </summary>
    public async Task<Section> GetOrCreateDefaultSectionAsync(Guid groupId)
    {
        await using (var db = await _factory.CreateDbContextAsync())
        {
            if (!await db.Groups.AnyAsync(g => g.Id == groupId)) throw NotFound("グループ");
            var existing = await db.Sections.AsNoTracking()
                .Where(s => s.GroupId == groupId && s.Name == StatusRules.DefaultSectionName)
                .OrderBy(s => s.SortOrder).FirstOrDefaultAsync();
            if (existing != null) return existing;
        }
        return await CreateSectionAsync(groupId, StatusRules.DefaultSectionName);
    }

    public async Task RenameGroupAsync(Guid id, string name)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var g = await db.Groups.FindAsync(id) ?? throw NotFound("グループ");
        if (g.IsSystem) throw new TodoRuleException(SystemGroupMessage);
        g.Name = name;
        g.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    public async Task DeleteGroupAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        if (await db.Groups.AnyAsync(g => g.Id == id && g.IsSystem)) throw new TodoRuleException(SystemGroupMessage);
        var deleted = await db.Groups.Where(g => g.Id == id).ExecuteDeleteAsync();
        if (deleted == 0) throw NotFound("グループ");
        await PurgeOrphanAttachmentsAsync();
    }

    public async Task ReorderGroupsAsync(IReadOnlyList<Guid> orderedIds)
    {
        await using var db = await _factory.CreateDbContextAsync();
        // システムグループは先頭に固定(並べ替えの対象にしない)
        var items = await db.Groups.Where(g => !g.IsSystem).ToListAsync();
        ApplyOrder(items, orderedIds, x => x.Id, (x, o) => x.SortOrder = o);
        await db.SaveChangesAsync();
    }

    // ───────── Section ─────────

    public async Task<Section> CreateSectionAsync(Guid groupId, string name)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Groups.AnyAsync(g => g.Id == groupId)) throw NotFound("グループ");
        if (await db.Groups.AnyAsync(g => g.Id == groupId && g.IsSystem)) throw new TodoRuleException(SystemGroupMessage);
        var order = await NextOrder(db.Sections.Where(s => s.GroupId == groupId).Select(s => (int?)s.SortOrder));
        var section = new Section { GroupId = groupId, Name = name, SortOrder = order };
        db.Sections.Add(section);
        await db.SaveChangesAsync();
        return section;
    }

    public async Task RenameSectionAsync(Guid id, string name)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Sections.FindAsync(id) ?? throw NotFound("セクション");
        if (await db.Groups.AnyAsync(g => g.Id == s.GroupId && g.IsSystem)) throw new TodoRuleException(SystemGroupMessage);
        s.Name = name;
        await db.SaveChangesAsync();
    }

    /// <summary>セクションを削除する。配下のタスクも削除される。グループ内の最後の 1 つは削除できない。</summary>
    public async Task DeleteSectionAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Sections.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id) ?? throw NotFound("セクション");
        if (await db.Groups.AnyAsync(g => g.Id == s.GroupId && g.IsSystem)) throw new TodoRuleException(SystemGroupMessage);
        var count = await db.Sections.CountAsync(x => x.GroupId == s.GroupId);
        if (count <= 1) throw new TodoRuleException("グループには少なくとも 1 つのセクションが必要です。");
        await db.Sections.Where(x => x.Id == id).ExecuteDeleteAsync();
        await PurgeOrphanAttachmentsAsync();
    }

    public async Task ReorderSectionsAsync(Guid groupId, IReadOnlyList<Guid> orderedIds)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var items = await db.Sections.Where(s => s.GroupId == groupId).ToListAsync();
        ApplyOrder(items, orderedIds, x => x.Id, (x, o) => x.SortOrder = o);
        await db.SaveChangesAsync();
    }

    // ───────── Status ─────────

    public async Task<List<Status>> GetStatusesAsync(Guid groupId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Statuses.AsNoTracking().Where(s => s.GroupId == groupId).OrderBy(s => s.SortOrder).ToListAsync();
    }

    public async Task<Status> AddStatusAsync(Guid groupId, string name, StatusKind kind, string? color = null)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Groups.AnyAsync(g => g.Id == groupId)) throw NotFound("グループ");
        var order = await NextOrder(db.Statuses.Where(s => s.GroupId == groupId).Select(s => (int?)s.SortOrder));
        var st = new Status { GroupId = groupId, Name = name, Kind = kind, SortOrder = order };
        if (color != null) st.Color = color;
        db.Statuses.Add(st);
        await db.SaveChangesAsync();
        return st;
    }

    public async Task UpdateStatusAsync(Guid id, string name, StatusKind kind, string color)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var st = await db.Statuses.FindAsync(id) ?? throw NotFound("ステータス");
        var all = await db.Statuses.Where(s => s.GroupId == st.GroupId).ToListAsync();
        st.Name = name;
        st.Kind = kind;
        st.Color = color;
        if (!StatusRules.IsValidSet(all))
            throw new TodoRuleException("種別「未着手」と「完了」のステータスが最低 1 つずつ必要です。");

        // 種別変更に合わせてタスクの完了日時を整合させる
        var now = _now();
        var tasks = await db.Tasks.Where(t => t.StatusId == id).ToListAsync();
        foreach (var t in tasks)
            t.CompletedAt = kind == StatusKind.Done ? t.CompletedAt ?? now : null;
        await db.SaveChangesAsync();
    }

    public async Task ReorderStatusesAsync(Guid groupId, IReadOnlyList<Guid> orderedIds)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var items = await db.Statuses.Where(s => s.GroupId == groupId).ToListAsync();
        ApplyOrder(items, orderedIds, x => x.Id, (x, o) => x.SortOrder = o);
        await db.SaveChangesAsync();
    }

    /// <summary>ステータスを削除し、そのタスクを移行先へ移す。</summary>
    public async Task DeleteStatusAsync(Guid id, Guid migrateToId)
    {
        if (id == migrateToId) throw new TodoRuleException("移行先に削除対象は指定できません。");
        await using var db = await _factory.CreateDbContextAsync();
        var st = await db.Statuses.FindAsync(id) ?? throw NotFound("ステータス");
        var target = await db.Statuses.FindAsync(migrateToId) ?? throw NotFound("移行先ステータス");
        if (target.GroupId != st.GroupId) throw new TodoRuleException("移行先は同じグループのステータスを指定してください。");

        var remaining = await db.Statuses.Where(s => s.GroupId == st.GroupId && s.Id != id).ToListAsync();
        if (!StatusRules.IsValidSet(remaining))
            throw new TodoRuleException("種別「未着手」と「完了」のステータスが最低 1 つずつ必要です。");

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var tasks = await db.Tasks.Where(t => t.StatusId == id).ToListAsync();
        foreach (var t in tasks)
        {
            t.StatusId = migrateToId;
            t.CompletedAt = target.Kind == StatusKind.Done ? t.CompletedAt ?? now : null;
            t.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        db.Statuses.Remove(st);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    // ───────── Task ─────────

    public async Task<List<TaskItem>> GetTasksAsync(Guid sectionId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var tasks = await db.Tasks.AsNoTracking()
            .Include(t => t.Status).Include(t => t.Subtasks).Include(t => t.Tags).Include(t => t.Recurrence).Include(t => t.Attachments)
            .Where(t => t.SectionId == sectionId).ToListAsync();
        foreach (var t in tasks) t.Subtasks = t.Subtasks.OrderBy(s => s.SortOrder).ToList();
        return tasks.OrderBy(t => t.SortOrder).ToList();
    }

    public async Task<TaskItem?> GetTaskAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.AsNoTracking().Include(x => x.Status).Include(x => x.Subtasks).Include(x => x.Tags).Include(x => x.Recurrence).Include(x => x.Attachments).Include(x => x.Section)
            .FirstOrDefaultAsync(x => x.Id == id);
        if (t != null) t.Subtasks = t.Subtasks.OrderBy(s => s.SortOrder).ToList();
        return t;
    }

    public async Task<TaskItem> CreateTaskAsync(Guid sectionId, string title)
    {
        title = RequireName(title);
        await using var db = await _factory.CreateDbContextAsync();
        var section = await db.Sections.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sectionId) ?? throw NotFound("セクション");
        var statuses = await db.Statuses.Where(s => s.GroupId == section.GroupId).ToListAsync();
        var initial = StatusRules.FirstOfKind(statuses, StatusKind.NotStarted) ?? throw new TodoRuleException("未着手ステータスがありません。");
        var now = _now();
        var order = await NextOrder(db.Tasks.Where(t => t.SectionId == sectionId).Select(t => (int?)t.SortOrder));
        var task = new TaskItem
        {
            SectionId = sectionId, StatusId = initial.Id, Title = title,
            SortOrder = order, CreatedAt = now, UpdatedAt = now,
            KanbanOrder = await NextKanbanOrder(db, initial.Id),
        };
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
        task.Status = initial;
        return task;
    }

    public async Task UpdateTaskAsync(Guid id, string title, string description)
    {
        title = RequireName(title);
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.FindAsync(id) ?? throw NotFound("タスク");
        t.Title = title;
        t.Description = description ?? "";
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    public async Task SetTaskStatusAsync(Guid taskId, Guid statusId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Section).Include(x => x.Status).Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        var st = await db.Statuses.FindAsync(statusId) ?? throw NotFound("ステータス");
        if (st.GroupId != t.Section!.GroupId) throw new TodoRuleException("別グループのステータスは設定できません。");
        if (t.StatusId != st.Id) t.KanbanOrder = await NextKanbanOrder(db, st.Id);
        var wasDone = t.Status!.Kind == StatusKind.Done;
        ApplyStatus(t, st);
        if (!wasDone && st.Kind == StatusKind.Done) await GenerateNextOccurrenceAsync(db, t);
        await db.SaveChangesAsync();
    }

    /// <summary>完了にする = グループの種別「完了」の先頭ステータスを設定。</summary>
    public Task CompleteTaskAsync(Guid taskId) => SetKindAsync(taskId, StatusKind.Done);

    /// <summary>未完了へ戻す = 種別「未着手」の先頭ステータスを設定。</summary>
    public Task ReopenTaskAsync(Guid taskId) => SetKindAsync(taskId, StatusKind.NotStarted);

    private async Task SetKindAsync(Guid taskId, StatusKind kind)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Section).Include(x => x.Status).Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        var statuses = await db.Statuses.Where(s => s.GroupId == t.Section!.GroupId).ToListAsync();
        var st = StatusRules.FirstOfKind(statuses, kind) ?? throw new TodoRuleException("対応するステータスがありません。");
        if (t.StatusId != st.Id) t.KanbanOrder = await NextKanbanOrder(db, st.Id);
        var wasDone = t.Status!.Kind == StatusKind.Done;
        ApplyStatus(t, st);
        if (!wasDone && st.Kind == StatusKind.Done) await GenerateNextOccurrenceAsync(db, t);
        await db.SaveChangesAsync();
    }

    public async Task DeleteTaskAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var n = await db.Tasks.Where(t => t.Id == id).ExecuteDeleteAsync();
        if (n == 0) throw NotFound("タスク");
        await PurgeOrphanAttachmentsAsync();
    }

    /// <summary>タスクを別セクション(別グループ可)の指定位置へ移動する。</summary>
    public async Task MoveTaskAsync(Guid taskId, Guid targetSectionId, int index)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Section).Include(x => x.Status).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        var target = await db.Sections.FindAsync(targetSectionId) ?? throw NotFound("移動先セクション");

        if (t.Section!.GroupId != target.GroupId)
        {
            var statuses = await db.Statuses.Where(s => s.GroupId == target.GroupId).ToListAsync();
            var mapped = StatusRules.MapToGroup(t.Status!, statuses) ?? throw new TodoRuleException("移動先に対応するステータスがありません。");
            t.KanbanOrder = await NextKanbanOrder(db, mapped.Id);
            ApplyStatus(t, mapped);
        }

        var siblings = await db.Tasks.Where(x => x.SectionId == targetSectionId && x.Id != taskId).ToListAsync();
        siblings = siblings.OrderBy(x => x.SortOrder).ToList();
        index = Math.Clamp(index, 0, siblings.Count);
        t.Section = null;
        t.SectionId = targetSectionId;
        t.UpdatedAt = _now();
        siblings.Insert(index, t);
        for (var i = 0; i < siblings.Count; i++) siblings[i].SortOrder = i;
        await db.SaveChangesAsync();
    }

    public async Task ReorderTasksAsync(Guid sectionId, IReadOnlyList<Guid> orderedIds)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var items = await db.Tasks.Where(t => t.SectionId == sectionId).ToListAsync();
        ApplyOrder(items, orderedIds, x => x.Id, (x, o) => x.SortOrder = o);
        await db.SaveChangesAsync();
    }

    // ───────── Subtask ─────────

    public async Task<Subtask> AddSubtaskAsync(Guid taskId, string title)
    {
        title = RequireName(title);
        await using var db = await _factory.CreateDbContextAsync();
        if (!await db.Tasks.AnyAsync(t => t.Id == taskId)) throw NotFound("タスク");
        var order = await NextOrder(db.Subtasks.Where(s => s.TaskId == taskId).Select(s => (int?)s.SortOrder));
        var sub = new Subtask { TaskId = taskId, Title = title, SortOrder = order };
        db.Subtasks.Add(sub);
        await Touch(db, taskId);
        await db.SaveChangesAsync();
        return sub;
    }

    public async Task UpdateSubtaskAsync(Guid id, string title, string note)
    {
        title = RequireName(title);
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Subtasks.FindAsync(id) ?? throw NotFound("サブタスク");
        s.Title = title;
        s.Note = note ?? "";
        await Touch(db, s.TaskId);
        await db.SaveChangesAsync();
    }

    public async Task SetSubtaskDoneAsync(Guid id, bool done)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Subtasks.FindAsync(id) ?? throw NotFound("サブタスク");
        s.IsDone = done;
        await Touch(db, s.TaskId);
        await db.SaveChangesAsync();
    }

    public async Task DeleteSubtaskAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Subtasks.FindAsync(id) ?? throw NotFound("サブタスク");
        db.Subtasks.Remove(s);
        await Touch(db, s.TaskId);
        await db.SaveChangesAsync();
    }

    public async Task ReorderSubtasksAsync(Guid taskId, IReadOnlyList<Guid> orderedIds)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var items = await db.Subtasks.Where(s => s.TaskId == taskId).ToListAsync();
        ApplyOrder(items, orderedIds, x => x.Id, (x, o) => x.SortOrder = o);
        await db.SaveChangesAsync();
    }

    // ───────── helpers ─────────

    private void ApplyStatus(TaskItem t, Status st)
    {
        var now = _now();
        t.StatusId = st.Id;
        t.Status = st;
        t.CompletedAt = st.Kind == StatusKind.Done ? t.CompletedAt ?? now : null;
        t.UpdatedAt = now;
    }

    private async Task Touch(TodoDbContext db, Guid taskId)
    {
        var t = await db.Tasks.FindAsync(taskId);
        if (t != null) t.UpdatedAt = _now();
    }

    private static async Task<int> NextOrder(IQueryable<int?> orders) => (await orders.MaxAsync() ?? -1) + 1;

    /// <summary>orderedIds の順で 0.. を割り当てる。リストに無い要素は末尾に現状順で並べる。</summary>
    private static void ApplyOrder<T>(List<T> items, IReadOnlyList<Guid> orderedIds, Func<T, Guid> id, Action<T, int> set)
    {
        var rank = orderedIds.Select((v, i) => (v, i)).ToDictionary(x => x.v, x => x.i);
        var sorted = items.OrderBy(x => rank.TryGetValue(id(x), out var r) ? r : int.MaxValue).ToList();
        for (var i = 0; i < sorted.Count; i++) set(sorted[i], i);
    }

    private static string RequireName(string value)
    {
        var v = (value ?? "").Trim();
        if (v.Length == 0) throw new TodoRuleException("名前を入力してください。");
        return v;
    }

    private static TodoRuleException NotFound(string what) => new($"{what}が見つかりません。");
}
