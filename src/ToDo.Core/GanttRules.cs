using System.Globalization;

namespace ToDo.Core;

/// <summary>ガントの拡大縮小の段階(D-033)。</summary>
public enum GanttScale
{
    Day = 0,
    Week = 1,
    Month = 2,
}

/// <summary>バーの種類。開始日と期限のどちらがあるかで決まる。</summary>
public enum GanttBarKind
{
    /// <summary>開始日 〜 期限(両方ある)。日数ぶんの幅のバー。</summary>
    Span,
    /// <summary>期限だけ。1 日幅のマーク(◆)。</summary>
    DueOnly,
    /// <summary>開始日だけ。開始日から右へ開いた形(▶)。</summary>
    StartOnly,
    /// <summary>どちらも無い。時間軸には描かず、下部の「日付なし」にまとめる。</summary>
    None,
}

/// <summary>バーの位置(日付)。<see cref="EndDay"/> は期限の日(その日の終わりまで)。StartOnly は <c>EndDay</c> が null(開いた形)。</summary>
public readonly record struct GanttBar(GanttBarKind Kind, DateTime? StartDay, DateTime? EndDay);

/// <summary>表示する日付の範囲(両端を含む。日付だけ)。</summary>
public readonly record struct GanttRange(DateTime First, DateTime Last)
{
    public int Days => (Last.Date - First.Date).Days + 1;
    public bool Contains(DateTime d) => d.Date >= First.Date && d.Date <= Last.Date;
}

/// <summary>画面に描く 1 つの矩形(横の位置と幅。DIP)。</summary>
public readonly record struct GanttRect(double X, double Width);

public enum GanttTickKind
{
    /// <summary>月の見出し(月の初日。範囲の最初は途中の日でも置く)。</summary>
    Month,
    /// <summary>週の区切り(週の開始曜日)。</summary>
    Week,
    /// <summary>日。</summary>
    Day,
}

/// <summary>目盛り 1 つ。<see cref="X"/> はその日の左端(DIP)。</summary>
public readonly record struct GanttTick(DateTime Date, GanttTickKind Kind, string Label, double X);

/// <summary>
/// ガントチャートの計算(M14。D-033。純粋関数。日付はローカルの日付だけを使う)。
/// 範囲・日付 ↔ 位置の変換・バーの種類と矩形・目盛り。描画(自前の Canvas)は App が行う。
/// </summary>
public static class GanttRules
{
    /// <summary>既定の段階(週)。</summary>
    public const GanttScale DefaultScale = GanttScale.Week;

    /// <summary>表示範囲の前後に足す余白の日数(D-033: 前後 2 週間)。</summary>
    public const int MarginDays = 14;

    /// <summary>時間軸の幅の上限(DIP)。これを超える範囲は、粗い段階へ切り替える。</summary>
    public const double MaxWidth = 20000;

    /// <summary>期限だけのマーク(◆)の最小の幅(月の段階の 1 日 = 3 DIP でも見えるように)。</summary>
    public const double MarkMinWidth = 12;

    /// <summary>開始日だけの開いた形(▶)の最小の幅。</summary>
    public const double OpenEndedMinWidth = 24;

    /// <summary>開いた形の長さ(日数)。</summary>
    public const int OpenEndedDays = 3;

    public static readonly IReadOnlyList<GanttScale> Scales = new[] { GanttScale.Day, GanttScale.Week, GanttScale.Month };

    /// <summary>1 日あたりの幅(DIP。日 24 / 週 8 / 月 3)。</summary>
    public static double DipsPerDay(GanttScale scale) => scale switch
    {
        GanttScale.Day => 24,
        GanttScale.Month => 3,
        _ => 8,
    };

    public static string ScaleLabel(GanttScale scale) => scale switch
    {
        GanttScale.Day => "日",
        GanttScale.Month => "月",
        _ => "週",
    };

    // ───────── バー ─────────

    public static GanttBarKind KindOf(DateTime? start, DateTime? due) =>
        (start, due) switch
        {
            (not null, not null) => GanttBarKind.Span,
            (null, not null) => GanttBarKind.DueOnly,
            (not null, null) => GanttBarKind.StartOnly,
            _ => GanttBarKind.None,
        };

    /// <summary>タスクのバー(日付だけにそろえる)。開始日 &gt; 期限のような不正な組は、そのまま返す(整合は <see cref="TaskDateRules"/> が保つ)。</summary>
    public static GanttBar Bar(DateTime? start, DateTime? due)
    {
        var s = start?.Date;
        var d = due?.Date;
        return KindOf(s, d) switch
        {
            GanttBarKind.Span => new GanttBar(GanttBarKind.Span, s, d),
            GanttBarKind.DueOnly => new GanttBar(GanttBarKind.DueOnly, d, d),
            GanttBarKind.StartOnly => new GanttBar(GanttBarKind.StartOnly, s, null),
            _ => new GanttBar(GanttBarKind.None, null, null),
        };
    }

    /// <summary>「日付なし」にまとめるタスクの数。</summary>
    public static int CountUndated(IEnumerable<(DateTime? Start, DateTime? Due)> tasks) =>
        tasks.Count(t => t.Start == null && t.Due == null);

    // ───────── 範囲・位置 ─────────

