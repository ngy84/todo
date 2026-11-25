using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

// v0.2.0: フラグ・期限・タグ・スマートビュー・検索
public partial class TodoService
{
    // ───────── フラグ・期限 ─────────

    public async Task SetFlagAsync(Guid taskId, bool flag)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.FindAsync(taskId) ?? throw NotFound("タスク");
        t.Flag = flag;
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// 期限を設定する(null で解除)。時刻なしの場合は日付部分のみを保持する。
    /// 開始日より前の期限にしたときは、開始日を期限の日へ揃える(開始日 ≦ 期限。D-033)。揃えたかどうかを返す。
    /// </summary>
    public async Task<DateAdjustment> SetDueAsync(Guid taskId, DateTime? due, bool hasTime)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        if (due == null && t.Recurrence != null)
            throw new TodoRuleException("繰り返しタスクの期限は解除できません。先に繰り返しを解除してください。");
        if (due is { } d)
        {
            t.DueDate = DateTime.SpecifyKind(hasTime ? new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0) : d.Date, DateTimeKind.Unspecified);
            t.DueHasTime = hasTime;
        }
        else
        {
            t.DueDate = null;
            t.DueHasTime = false;
        }
        // 期限を編集した側として、開始日 ≦ 期限にそろえる(期限を消したときは何もしない)
        var adjusted = DateAdjustment.None;
        if (t.DueDate != null)
        {
            var n = TaskDateRules.Normalize(t.StartDate, t.DueDate, DateEdited.Due);
            t.StartDate = n.Start;
            adjusted = n.Adjusted;
        }
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
        return adjusted;
    }

    /// <summary>
    /// 開始日を設定する(null で解除。日付だけを保持する)。期限より後の開始日にしたときは、期限を開始日の日へ揃える
    /// (期限の時刻は保つ。開始日 ≦ 期限。D-033)。揃えたかどうかを返す。
    /// </summary>
    public async Task<DateAdjustment> SetStartAsync(Guid taskId, DateTime? start)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.FindAsync(taskId) ?? throw NotFound("タスク");
        var n = TaskDateRules.Normalize(start, t.DueDate, DateEdited.Start);
        t.StartDate = n.Start is { } s ? DateTime.SpecifyKind(s, DateTimeKind.Unspecified) : null;
        if (n.Adjusted == DateAdjustment.DueAlignedToStart) t.DueDate = DateTime.SpecifyKind(n.Due!.Value, DateTimeKind.Unspecified);
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
        return n.Adjusted;
    }

    // ───────── タグ ─────────

    public async Task<List<Tag>> GetTagsAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Tags.AsNoTracking().OrderBy(t => t.Name).ToListAsync();
    }

    /// <summary>タグを作成する。同名(大文字小文字無視)が既にあればそれを返す。</summary>
    public async Task<Tag> CreateTagAsync(string name, string? color = null)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        return await GetOrCreateTag(db, name, color);
    }

    public async Task UpdateTagAsync(Guid id, string name, string color)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var tag = await db.Tags.FindAsync(id) ?? throw NotFound("タグ");
        if (await db.Tags.AnyAsync(t => t.Id != id && t.Name == name))
            throw new TodoRuleException("同じ名前のタグが既にあります。");
        tag.Name = name;
        tag.Color = color;
        await db.SaveChangesAsync();
    }

    /// <summary>タグごとの使用件数(付いているタスクの数。完了済みも含む)。付いていないタグも 0 件で含まれる。</summary>
    public async Task<Dictionary<Guid, int>> GetTagUsageAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var rows = await db.Tags.AsNoTracking().Select(t => new { t.Id, Count = t.Tasks.Count }).ToListAsync();
        return rows.ToDictionary(r => r.Id, r => r.Count);
    }

    /// <summary>タグの名前を変更する(色は維持)。タスクはタグの ID で参照しているため、付いているすべてのタスクに反映される。同名(大文字小文字無視)の別タグがあれば拒否する。</summary>
    public async Task RenameTagAsync(Guid id, string name)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var tag = await db.Tags.FindAsync(id) ?? throw NotFound("タグ");
        if (await db.Tags.AnyAsync(t => t.Id != id && t.Name == name))
            throw new TodoRuleException("同じ名前のタグが既にあります。");
        tag.Name = name;
        await db.SaveChangesAsync();
    }
    /// <summary>タグを削除する。付与されていたタスクからは外れる。</summary>
    public async Task DeleteTagAsync(Guid id)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var tag = await db.Tags.FindAsync(id) ?? throw NotFound("タグ");
        db.Tags.Remove(tag);
        await db.SaveChangesAsync();
    }

    /// <summary>タスクにタグを付与する。未作成の名前なら作成する。既に付いていれば何もしない。</summary>
    public async Task<Tag> AddTagToTaskAsync(Guid taskId, string name)
    {
        name = RequireName(name);
        await using var db = await _factory.CreateDbContextAsync();
        var task = await db.Tasks.Include(t => t.Tags).FirstOrDefaultAsync(t => t.Id == taskId) ?? throw NotFound("タスク");
        var tag = await GetOrCreateTag(db, name, null);
        if (!task.Tags.Any(t => t.Id == tag.Id))
        {
            task.Tags.Add(tag);
            task.UpdatedAt = _now();
            await db.SaveChangesAsync();
        }
        return tag;
    }

    public async Task RemoveTagFromTaskAsync(Guid taskId, Guid tagId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var task = await db.Tasks.Include(t => t.Tags).FirstOrDefaultAsync(t => t.Id == taskId) ?? throw NotFound("タスク");
        var tag = task.Tags.FirstOrDefault(t => t.Id == tagId);
        if (tag == null) return;
        task.Tags.Remove(tag);
        task.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    private static async Task<Tag> GetOrCreateTag(TodoDbContext db, string name, string? color)
    {
        // Name 列は NOCASE 照合順序のため、大文字小文字を区別せず比較される
        var existing = await db.Tags.FirstOrDefaultAsync(t => t.Name == name);
        if (existing != null) return existing;
        var tag = new Tag { Name = name };
        if (color != null) tag.Color = color;
        db.Tags.Add(tag);
        await db.SaveChangesAsync();
        return tag;
    }

    // ───────── 横断ビュー(スマートビュー・タグ絞り込み・検索) ─────────

    /// <summary>条件に合うタスクをグループ/セクション横断で取得する。期限の近い順(期限なしは末尾)。</summary>
    public async Task<List<TaskItem>> QueryTasksAsync(TaskFilter filter)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var tasks = await ApplyFilter(db.Tasks.AsNoTracking(), filter)
            .Include(t => t.Status).Include(t => t.Subtasks).Include(t => t.Tags).Include(t => t.Recurrence).Include(t => t.Attachments)
            .Include(t => t.Section!).ThenInclude(s => s.Group)
            .ToListAsync();
        foreach (var t in tasks) t.Subtasks = t.Subtasks.OrderBy(s => s.SortOrder).ToList();

        if (filter.SectionId != null) return tasks.OrderBy(t => t.SortOrder).ToList();
        if (filter.OrderForKanban)
            return tasks.OrderBy(t => t.KanbanOrder).ThenBy(t => t.Section!.SortOrder).ThenBy(t => t.SortOrder).ToList();

        // グループ単位の一覧: セクションの並び順 → セクション内の並び順
        if (filter.GroupId != null)
            return tasks.OrderBy(t => t.Section!.SortOrder).ThenBy(t => t.SortOrder).ToList();

        return tasks
            .OrderBy(t => t.DueDate == null)
            .ThenBy(t => t.DueDate)
            .ThenBy(t => t.Section!.Group!.SortOrder)
            .ThenBy(t => t.Section!.SortOrder)
            .ThenBy(t => t.SortOrder)
            .ToList();
    }

    /// <summary>スマートビューの件数(未完了のみ。「すべて」も未完了の件数)。</summary>
    public async Task<int> CountAsync(SmartView view)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await ApplyFilter(db.Tasks.AsNoTracking(), new TaskFilter { View = view, HideDone = true }).CountAsync();
    }

    private IQueryable<TaskItem> ApplyFilter(IQueryable<TaskItem> q, TaskFilter f)
    {
        var now = _localNow();
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var todayStartUtc = _now() - (now - today);   // ローカルの今日 0 時に当たる UTC

        if (f.SectionId is { } sectionId) q = q.Where(t => t.SectionId == sectionId);
        if (f.GroupId is { } groupId) q = q.Where(t => t.Section!.GroupId == groupId);

        switch (f.View)
        {
            case SmartView.Today:
                // 期限が今日 ∪ 今日のタスク(TodayRules.IsInToday と同じ。完了済みの今日のタスクは、今日完了したものだけ)。
                // ただし開始日が今日より後のタスクは除く(D-033)
                q = q.Where(t => t.StartDate == null || t.StartDate < tomorrow)
                    .Where(t => (t.DueDate != null && t.DueDate >= today && t.DueDate < tomorrow)
                    || (t.TodayOn != null && (t.Status!.Kind != StatusKind.Done || (t.CompletedAt != null && t.CompletedAt >= todayStartUtc))));
                break;
            case SmartView.Overdue:
                q = q.Where(t => t.DueDate != null
                    && ((t.DueHasTime && t.DueDate < now) || (!t.DueHasTime && t.DueDate < today)));
                break;
            case SmartView.Flagged:
                q = q.Where(t => t.Flag);
                break;
        }

        // 日付での絞り込み(D-032): 完了数の棒・ヒートマップのクリック。件数の数え方(GetCompletedCountsAsync / GetPlannedCountsAsync)と同じ規則
        if (f.CompletedOn is { } completedOn)
        {
            var fromUtc = completedOn.Date - (now - _now());      // その日のローカル 0 時に当たる UTC
            var toUtc = fromUtc.AddDays(1);
            q = q.Where(t => t.CompletedAt != null && t.CompletedAt >= fromUtc && t.CompletedAt < toUtc && t.Status!.Kind == StatusKind.Done);
        }
        if (f.PlannedOn is { } plannedOn)
        {
            var d0 = plannedOn.Date;
            var d1 = d0.AddDays(1);
            q = q.Where(t => (t.DueDate != null && t.DueDate >= d0 && t.DueDate < d1) || (t.TodayOn != null && t.TodayOn >= d0 && t.TodayOn < d1));
        }

        // 期限切れは未完了のみ。今日/フラグ付き/すべては HideDone に従う
        if (f.HideDone || f.View == SmartView.Overdue)
            q = q.Where(t => t.Status!.Kind != StatusKind.Done);

        if (f.TagIds.Count > 0)
        {
            if (f.TagMode == TagMatchMode.All)
            {
                foreach (var id in f.TagIds.Distinct())
                {
                    var tagId = id;
                    q = q.Where(t => t.Tags.Any(g => g.Id == tagId));
                }
            }
            else
            {
                var ids = f.TagIds.ToList();
                q = q.Where(t => t.Tags.Any(g => ids.Contains(g.Id)));
            }
        }

        // キーワードは空白区切りの AND。タイトル/説明/サブタスク/タグ名を対象にする
        foreach (var term in (f.Keyword ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var pattern = "%" + EscapeLike(term) + "%";
            q = q.Where(t =>
                EF.Functions.Like(t.Title, pattern, "\\") ||
                EF.Functions.Like(t.Description, pattern, "\\") ||
                t.Subtasks.Any(s => EF.Functions.Like(s.Title, pattern, "\\")) ||
                t.Tags.Any(g => EF.Functions.Like(g.Name, pattern, "\\")) ||
                t.Attachments.Any(a => EF.Functions.Like(a.FileName, pattern, "\\")));
        }

        return q;
    }

    private static string EscapeLike(string s) =>
        s.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
}
