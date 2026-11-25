namespace ToDo.Core;

/// <summary>
/// 「今日」ビューに含めるかの規則(D-025。純粋関数。時刻はすべてローカル時刻)。
/// 対象 = 期限が今日のタスク ∪ 「今日のタスク」に設定したタスク。期限切れだけでは含めない。ただし、開始日が今日より後のタスクは含めない(D-033)。
/// 「今日のタスク」は持ち越し: 設定した日を過ぎても、完了するか外すまで残る。
/// </summary>
public static class TodayRules
{
    /// <summary>「今日のタスク」に設定するときに保存する日付(その日の 0 時)。</summary>
    public static DateTime SetValue(DateTime localNow) => localNow.Date;

    /// <summary>
    /// 今日ビューに含めるか。
    /// 期限が今日なら(完了していても)含める。「今日のタスク」は、未完了なら含め、完了済みは今日完了したものだけ含める
    /// (翌日には消える。完了済みのものを毎日持ち越さない)。
    /// </summary>
    public static bool IsInToday(DateTime? due, DateTime? todayOn, bool isDone, DateTime? completedAtLocal, DateTime localNow, DateTime? startDate = null)
    {
        if (!IsStarted(startDate, localNow)) return false;     // 開始日が来るまでは、期限が今日でも「今日のタスク」でも出さない(D-033)
        if (DueRules.IsDueToday(due, localNow)) return true;
        if (todayOn == null) return false;
        if (!isDone) return true;
        return completedAtLocal is { } c && c.Date == localNow.Date;
    }

    /// <summary>開始日が来ているか(開始日なし、または開始日が今日以前)。今日より後なら、まだ「今日」には出さない(D-033)。</summary>
    public static bool IsStarted(DateTime? startDate, DateTime localNow) =>
        startDate is not { } s || s.Date <= localNow.Date;

    /// <summary>「持ち越し」の印を付けるか: 今日のタスクに設定した日が過去で、期限が今日ではない未完了のタスク。</summary>
    public static bool IsCarriedOver(DateTime? due, DateTime? todayOn, bool isDone, DateTime localNow) =>
        !isDone && todayOn is { } t && t.Date < localNow.Date && !DueRules.IsDueToday(due, localNow);

    /// <summary>「今日のタスク」に設定されているか(印・メニューの切り替え用)。完了済みでも設定は残る。</summary>
    public static bool IsMarked(DateTime? todayOn) => todayOn != null;
}
