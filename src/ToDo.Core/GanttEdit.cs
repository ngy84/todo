using System.Globalization;

namespace ToDo.Core;

/// <summary>編集後の開始日と期限(開始日は日付だけ。期限は時刻つきのことがある)。</summary>
public readonly record struct GanttDates(DateTime? Start, DateTime? Due);

/// <summary>
/// ガントのバーの日付の編集(M14 G4。D-033。純粋関数。ドラッグ・キーボードの結果を日付で返す)。
/// 全体の移動(開始日・期限を同じ日数だけ)・左端(開始日)・右端(期限)の変更を 1 日単位で行い、<b>開始日 ≦ 期限</b>を必ず保つ
/// (画面の入力のように他方を動かさず、端のドラッグは<b>反対側を越えない</b>ように止める)。期間が無いタスク(◆ / ▶)は端の変更で期間ができる。
/// 結果はそのまま <c>TodoService</c> へ保存してよい(<see cref="TaskDateRules.Normalize"/> を通しても動かない)。
/// </summary>
public static class GanttEdit
{
    private static readonly CultureInfo Ja = new("ja-JP");

    /// <summary>バーを動かせるか。完了したタスクは動かさない。</summary>
    public static bool CanEdit(bool isDone) => !isDone;

    /// <summary>ドラッグの横の移動量(DIP)を、日数に直す(最も近い日へスナップ。半日ちょうどは遠い方へ)。</summary>
    public static int DaysForDelta(double deltaX, GanttScale scale) =>
        (int)Math.Round(deltaX / GanttRules.DipsPerDay(scale), MidpointRounding.AwayFromZero);

    /// <summary>
    /// バーの本体のドラッグ / Alt + ←→: 開始日と期限を同じ日数だけ動かす(期限の時刻は保つ)。
    /// ◆(期限だけ)は期限、▶(開始日だけ)は開始日が動く。どちらも無ければそのまま。
    /// </summary>
    public static GanttDates MoveBy(DateTime? start, DateTime? due, int days) =>
        new(start?.Date.AddDays(days), due?.AddDays(days));

    /// <summary>
    /// 左端のドラッグ: 開始日を <paramref name="newStart"/>(日付)にする。期限より後にはならない(期限の日で止める)。
    /// ◆(期限だけ)では、開始日ができて期間になる。
    /// </summary>
    public static GanttDates ResizeStart(DateTime? start, DateTime? due, DateTime newStart)
    {
        var s = newStart.Date;
        if (due is { } d && s > d.Date) s = d.Date;
        return new GanttDates(s, due);
    }

    /// <summary>
    /// 右端のドラッグ / Alt + Shift + ←→: 期限を <paramref name="newEnd"/>(日付)にする。開始日より前にはならない(開始日で止める)。
    /// 期限の時刻は保つ(時刻なしの期限は日付のまま)。▶(開始日だけ)では、期限ができて期間になる。
    /// </summary>
    public static GanttDates ResizeEnd(DateTime? start, DateTime? due, DateTime newEnd)
    {
        var e = newEnd.Date;
        if (start is { } s && e < s.Date) e = s.Date;
        return new GanttDates(start?.Date, e + (due?.TimeOfDay ?? TimeSpan.Zero));
    }

    /// <summary>
    /// キーボードで期限を <paramref name="days"/> 日(± 1)動かす。期限が無く開始日だけのときは、開始日を基準に期限を作る。
    /// どちらも無ければそのまま。
    /// </summary>
    public static GanttDates ResizeEndBy(DateTime? start, DateTime? due, int days)
    {
        var basis = due?.Date ?? start?.Date;
        return basis is { } b ? ResizeEnd(start, due, b.AddDays(days)) : new GanttDates(start, due);
    }

    /// <summary>ドラッグ中のツールチップ(「2026/12/1(火) 〜 2026/12/10(木)」。片方だけのときはその日と 〜)。</summary>
    public static string DragLabel(DateTime? start, DateTime? due)
    {
        string F(DateTime d) => d.ToString("yyyy/M/d(ddd)", Ja);
        return (start, due) switch
        {
            ({ } s, { } d) => $"{F(s)} 〜 {F(d)}",
            ({ } s, null) => $"{F(s)} 〜",
            (null, { } d) => $"〜 {F(d)}",
            _ => "",
        };
    }
}
