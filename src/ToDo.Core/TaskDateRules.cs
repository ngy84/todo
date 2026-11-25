namespace ToDo.Core;

/// <summary>日付を編集したとき、開始日と期限のどちらを他方に合わせて動かしたか。</summary>
public enum DateAdjustment
{
    /// <summary>動かしていない(開始日 ≦ 期限を満たしていた)。</summary>
    None = 0,
    /// <summary>期限を編集したので、開始日を期限の日へ揃えた。</summary>
    StartAlignedToDue = 1,
    /// <summary>開始日を編集したので、期限を開始日の日へ揃えた。</summary>
    DueAlignedToStart = 2,
}

/// <summary>編集した日付。</summary>
public enum DateEdited
{
    Start,
    Due,
}

/// <summary>
/// 開始日と期限の整合(D-033。純粋関数)。<b>開始日 ≦ 期限</b>(日付で比べる。期限の時刻は見ない)を保つ。
/// 満たさない入力は、エラーにせず<b>編集した側を優先して他方を揃える</b>(日付ピッカーの操作を止めない)。
/// </summary>
public static class TaskDateRules
{
    /// <summary>
    /// 編集後の開始日と期限を、開始日 ≦ 期限にそろえる。
    /// 開始日は日付だけ(時刻は切り捨てる)。期限を動かすときは、期限の時刻(時刻つきのとき)を保つ。
    /// どちらかが null のときは何も揃えない。
    /// </summary>
    public static (DateTime? Start, DateTime? Due, DateAdjustment Adjusted) Normalize(DateTime? start, DateTime? due, DateEdited edited)
    {
        var s = start?.Date;
        if (s is not { } sd || due is not { } dv || sd <= dv.Date) return (s, due, DateAdjustment.None);

        return edited == DateEdited.Start
            ? (sd, sd + dv.TimeOfDay, DateAdjustment.DueAlignedToStart)     // 開始日を優先: 期限を開始日の日へ(時刻は保つ)
            : (dv.Date, due, DateAdjustment.StartAlignedToDue);             // 期限を優先: 開始日を期限の日へ

    }

    /// <summary>揃えたことを知らせる短い文(詳細ペインに出す)。動かしていなければ空。</summary>
    public static string Notice(DateAdjustment adjusted) => adjusted switch
    {
        DateAdjustment.StartAlignedToDue => "開始日が期限より後になるため、開始日を期限の日に合わせました。",
        DateAdjustment.DueAlignedToStart => "期限が開始日より前になるため、期限を開始日の日に合わせました。",
        _ => "",
    };

    private static readonly System.Globalization.CultureInfo Ja = new("ja-JP");

    private static string ShortDate(DateTime d, DateTime localNow) =>
        d.ToString(d.Year == localNow.Year ? "M/d(ddd)" : "yyyy/M/d(ddd)", Ja);

    /// <summary>
    /// 一覧の行に出す、開始前の印(「▶ 12/1(火) から」)。開始日が今日より後のときだけ(開始日なし・今日以前は空)。
    /// 「今日」には開始日まで出ないことの手がかりになる(D-033)。
    /// </summary>
    public static string StartMark(DateTime? start, DateTime localNow) =>
        start is { } s && s.Date > localNow.Date ? $"▶ {ShortDate(s, localNow)} から" : "";

    /// <summary>詳細ペインの「今日のタスクにする」の下に出す注記。開始日が今日より後のときだけ(それ以外は空)。</summary>
    public static string TodayNote(DateTime? start, DateTime localNow) =>
        start is { } s && s.Date > localNow.Date ? $"開始日({ShortDate(s, localNow)})になるまで「今日」には表示されません。" : "";

    /// <summary>開始日に、次回(繰り返し)の期限のずれ(日数)を足す。開始日が無ければ null。</summary>
    public static DateTime? ShiftStart(DateTime? start, DateTime oldDue, DateTime newDue) =>
        start is { } s ? s.Date + (newDue.Date - oldDue.Date) : null;
}

/// <summary>タスクの日付の組(開始日・期限・期限に時刻があるか)。ガントの編集の保存と、元に戻す(Undo)のための直前の値に使う。</summary>
public readonly record struct TaskDates(DateTime? Start, DateTime? Due, bool DueHasTime);
