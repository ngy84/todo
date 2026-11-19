using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

// v0.3.0: かんばん
public partial class TodoService
{
    /// <summary>列(ステータス)の末尾に付ける並び順。</summary>
    private static async Task<int> NextKanbanOrder(TodoDbContext db, Guid statusId) =>
        (await db.Tasks.Where(t => t.StatusId == statusId).Select(t => (int?)t.KanbanOrder).MaxAsync() ?? -1) + 1;

    /// <summary>
    /// かんばんでカードを移動する。<paramref name="statusId"/> の列へ移し(同じ列なら並べ替えのみ)、
    /// <paramref name="beforeTaskId"/> のカードの手前に挿入する(null なら列の末尾)。
    /// </summary>
    public async Task MoveTaskInKanbanAsync(Guid taskId, Guid statusId, Guid? beforeTaskId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Section).Include(x => x.Status).Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        var st = await db.Statuses.FindAsync(statusId) ?? throw NotFound("ステータス");
        if (st.GroupId != t.Section!.GroupId) throw new TodoRuleException("別グループのステータスへは移動できません。");

        await using var tx = await db.Database.BeginTransactionAsync();

        // 列の現在の並び(移動するタスクを除く)。同順位は手動順で安定させる
        var column = (await db.Tasks.Include(x => x.Section)
                .Where(x => x.StatusId == statusId && x.Id != taskId).ToListAsync())
            .OrderBy(x => x.KanbanOrder).ThenBy(x => x.Section!.SortOrder).ThenBy(x => x.SortOrder).ToList();

        var wasDone = t.Status!.Kind == StatusKind.Done;
        if (t.StatusId != statusId) ApplyStatus(t, st);
        else t.UpdatedAt = _now();

        var index = beforeTaskId is { } before ? column.FindIndex(x => x.Id == before) : -1;
        column.Insert(index < 0 ? column.Count : index, t);
        for (var i = 0; i < column.Count; i++) column[i].KanbanOrder = i;

        // 完了列へ移した場合も、繰り返しタスクなら次回分を生成する
        if (!wasDone && st.Kind == StatusKind.Done) await GenerateNextOccurrenceAsync(db, t);

        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
