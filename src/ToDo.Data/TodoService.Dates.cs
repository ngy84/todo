using Microsoft.EntityFrameworkCore;
using ToDo.Core;

namespace ToDo.Data;

// M14 G4 の下準備(v0.18.6): ガントのドラッグ編集の保存。開始日と期限を一度に保存し、元に戻す(Undo)ための直前の値を返す。
public partial class TodoService
{
    /// <summary>タスクの開始日・期限・期限の時刻の有無。</summary>
    public async Task<TaskDates> GetTaskDatesAsync(Guid taskId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.AsNoTracking().FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        return new TaskDates(t.StartDate, t.DueDate, t.DueHasTime);
    }

    /// <summary>
    /// 開始日と期限を一度に保存する(ガントのドラッグ・キーボードの編集の確定)。<b>直前の値</b>を返す(Undo は、それを <see cref="SetTaskDatesAsync(Guid, TaskDates)"/> に渡す)。
    /// 開始日は日付だけ。期限の時刻の有無は、<paramref name="dueHasTime"/> で指定しなければ、直前の期限に時刻があったかを引き継ぐ
    /// (期限が無かったタスクに作る期限は日付だけ)。期限を消すとき(null)は時刻なし。繰り返しタスクの期限は消せない。
    /// 開始日が期限より後の組は、画面の入力と同じく、期限を開始日の日へ揃える(<see cref="TaskDateRules.Normalize"/>)。
    /// 通知日時・ステータスなど、日付以外は変えない。
    /// </summary>
    public async Task<TaskDates> SetTaskDatesAsync(Guid taskId, DateTime? start, DateTime? due, bool? dueHasTime = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.Include(x => x.Recurrence).FirstOrDefaultAsync(x => x.Id == taskId) ?? throw NotFound("タスク");
        if (due == null && t.Recurrence != null)
            throw new TodoRuleException("繰り返しタスクの期限は解除できません。先に繰り返しを解除してください。");

        var previous = new TaskDates(t.StartDate, t.DueDate, t.DueHasTime);
        var hasTime = due != null && (dueHasTime ?? (previous.Due != null && previous.DueHasTime));
        DateTime? newDue = due is { } d
            ? DateTime.SpecifyKind(hasTime ? new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0) : d.Date, DateTimeKind.Unspecified)
            : null;

        var n = TaskDateRules.Normalize(start, newDue, DateEdited.Start);
        t.StartDate = n.Start is { } s ? DateTime.SpecifyKind(s, DateTimeKind.Unspecified) : null;
        t.DueDate = n.Due is { } nd ? DateTime.SpecifyKind(nd, DateTimeKind.Unspecified) : null;
        t.DueHasTime = t.DueDate != null && hasTime;
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
        return previous;
    }

    /// <summary>直前の値(<see cref="TaskDates"/>)をそのまま保存する(元に戻す)。戻り値は、置き換える前の値(やり直しに使える)。</summary>
    public Task<TaskDates> SetTaskDatesAsync(Guid taskId, TaskDates dates) =>
        SetTaskDatesAsync(taskId, dates.Start, dates.Due, dates.DueHasTime);
}
