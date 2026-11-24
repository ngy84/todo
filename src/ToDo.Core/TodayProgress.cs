namespace ToDo.Core;

/// <summary>「今日」の消化状況(M13。D-030)。対象 = 「今日」ビューの対象(<see cref="TodayRules"/>)、消化 = そのうち完了したもの。</summary>
public readonly record struct TodayProgress(int Total, int Done)
{
    /// <summary>完了の割合(0〜1)。対象が 0 件のときは 0。</summary>
    public double Ratio => Total <= 0 ? 0 : Math.Clamp((double)Done / Total, 0, 1);

    /// <summary>進捗リングの中の文言(例: 「5 / 8」)。</summary>
    public string Label => $"{Done} / {Total}";

    /// <summary>リングの下の説明(例: 「5 / 8 完了」。対象が無いときは「今日のタスクはありません」)。</summary>
    public string Caption => Total <= 0 ? "今日のタスクはありません" : Done >= Total ? $"{Label} 完了(すべて完了)" : $"{Label} 完了";
}

/// <summary>ある日(ローカル日付)に完了した件数。</summary>
public readonly record struct DayCount(DateTime Date, int Count);

/// <summary>今日の消化状況の計算(純粋関数。時刻はすべてローカル時刻)。</summary>
public static class TodayProgressRules
{
    /// <summary>棒グラフの日数(今日を含む直近の日数)。</summary>
    public const int DefaultDays = 7;

    /// <summary>「今日」ビューの対象それぞれの完了状態(true = 完了)から進捗を作る。</summary>
    public static TodayProgress Compute(IEnumerable<bool> isDoneOfTodayTasks)
    {
        int total = 0, done = 0;
        foreach (var d in isDoneOfTodayTasks) { total++; if (d) done++; }
        return new TodayProgress(total, done);
    }

    /// <summary>
    /// 直近 <paramref name="days"/> 日(今日を含む。古い日から今日の順)の完了数。完了日時(ローカル)の日付で数える。
    /// 範囲外の日付は無視する。空の日も 0 件として含める。
    /// </summary>
    public static IReadOnlyList<DayCount> LastDays(IEnumerable<DateTime> completedLocal, DateTime localNow, int days = DefaultDays)
    {
        if (days <= 0) return Array.Empty<DayCount>();
        var today = localNow.Date;
        var counts = new int[days];
        foreach (var c in completedLocal)
        {
            var ago = (today - c.Date).Days;      // 0 = 今日
            if (ago < 0 || ago >= days) continue;
            counts[days - 1 - ago]++;
        }
        var list = new List<DayCount>(days);
        for (var i = 0; i < days; i++) list.Add(new DayCount(today.AddDays(i - (days - 1)), counts[i]));
        return list;
    }

    /// <summary>棒の高さ(0〜<paramref name="maxHeight"/>)。最大の日を最大の高さにし、1 件以上の日は最低 <paramref name="minHeight"/> を保つ。0 件は 0。</summary>
    public static double BarHeight(int count, int maxCount, double maxHeight, double minHeight = 3)
    {
        if (count <= 0 || maxCount <= 0) return 0;
        return Math.Max(minHeight, maxHeight * count / maxCount);
    }
}
