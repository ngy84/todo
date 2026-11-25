using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>CSV 取り込みの結果。</summary>
/// <param name="Created">追加したタスクの数。</param>
/// <param name="SectionsCreated">新しく作ったセクションの数。</param>
/// <param name="UnknownStatuses">ステータス名が見つからず、既定の「未着手」にした数。</param>
public sealed record CsvImportResult(int Created, int SectionsCreated, int UnknownStatuses);

/// <summary>v0.10.0: CSV のインポート / エクスポート(M10-4)と Markdown 出力(M11)の、データの出し入れ。</summary>
public partial class TodoService
{
    // ───────── 書き出し ─────────

    private IQueryable<TaskItem> ExportQuery(TodoDbContext db, Guid groupId, Guid? sectionId)
    {
        var q = db.Tasks.AsNoTracking().Where(t => t.Section!.GroupId == groupId);
        if (sectionId is { } sid) q = q.Where(t => t.SectionId == sid);
        return q.Include(t => t.Section).Include(t => t.Status).Include(t => t.Tags).Include(t => t.Subtasks);
    }

    /// <summary>グループ(sectionId を指定するとそのセクションだけ)のタスクを、CSV の行にして返す(完了済みも含む。セクション順 → 手動順)。</summary>
    public async Task<List<CsvTask>> GetCsvTasksAsync(Guid groupId, Guid? sectionId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId) ?? throw NotFound("グループ");
        var tasks = await ExportQuery(db, groupId, sectionId).ToListAsync();
        return tasks.OrderBy(t => t.Section!.SortOrder).ThenBy(t => t.SortOrder).Select(t => new CsvTask(
            t.Title,
            group.IsSystem ? "" : t.Section!.Name,        // 未分類のセクション名は意味がないため出さない
            t.Status!.Name,
            t.DueDate, t.DueHasTime, t.NotifyAt is { } n ? NotifyRules.ToLocal(n) : null,
            t.Tags.Select(x => x.Name).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(),
            t.Flag, t.TodayOn != null, t.Description,
            t.Subtasks.OrderBy(s => s.SortOrder).Select(s => s.Title).ToList(),
            t.StartDate)).ToList();
    }

    /// <summary>Markdown 出力用に、グループ(sectionId を指定するとそのセクションだけ)を返す。</summary>
    public async Task<MdGroup> GetMarkdownGroupAsync(Guid groupId, Guid? sectionId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var group = await db.Groups.AsNoTracking().Include(g => g.Sections).FirstOrDefaultAsync(g => g.Id == groupId) ?? throw NotFound("グループ");
        var tasks = await ExportQuery(db, groupId, sectionId).Include(t => t.Attachments).ToListAsync();

        var sections = group.Sections.Where(s => sectionId == null || s.Id == sectionId).OrderBy(s => s.SortOrder).ToList();
        var result = sections.Select(s => new MdSection(s.Name,
            tasks.Where(t => t.SectionId == s.Id).OrderBy(t => t.SortOrder).Select(t => new MdTask(
                t.Title, t.Status!.Kind == StatusKind.Done, t.DueDate, t.DueHasTime,
                t.Tags.Select(x => x.Name).OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).ToList(),
                t.Description,
                t.Subtasks.OrderBy(x => x.SortOrder).Select(x => new MdSubtask(x.Title, x.IsDone)).ToList(),
                t.Attachments.OrderBy(a => a.CreatedAt).Select(a => a.FileName).ToList(),
                t.Flag, t.TodayOn != null, t.StartDate)).ToList())).ToList();
        return new MdGroup(group.Name, group.IsSystem, result);
    }

    // ───────── 取り込み ─────────

    /// <summary>
    /// CSV の行を、グループにタスクとして追加する(1 トランザクション)。セクションは名前で対応し(無ければ作成、空なら「未分類」セクション)、
    /// ステータスも名前で対応する(無ければ既定の「未着手」)。タグは名前で対応し、無ければ作成する。
    /// 未分類グループへは、セクション名にかかわらず内部の唯一のセクションへ入れる。
    /// </summary>
    public async Task<CsvImportResult> ImportCsvAsync(Guid groupId, IReadOnlyList<CsvImportRow> rows)
    {
        if (rows.Count == 0) return new CsvImportResult(0, 0, 0);
        if (rows.Count > TaskCsv.MaxRows) throw new TodoRuleException($"一度に取り込めるのは {TaskCsv.MaxRows} 行までです。");

        await using var db = await _factory.CreateDbContextAsync();
        var group = await db.Groups.Include(g => g.Sections).Include(g => g.Statuses).FirstOrDefaultAsync(g => g.Id == groupId) ?? throw NotFound("グループ");
        var initial = StatusRules.FirstOfKind(group.Statuses, StatusKind.NotStarted) ?? throw new TodoRuleException("未着手ステータスがありません。");

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = _now();
        var tags = (await db.Tags.ToListAsync()).ToDictionary(t => t.Name, StringComparer.OrdinalIgnoreCase);
        var sectionOrder = new Dictionary<Guid, int>();
        var kanbanOrder = new Dictionary<Guid, int>();
        var sectionsCreated = 0;
        var unknownStatuses = 0;
        var created = 0;

        Section FindOrCreateSection(string name)
        {
            if (group.IsSystem) return group.Sections.OrderBy(s => s.SortOrder).First();
            var wanted = string.IsNullOrWhiteSpace(name) ? StatusRules.DefaultSectionName : name.Trim();
            var found = group.Sections.OrderBy(s => s.SortOrder).FirstOrDefault(s => string.Equals(s.Name, wanted, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;
            var order = group.Sections.Count == 0 ? 0 : group.Sections.Max(s => s.SortOrder) + 1;
            var section = new Section { GroupId = groupId, Name = wanted, SortOrder = order };
            db.Sections.Add(section);
            group.Sections.Add(section);
            sectionOrder[section.Id] = 0;
            sectionsCreated++;
            return section;
        }

        foreach (var row in rows)
        {
            var t = row.Task;
            var section = FindOrCreateSection(t.Section);
            var status = string.IsNullOrWhiteSpace(t.Status)
                ? initial
                : group.Statuses.FirstOrDefault(s => string.Equals(s.Name, t.Status.Trim(), StringComparison.OrdinalIgnoreCase));
            if (status == null) { status = initial; unknownStatuses++; }

            if (!sectionOrder.TryGetValue(section.Id, out var so))
                so = await NextOrder(db.Tasks.Where(x => x.SectionId == section.Id).Select(x => (int?)x.SortOrder));
            sectionOrder[section.Id] = so + 1;
            if (!kanbanOrder.TryGetValue(status.Id, out var ko)) ko = await NextKanbanOrder(db, status.Id);
            kanbanOrder[status.Id] = ko + 1;

            var task = new TaskItem
            {
                SectionId = section.Id, StatusId = status.Id, Title = RequireName(t.Title), Description = t.Memo ?? "",
                SortOrder = so, KanbanOrder = ko, CreatedAt = now, UpdatedAt = now,
                CompletedAt = status.Kind == StatusKind.Done ? now : null,
                Flag = t.Flag, DueDate = t.Due, DueHasTime = t.Due != null && t.DueHasTime, StartDate = t.Start?.Date,
                NotifyAt = t.Notify is { } n ? NotifyRules.ToUtc(n) : null,
                TodayOn = t.Today ? TodayRules.SetValue(_localNow()) : null,
            };
            var i = 0;
            foreach (var sub in t.Subtasks) task.Subtasks.Add(new Subtask { Title = RequireName(sub), SortOrder = i++ });
            foreach (var name in t.Tags)
            {
                if (!tags.TryGetValue(name, out var tag))
                {
                    tag = new Tag { Name = name };
                    db.Tags.Add(tag);
                    tags[name] = tag;
                }
                task.Tags.Add(tag);
            }
            db.Tasks.Add(task);
            created++;
        }

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return new CsvImportResult(created, sectionsCreated, unknownStatuses);
    }
}
