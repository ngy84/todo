namespace ToDo.Core;

/// <summary>バーの見た目(塗りの色 <c>#RRGGBB</c>・不透明度・期限切れか)。</summary>
public readonly record struct GanttBarStyle(string FillColor, double Opacity, bool IsOverdue);

/// <summary>
/// ガントのバーの見た目と、読み上げ・ツールチップの文(M14 G2。D-033。純粋関数)。
/// 色はステータスの色。完了はグレーで薄く(期限切れの強調はしない)。未完了で期限を過ぎていれば、期限の側を赤で強調する(<see cref="GanttRules.OverdueCap"/>)。
/// </summary>
public static class GanttStyle
{
    /// <summary>完了したタスクのバーの色(グレー)と不透明度(薄く)。</summary>
    public const string DoneColor = "#808080";
    public const double DoneOpacity = 0.55;

    public static GanttBarStyle Of(GanttItem item, DateTime localNow) =>
        item.IsDone
            ? new GanttBarStyle(DoneColor, DoneOpacity, false)
            : new GanttBarStyle(GroupColorRules.Normalize(item.StatusColor), 1.0, DueRules.IsOverdue(item.Due, item.DueHasTime, localNow, false));

    /// <summary>期間の文(「2026/12/1(火) 〜 2026/12/10(木)」。片方だけなら 〜 を付ける。日付なしは「日付なし」)。</summary>
    public static string Period(GanttItem item) =>
        item.Start == null && item.Due == null ? "日付なし" : GanttEdit.DragLabel(item.Start, item.Due);

    /// <summary>バーの読み上げの名前(「タイトル、期間、ステータス、期限切れ / 完了」)。空の要素は入れない。</summary>
    public static string Name(GanttItem item, DateTime localNow)
    {
        var parts = new List<string> { item.Title, Period(item) };
        if (item.StatusName.Length > 0) parts.Add(item.StatusName);
        if (item.IsDone) parts.Add("完了");
        else if (DueRules.IsOverdue(item.Due, item.DueHasTime, localNow, false)) parts.Add("期限切れ");
        return string.Join("、", parts.Where(p => p.Length > 0));
    }

    /// <summary>バーのツールチップ(タイトル・期間・ステータス・期限切れ / 完了を、1 行ずつ)。</summary>
    public static string Tooltip(GanttItem item, DateTime localNow)
    {
        var lines = new List<string> { item.Title, Period(item) };
        if (item.StatusName.Length > 0) lines.Add("ステータス: " + item.StatusName);
        if (item.IsDone) lines.Add("完了");
        else if (DueRules.IsOverdue(item.Due, item.DueHasTime, localNow, false)) lines.Add("期限切れ");
        return string.Join("\n", lines);
    }
}
