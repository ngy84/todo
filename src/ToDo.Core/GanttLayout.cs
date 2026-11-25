namespace ToDo.Core;

/// <summary>
/// ガントに載せる 1 件(表示中の一覧の 1 タスク)。<paramref name="DueHasTime"/> は期限切れの判定、<paramref name="StatusColor"/>(<c>#RRGGBB</c>)・<paramref name="StatusName"/> は
/// バーの色と読み上げ・ツールチップに使う(省略できる)。
/// </summary>
public sealed record GanttItem(Guid Id, string Title, string SectionName, DateTime? Start, DateTime? Due, bool IsDone,
    bool DueHasTime = false, string? StatusColor = null, string StatusName = "");

public enum GanttRowKind
{
    /// <summary>セクション見出しの行。</summary>
    Section,
    /// <summary>タスクの行。</summary>
    Task,
}

/// <summary>
/// 縦に並ぶ行 1 つ。<see cref="Index"/> は、<see cref="GanttLayout.Split"/> の日付ありの一覧(<c>Dated</c>)の添字(Task の行のみ。Section の行は -1)。
/// <see cref="Y"/> は先頭からの位置(DIP)。
/// </summary>
public readonly record struct GanttRow(GanttRowKind Kind, int Index, string SectionName, double Y, double Height)
{
    public double Bottom => Y + Height;
}

/// <summary>見えている行(両端を含む添字。行が無い・見えているものが無いときは First &gt; Last)。</summary>
public readonly record struct GanttRowWindow(int First, int Last)
{
    public bool IsEmpty => First > Last;
    public int Count => IsEmpty ? 0 : Last - First + 1;
}

/// <summary>見えている日(範囲の最初の日からの添字。両端を含む)。</summary>
public readonly record struct GanttDayWindow(int FirstDay, int LastDay)
{
    public int Count => Math.Max(0, LastDay - FirstDay + 1);
}

/// <summary>
/// ガントの行と見えている範囲の計算(M14 G2。D-033。純粋関数)。
/// 数千件でも軽くするため、描くのは見えている行と日だけ(スクロールのたびにここで範囲を求めて描き直す)。
/// </summary>
public static class GanttLayout
{
    public const double RowHeight = 28;
    public const double SectionRowHeight = 28;

    /// <summary>見えている範囲の外側にも描く余白の行数・日数(スクロールの途中で空白が見えないように)。</summary>
    public const int Overscan = 3;

    /// <summary>
    /// 日付のあるもの(時間軸に描く。元の並びのまま)と、日付のないもの(下部の「日付なし」にまとめる)に分ける。
    /// </summary>
    public static (IReadOnlyList<GanttItem> Dated, IReadOnlyList<GanttItem> Undated) Split(IEnumerable<GanttItem> items)
    {
        var dated = new List<GanttItem>();
        var undated = new List<GanttItem>();
        foreach (var i in items) (i.Start == null && i.Due == null ? undated : dated).Add(i);
        return (dated, undated);
    }

    /// <summary>
    /// 日付のあるタスクの行を、上から並べる。<paramref name="bySection"/> のとき、セクションが変わるところに見出しの行を入れる
    /// (最初のセクションの前にも。「セクション別」がオフならタスクの行だけ)。
    /// </summary>
    public static IReadOnlyList<GanttRow> Rows(IReadOnlyList<GanttItem> dated, bool bySection)
    {
        var rows = new List<GanttRow>(dated.Count + 8);
        var y = 0.0;
        string? section = null;
        for (var i = 0; i < dated.Count; i++)
        {
            if (bySection && (section == null || dated[i].SectionName != section))
            {
                section = dated[i].SectionName;
                rows.Add(new GanttRow(GanttRowKind.Section, -1, section, y, SectionRowHeight));
                y += SectionRowHeight;
            }
            rows.Add(new GanttRow(GanttRowKind.Task, i, dated[i].SectionName, y, RowHeight));
            y += RowHeight;
        }
        return rows;
    }

    public static double TotalHeight(IReadOnlyList<GanttRow> rows) => rows.Count == 0 ? 0 : rows[^1].Bottom;