    /// <summary>
    /// 表示範囲: 表示中のタスクの最小の開始日・最大の期限(開始日だけ・期限だけも含める)と今日を含み、前後に <see cref="MarginDays"/> 日を足す。
    /// 日付のあるタスクが無いときは、今日の前後だけ。
    /// </summary>
    public static GanttRange Range(IEnumerable<(DateTime? Start, DateTime? Due)> tasks, DateTime today)
    {
        var first = today.Date;
        var last = today.Date;
        foreach (var (start, due) in tasks)
        {
            foreach (var d in new[] { start, due })
            {
                if (d is not { } v) continue;
                if (v.Date < first) first = v.Date;
                if (v.Date > last) last = v.Date;
            }
        }
        return new GanttRange(first.AddDays(-MarginDays), last.AddDays(MarginDays));
    }

    public static double TotalWidth(GanttRange range, GanttScale scale) => range.Days * DipsPerDay(scale);

    /// <summary>
    /// 範囲が長すぎて時間軸が <see cref="MaxWidth"/> を超えるときは、細かい段階から粗い段階へ落とす
    /// (要求した段階より細かくはしない。月でも超えるときは月のまま)。
    /// </summary>
    public static GanttScale FitScale(GanttRange range, GanttScale requested)
    {
        for (var s = requested; s <= GanttScale.Month; s++)
            if (TotalWidth(range, s) <= MaxWidth) return s;
        return GanttScale.Month;
    }

    /// <summary>日付の左端の位置(範囲の最初の日 = 0)。</summary>
    public static double XOf(GanttRange range, DateTime date, GanttScale scale) =>
        (date.Date - range.First.Date).Days * DipsPerDay(scale);

    /// <summary>位置(DIP)に当たる日付(その日の中なら同じ日)。範囲の外も、そのまま日付にする。</summary>
    public static DateTime DateAt(GanttRange range, double x, GanttScale scale) =>
        range.First.Date.AddDays((int)Math.Floor(x / DipsPerDay(scale)));

    /// <summary>
    /// バーの矩形。Span は開始日の左端から期限の日の右端まで(期限の日の終わりまで)。
    /// DueOnly は期限の日の中央に、最小幅つきのマーク。StartOnly は開始日の左端から、右へ開いた形。None は null。
    /// </summary>
    public static GanttRect? Rect(GanttRange range, GanttBar bar, GanttScale scale)
    {
        var dips = DipsPerDay(scale);
        switch (bar.Kind)
        {
            case GanttBarKind.Span:
            {
                var x = XOf(range, bar.StartDay!.Value, scale);
                var days = Math.Max(1, (bar.EndDay!.Value.Date - bar.StartDay.Value.Date).Days + 1);
                return new GanttRect(x, days * dips);
            }
            case GanttBarKind.DueOnly:
            {
                var width = Math.Max(dips, MarkMinWidth);
                var center = XOf(range, bar.StartDay!.Value, scale) + dips / 2;
                return new GanttRect(center - width / 2, width);
            }
            case GanttBarKind.StartOnly:
                return new GanttRect(XOf(range, bar.StartDay!.Value, scale), Math.Max(dips * OpenEndedDays, OpenEndedMinWidth));
            default:
                return null;
        }
    }

    /// <summary>期限切れのバーの強調(赤)にする部分(D-033)。バーの右端(期限の側)の 1 日ぶん(最小 <see cref="OverdueCapMinWidth"/>。バーより長くならない)。◆ のマークは全体。</summary>
    public static GanttRect OverdueCap(GanttRect bar, GanttBarKind kind, GanttScale scale)
    {
        if (kind == GanttBarKind.DueOnly) return bar;
        var width = Math.Min(bar.Width, Math.Max(DipsPerDay(scale), OverdueCapMinWidth));
        return new GanttRect(bar.X + bar.Width - width, width);
    }

    /// <summary>期限切れの強調の最小の幅(月の段階の 1 日 = 3 DIP でも見えるように)。</summary>
    public const double OverdueCapMinWidth = 6;

    /// <summary>週末(土・日)か。背景を薄くするために使う(祝日は扱わない)。</summary>
    public static bool IsWeekend(DateTime d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    // ───────── 目盛り ─────────

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// 目盛り(日付の昇順)。月の見出しは全段階で置く(範囲の最初と、各月の 1 日。1 月と最初だけ年を付ける)。
    /// 週の区切りは日・週の段階で週の開始曜日ごと(ラベルは日)。日は日の段階だけ(ラベルは日)。
    /// </summary>
    public static IReadOnlyList<GanttTick> Ticks(GanttRange range, GanttScale scale, DayOfWeek weekStart)
    {
        var ticks = new List<GanttTick>();
        var dips = DipsPerDay(scale);
        var first = range.First.Date;
        for (var i = 0; i < range.Days; i++)
        {
            var d = first.AddDays(i);
            var x = i * dips;
            if (i == 0 || d.Day == 1)
            {
                var withYear = i == 0 || d.Month == 1;
                ticks.Add(new GanttTick(d, GanttTickKind.Month, withYear ? $"{d.Year}年{d.Month}月" : $"{d.Month}月", x));
            }
            if (scale != GanttScale.Month && d.DayOfWeek == weekStart)
                ticks.Add(new GanttTick(d, GanttTickKind.Week, d.Day.ToString(Inv), x));
            if (scale == GanttScale.Day)
                ticks.Add(new GanttTick(d, GanttTickKind.Day, d.Day.ToString(Inv), x));
        }
        return ticks;
    }
}
