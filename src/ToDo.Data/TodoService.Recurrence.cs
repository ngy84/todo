using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

// v0.4.0: 繰り返しタスク
public partial class TodoService
{
    /// <summary>
    /// 繰り返しを設定する(null で解除)。繰り返しには期限が必須。
    /// 既に設定がある場合は内容を置き換える(何回目かの通し番号は維持する)。
    /// 変更は以降に生成されるタスクへ反映される(各タスクが設定の複製を持つため)。
    /// </summary>
    public async Task SetRecurrenceAsync(Guid taskId, Recurrence? rule)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");

        if (rule == null)
        {
            if (t.Recurrence != null) db.Recurrences.Remove(t.Recurrence);
        }
        else
        {
            if (rule.Validate() is { } error) throw new TodoRuleException(error);
            if (t.DueDate == null) throw new TodoRuleException("繰り返しタスクには期限が必要です。先に期限を設定してください。");

            if (t.Recurrence != null) t.Recurrence.CopyRuleFrom(rule);
            else
            {
                var created = rule.CloneWithIndex(1);
                created.TaskId = t.Id;
                db.Recurrences.Add(created);
            }
        }
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// このタスクを完了したときに生成済みの次回タスクが既にあるか。
    /// 完了済みの繰り返しタスクを未完了に戻す際の注意表示に使う(次回タスクは自動では削除しない)。
    /// </summary>
    public async Task<bool> HasSuccessorAsync(Guid taskId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.AsNoTracking().Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId);
        if (t?.Recurrence == null || t.SeriesId == null) return false;
        var series = t.SeriesId;
        var next = t.Recurrence.Index + 1;
        return await db.Tasks.AnyAsync(x => x.SeriesId == series && x.Recurrence != null && x.Recurrence.Index == next);
    }

    /// <summary>
    /// 繰り返しタスクが完了(完了種別への遷移)した際に、次回タスクを生成する。呼び出し側の SaveChanges で保存される。
    /// 完了した回は履歴として残り、次回タスクはタイトル・説明・フラグ・タグ・サブタスク(未完了に戻す)・繰り返し設定を引き継ぐ。
    /// 添付は実体を共有して引き継ぐ。期限が無い・終了条件に達した・既に次回が生成済みの場合は何もしない。
    /// </summary>
    private async Task GenerateNextOccurrenceAsync(TodoDbContext db, TaskItem t)
    {
        var rule = t.Recurrence;
        if (rule == null || t.DueDate is not { } due) return;

        var newIndex = rule.Index + 1;
        var nextDate = RecurrenceCalculator.NextForCompletion(rule, due, _localNow().Date);
        if (RecurrenceCalculator.IsFinished(rule, newIndex, nextDate)) return;

        // 未完了に戻して再完了した場合などの二重生成を防ぐ
        var series = t.SeriesId ?? Guid.NewGuid();
        t.SeriesId = series;
        if (await db.Tasks.AnyAsync(x => x.SeriesId == series && x.Recurrence != null && x.Recurrence.Index == newIndex))
            return;

        await db.Entry(t).Collection(x => x.Tags).LoadAsync();
        await db.Entry(t).Collection(x => x.Subtasks).LoadAsync();

        var statuses = await db.Statuses.Where(s => s.GroupId == t.Section!.GroupId).ToListAsync();
        var initial = StatusRules.FirstOfKind(statuses, StatusKind.NotStarted) ?? throw new TodoRuleException("未着手ステータスがありません。");

        var now = _now();
        var copy = new TaskItem
        {
            SectionId = t.SectionId,
            StatusId = initial.Id,
            Title = t.Title,
            Description = t.Description,
            Flag = t.Flag,
            // 時刻つきの期限は時刻を引き継ぐ
            DueDate = t.DueHasTime ? nextDate + due.TimeOfDay : nextDate,
            DueHasTime = t.DueHasTime,
            // 開始日は、期限がずれた日数と同じだけずらす(D-033)
            StartDate = TaskDateRules.ShiftStart(t.StartDate, due, nextDate),
            SortOrder = await NextOrder(db.Tasks.Where(x => x.SectionId == t.SectionId).Select(x => (int?)x.SortOrder)),
            KanbanOrder = await NextKanbanOrder(db, initial.Id),
            CreatedAt = now,
            UpdatedAt = now,
            SeriesId = series,
            Recurrence = rule.CloneWithIndex(newIndex),
        };
        // 通知日時は「期限との差」を保って次回へ移す(通知済みの印は引き継がない)
        if (t.NotifyAt is { } notifyUtc)
        {
            var notifyLocal = NotifyRules.ToLocal(notifyUtc);
            copy.NotifyAt = NotifyRules.ToUtc(NotifyRules.ShiftWithDue(notifyLocal, due, copy.DueDate!.Value));
        }
        foreach (var tag in t.Tags) copy.Tags.Add(tag);
        foreach (var s in t.Subtasks.OrderBy(x => x.SortOrder))
            copy.Subtasks.Add(new Subtask { Title = s.Title, Note = s.Note, IsDone = false, SortOrder = s.SortOrder });

        // 添付は実体を共有して引き継ぐ(同じ StoredPath を指す行を追加。容量を増やさない)。
        // ファイルは、参照する行が無くなったときに削除する(RemoveAttachmentAsync / 孤児整理)
        await db.Entry(t).Collection(x => x.Attachments).LoadAsync();
        foreach (var a in t.Attachments.OrderBy(x => x.CreatedAt))
        {
            copy.Attachments.Add(new Attachment
            {
                Id = Guid.NewGuid(), TaskId = copy.Id, FileName = a.FileName, StoredPath = a.StoredPath,
                MimeType = a.MimeType, Size = a.Size, IsImage = a.IsImage, CreatedAt = a.CreatedAt,
            });
        }

        db.Tasks.Add(copy);
    }
}