    /// <summary>縦位置(DIP)にある行の添字(<paramref name="rows"/> の添字)。範囲外・行が無いときは -1。</summary>
    public static int RowAt(IReadOnlyList<GanttRow> rows, double y)
    {
        if (rows.Count == 0 || y < 0 || y >= TotalHeight(rows)) return -1;
        var lo = 0;
        var hi = rows.Count - 1;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (rows[mid].Y <= y) lo = mid; else hi = mid - 1;
        }
        return lo;
    }

    /// <summary>
    /// 縦スクロール(<paramref name="scrollY"/>)とビューポートの高さで見える行(<paramref name="overscan"/> 行ぶん広げる)。
    /// 行の添字(<paramref name="rows"/> の添字)の範囲を返す。
    /// </summary>
    public static GanttRowWindow VisibleRows(IReadOnlyList<GanttRow> rows, double scrollY, double viewportHeight, int overscan = Overscan)
    {
        if (rows.Count == 0 || viewportHeight <= 0) return new GanttRowWindow(0, -1);
        var top = Math.Max(0, scrollY);
        var bottom = top + viewportHeight;
        if (top >= TotalHeight(rows)) return new GanttRowWindow(0, -1);

        var first = RowAt(rows, top);
        var last = RowAt(rows, Math.Min(bottom - 0.001, TotalHeight(rows) - 0.001));
        if (first < 0) first = 0;
        if (last < 0) last = rows.Count - 1;
        return new GanttRowWindow(Math.Max(0, first - overscan), Math.Min(rows.Count - 1, last + overscan));
    }

    /// <summary>
    /// 横スクロール(<paramref name="scrollX"/>)とビューポートの幅で見える日(<paramref name="overscan"/> 日ぶん広げる。範囲の外には出ない)。
    /// 範囲の最初の日からの添字で返す。
    /// </summary>
    public static GanttDayWindow VisibleDays(GanttRange range, GanttScale scale, double scrollX, double viewportWidth, int overscan = Overscan)
    {
        if (viewportWidth <= 0 || range.Days <= 0) return new GanttDayWindow(0, -1);
        var dips = GanttRules.DipsPerDay(scale);
        var left = Math.Max(0, scrollX);
        var first = (int)Math.Floor(left / dips);
        var last = (int)Math.Floor((left + viewportWidth - 0.001) / dips);
        if (first >= range.Days) return new GanttDayWindow(0, -1);
        return new GanttDayWindow(Math.Max(0, first - overscan), Math.Min(range.Days - 1, last + overscan));
    }

    /// <summary>
    /// 「今日へ」: 今日が見える横スクロールの位置。今日の線がビューポートの左から 1/4 あたりに来るようにして(先の予定を広く見せる)、
    /// 範囲の端を越えない(0 以上、時間軸の幅 − ビューポートの幅 以下。時間軸が狭いときは 0)。
    /// </summary>
    public static double ScrollToToday(GanttRange range, DateTime today, GanttScale scale, double viewportWidth)
    {
        var dips = GanttRules.DipsPerDay(scale);
        var total = GanttRules.TotalWidth(range, scale);
        var todayCenter = GanttRules.XOf(range, today, scale) + dips / 2;
        var target = todayCenter - viewportWidth / 4;
        var max = Math.Max(0, total - viewportWidth);
        return Math.Clamp(target, 0, max);
    }

    /// <summary>これより狭い幅(DIP)では、タスクの列を畳んで、バーの上にタイトルを重ねる(360 DIP の最小幅で使えるようにする。D-033)。</summary>
    public const double NarrowBelowWidth = 560;

    /// <summary>タスクの列の幅(DIP)の上限と下限。</summary>
    public const double ListColumnMax = 260;
    public const double ListColumnMin = 160;

    /// <summary>ガント全体の幅が狭く、タスクの列を畳むか。</summary>
    public static bool IsNarrow(double totalWidth) => totalWidth < NarrowBelowWidth;

    /// <summary>タスクの列の幅(DIP)。狭いときは 0(畳む)。広いときは全体の 1/3 を、上限・下限の間に収める。</summary>
    public static double ListColumnWidth(double totalWidth) =>
        IsNarrow(totalWidth) ? 0 : Math.Clamp(totalWidth / 3, ListColumnMin, ListColumnMax);

    /// <summary>
    /// 狭いとき、バーの上に重ねるタイトルの左端(DIP)。バーが左へスクロールで半分隠れても、見えている左端(<paramref name="scrollX"/>)に
    /// 寄せて読めるようにする(ただしバーの右端からはみ出さない)。バーの左に <see cref="LabelPadding"/> の余白を置く。
    /// </summary>
    public static double LabelX(GanttRect bar, double scrollX, double labelWidth)
    {
        var left = Math.Max(bar.X, scrollX) + LabelPadding;
        var maxLeft = bar.X + bar.Width - labelWidth;               // バーの右端に収まる最大の位置
        if (maxLeft < bar.X + LabelPadding) return bar.X + LabelPadding;   // タイトルがバーより長い: バーの左端に置く
        return Math.Min(left, maxLeft);
    }

    public const double LabelPadding = 4;

    /// <summary>今日の縦線の位置(今日の日の中央。DIP)。範囲の外なら null。</summary>
    public static double? TodayLineX(GanttRange range, DateTime today, GanttScale scale) =>
        range.Contains(today) ? GanttRules.XOf(range, today, scale) + GanttRules.DipsPerDay(scale) / 2 : null;
}
