using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>未分類(システムグループ)と「今日のタスク」(D-025)。</summary>
public partial class TodoService
{
    /// <summary>未分類グループの名称・色。</summary>
    public const string InboxName = "未分類";
    public const string InboxColor = "#9E9E9E";

    private const string SystemGroupMessage = "「未分類」は削除・名前の変更・並べ替えができません。";

    /// <summary>
    /// システムグループ「未分類」を返す。無ければ作成する(既定のステータスと「未分類」セクション 1 つ)。
    /// 並び順は常に先頭(GetGroupsAsync が IsSystem を先頭にする)。
    /// </summary>
    public async Task<Group> GetOrCreateInboxAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var existing = await db.Groups.AsNoTracking().Include(g => g.Sections).FirstOrDefaultAsync(g => g.IsSystem);
        if (existing != null) return existing;

        var now = _now();
        var group = new Group { Name = InboxName, Color = InboxColor, IsSystem = true, SortOrder = -1, CreatedAt = now, UpdatedAt = now };
        var i = 0;
        foreach (var (sname, scolor, kind) in StatusRules.Defaults)
            group.Statuses.Add(new Status { Name = sname, Color = scolor, Kind = kind, SortOrder = i++ });
        group.Sections.Add(new Section { Name = StatusRules.DefaultSectionName, SortOrder = 0 });
        db.Groups.Add(group);
        await db.SaveChangesAsync();
        return group;
    }

    /// <summary>未分類に追加する先のセクション(未分類グループの唯一のセクション)。</summary>
    public async Task<Section> GetInboxSectionAsync()
    {
        var inbox = await GetOrCreateInboxAsync();
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Sections.AsNoTracking().Where(s => s.GroupId == inbox.Id).OrderBy(s => s.SortOrder).FirstAsync();
    }

    /// <summary>
    /// 未分類にタスクを追加する(突発タスク)。today が true なら「今日のタスク」にも設定する。
    /// </summary>
    public async Task<TaskItem> CreateInboxTaskAsync(string title, bool today)
    {
        var section = await GetInboxSectionAsync();
        var task = await CreateTaskAsync(section.Id, title);
        if (today) await SetTaskTodayAsync(task.Id, true);
        return await GetTaskAsync(task.Id) ?? task;
    }

    /// <summary>グループの色(左ペインの色丸に使う)を変える。<c>#RRGGBB</c> 以外は拒否。未分類(システムグループ)は中立色に固定。</summary>
    public async Task SetGroupColorAsync(Guid groupId, string hex)
    {
        if (!GroupColorRules.IsValid(hex)) throw new TodoRuleException("色は #RRGGBB の形式で指定してください。");
        await using var db = await _factory.CreateDbContextAsync();
        var g = await db.Groups.FindAsync(groupId) ?? throw NotFound("グループ");
        if (g.IsSystem) throw new TodoRuleException("「未分類」の色は変更できません。");
        g.Color = GroupColorRules.Normalize(hex);
        g.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    /// <summary>「今日のタスク」に設定する / 外す。設定する日は今日(ローカル)。すでに設定済みなら設定日は変えない。</summary>
    public async Task SetTaskTodayAsync(Guid taskId, bool on)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.FindAsync(taskId) ?? throw NotFound("タスク");
        if (on) t.TodayOn ??= TodayRules.SetValue(_localNow());
        else t.TodayOn = null;
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }
}
