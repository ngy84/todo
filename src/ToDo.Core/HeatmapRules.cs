using System.Globalization;

namespace ToDo.Core;

/// <summary>ヒートマップの 1 マス。</summary>
/// <param name="Date">その日(ローカル日付)。</param>
/// <param name="InRange">表示する期間(期間の最初の日 〜 今日の週の先の予定の範囲)の中か。外のマスは描かない。</param>
/// <param name="IsFuture">今日より先か(完了数では空白にする)。</param>
/// <param name="IsToday">今日か(枠を付ける)。</param>
public readonly record struct HeatmapCell(DateTime Date, bool InRange, bool IsFuture, bool IsToday);

/// <summary>ヒートマップの 1 列(= 1 週。開始曜日から 7 日)。</summary>
/// <param name="MonthLabel">この週に月の 1 日が含まれるとき、その月(1〜12)。月名を列の上に出す。なければ null。</param>
public sealed record HeatmapWeek(IReadOnlyList<HeatmapCell> Cells, int? MonthLabel);

/// <summary>ヒートマップの配置(週の列の並び。古い週が左)。</summary>
public sealed record HeatmapLayout(DateTime RangeStart, DateTime Today, IReadOnlyList<HeatmapWeek> Weeks, int TodayColumn);

/// <summary>
/// ヒートマップ(M16。D-031)の計算(純粋関数。時刻はすべてローカル日付)。
/// 段階: 0 件は 0、1 件以上は 1〜4。表示期間の月数と、配置(週の列)、日別の件数の数え方。
/// </summary>
public static class HeatmapRules
{
    /// <summary>選べる表示期間(月)。</summary>
    public static readonly IReadOnlyList<int> MonthChoices = new[] { 1, 2, 3, 6, 12 };

    public const int DefaultMonths = 3;

    /// <summary>今日より先に足す週の数(予定作業数の先の予定を見るため)。</summary>
    public const int FutureWeeks = 4;

    /// <summary>段階の数(0 を除く)。</summary>
    public const int MaxLevel = 4;

    /// <summary>保存値から表示期間(月)を復元する。選べる値以外・空・数値でないときは既定(3)。</summary>
    public static int ParseMonths(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && MonthChoices.Contains(n) ? n : DefaultMonths;

    public static string SerializeMonths(int months) => (MonthChoices.Contains(months) ? months : DefaultMonths).ToString(CultureInfo.InvariantCulture);

    public static string MonthsLabel(int months) => $"{months} か月";

    /// <summary>
    /// 段階(0〜4)。0 件は常に 0。最大が 4 件以下のときは件数をそのまま段階にする。
    /// それより多いときは最大に対する割合で、〜25% → 1、〜50% → 2、〜75% → 3、それ以上 → 4。
    /// </summary>
    public static int Level(int count, int max)
    {
        if (count <= 0 || max <= 0) return 0;
        if (max <= MaxLevel) return Math.Min(count, MaxLevel);
        return Math.Clamp((int)Math.Ceiling(count * (double)MaxLevel / max), 1, MaxLevel);
    }

    /// <summary>表示期間の最初の日(今日の <paramref name="months"/> か月前の同じ日。月末は丸める)。</summary>
    public static DateTime RangeStart(DateTime today, int months) => today.Date.AddMonths(-Math.Max(1, months));

    /// <summary>
    /// 配置を作る。最初の列は期間の最初の日を含む週、最後の列は「今日から <paramref name="futureWeeks"/> 週先の日」を含む週。
    /// 各列は開始曜日から 7 日(<see cref="WeekStartRules"/>)。期間より前のマスは <see cref="HeatmapCell.InRange"/> が false。
    /// </summary>
    public static HeatmapLayout Layout(DateTime today, int months, DayOfWeek weekStart, int futureWeeks = FutureWeeks)
    {
        today = today.Date;
        var rangeStart = RangeStart(today, months);
        var first = WeekStartRules.StartOfWeek(rangeStart, weekStart);
        var last = WeekStartRules.StartOfWeek(today.AddDays(7 * Math.Max(0, futureWeeks)), weekStart);
        var weeks = new List<HeatmapWeek>();
        var todayColumn = 0;
        for (var ws = first; ws <= last; ws = ws.AddDays(7))
        {
            var cells = new List<HeatmapCell>(7);
            int? monthLabel = null;
            for (var i = 0; i < 7; i++)
            {
                var d = ws.AddDays(i);
                var inRange = d >= rangeStart;
                cells.Add(new HeatmapCell(d, inRange, d > today, d == today));
                if (inRange && d.Day == 1) monthLabel = d.Month;
                if (d == today) todayColumn = weeks.Count;
            }
            weeks.Add(new HeatmapWeek(cells, monthLabel));
        }
        return new HeatmapLayout(rangeStart, today, weeks, todayColumn);
    }

    /// <summary>日付(ローカル)の並びを、<paramref name="from"/>〜<paramref name="to"/>(両端を含む)の日ごとの件数にする。範囲外は無視。</summary>
    public static Dictionary<DateTime, int> CountByDay(IEnumerable<DateTime> days, DateTime from, DateTime to)
    {
        var map = new Dictionary<DateTime, int>();
        foreach (var d in days)
        {
            var day = d.Date;
            if (day < from.Date || day > to.Date) continue;
            map[day] = map.TryGetValue(day, out var n) ? n + 1 : 1;
        }
        return map;
    }

    /// <summary>
    /// 予定作業数: 各日について「期限がその日のタスク ∪ 今日のタスクに設定した日がその日のタスク」の件数(同じタスクは同じ日に 1 件)。
    /// 期限と設定日が別の日なら、その両方の日に数える。範囲外の日は無視。
    /// </summary>
    public static Dictionary<DateTime, int> CountPlanned(IEnumerable<(DateTime? Due, DateTime? TodayOn)> tasks, DateTime from, DateTime to)
    {
        var map = new Dictionary<DateTime, int>();
        foreach (var (due, todayOn) in tasks)
        {
            DateTime? a = due?.Date, b = todayOn?.Date;
            if (a is { } da && da >= from.Date && da <= to.Date) map[da] = map.TryGetValue(da, out var n) ? n + 1 : 1;
            if (b is { } db && db != a && db >= from.Date && db <= to.Date) map[db] = map.TryGetValue(db, out var m) ? m + 1 : 1;
        }
        return map;
    }

    /// <summary>日別の件数の最大(段階の基準)。<paramref name="counts"/> のうち、<paramref name="from"/>〜<paramref name="to"/> の日だけを見る。</summary>
    public static int Max(IReadOnlyDictionary<DateTime, int> counts, DateTime from, DateTime to)
    {
        var max = 0;
        foreach (var (d, c) in counts) if (d >= from.Date && d <= to.Date && c > max) max = c;
        return max;
    }
}
