namespace ToDo.Core;

/// <summary>日付での絞り込みの種類(M13 の棒・M16 のヒートマップのクリック。D-032)。</summary>
public enum DayFilterKind
{
    /// <summary>その日に完了したタスク(完了数の棒・ヒートマップ)。</summary>
    Completed,
    /// <summary>その日が予定のタスク(予定作業数のヒートマップ。期限がその日 ∪ 今日のタスクに設定した日がその日)。</summary>
    Planned,
}

/// <summary>日付での絞り込みの表示文言(純粋関数)。</summary>
public static class DayFilterRules
{
    /// <summary>一覧の見出し(例: 「2026/11/24(火) に完了したタスク」)。</summary>
    public static string Title(DayFilterKind kind, DateTime date)
    {
        var day = $"{date:yyyy/M/d}({WeekStartRules.ShortLabel(date.DayOfWeek)})";
        return kind == DayFilterKind.Completed ? $"{day} に完了したタスク" : $"{day} が予定のタスク";
    }

    /// <summary>バナーの説明(解除すると戻る先を案内する)。</summary>
    public static string Banner(SmartView returnView) =>
        returnView == SmartView.Review
            ? "日付での絞り込み中です。「解除」で「ふりかえり」に戻ります。"
            : "日付での絞り込み中です。「解除」で「今日」に戻ります。";

    /// <summary>
    /// 絞り込みから戻る先。「ふりかえり」か「今日」から開いたときはそのビュー、それ以外(他のビューから開いた)は「今日」。
    /// </summary>
    public static SmartView ReturnViewFor(SmartView? current) =>
        current == SmartView.Review ? SmartView.Review : SmartView.Today;
}
