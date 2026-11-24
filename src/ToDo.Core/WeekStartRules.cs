using System.Globalization;

namespace ToDo.Core;

/// <summary>
/// 週の開始曜日(M16-1。D-031)。設定は 0〜6(日〜土。<see cref="DayOfWeek"/> の値)で保存し、不正な値は既定(日曜)に戻す。
/// ヒートマップの行の並び・日付ピッカーの週の開始・繰り返し(毎週)の曜日の並びに使う。
/// 繰り返しの日付計算(<see cref="RecurrenceCalculator"/>)は、週の開始に依存しない(月曜基準で固定)。
/// </summary>
public static class WeekStartRules
{
    /// <summary>既定の開始曜日(日曜)。</summary>
    public const DayOfWeek Default = DayOfWeek.Sunday;

    /// <summary>選べる開始曜日(日〜土の 7 種。設定画面の並び)。</summary>
    public static readonly IReadOnlyList<DayOfWeek> Choices = new[]
    {
        DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday,
        DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday,
    };

    /// <summary>保存値("0"〜"6")から開始曜日を復元する。空・数値でない・範囲外は既定。</summary>
    public static DayOfWeek Parse(string? value) =>
        int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 0 and <= 6
            ? (DayOfWeek)n
            : Default;

    /// <summary>保存値("0"〜"6")にする。</summary>
    public static string Serialize(DayOfWeek start) =>
        ((int)start).ToString(CultureInfo.InvariantCulture);

    /// <summary>開始曜日から始まる 7 曜日の並び(例: 月曜始まりなら 月 火 水 木 金 土 日)。</summary>
    public static IReadOnlyList<DayOfWeek> Order(DayOfWeek start)
    {
        var list = new DayOfWeek[7];
        for (var i = 0; i < 7; i++) list[i] = (DayOfWeek)(((int)start + i) % 7);
        return list;
    }

    /// <summary>その日が、開始曜日から数えて週の何番目か(0〜6。開始曜日の日が 0)。ヒートマップの行の位置。</summary>
    public static int Position(DateTime date, DayOfWeek start) => ((int)date.DayOfWeek - (int)start + 7) % 7;

    /// <summary>その日を含む週の最初の日(開始曜日の日。時刻は切り捨て)。ヒートマップの列(週)の区切り。</summary>
    public static DateTime StartOfWeek(DateTime date, DayOfWeek start) => date.Date.AddDays(-Position(date, start));

    /// <summary>曜日の 1 文字表記(日・月・火・水・木・金・土)。</summary>
    public static string ShortLabel(DayOfWeek d) => "日月火水木金土"[(int)d].ToString();

    /// <summary>設定画面の表示名(「日曜日」など)。</summary>
    public static string Label(DayOfWeek d) => ShortLabel(d) + "曜日";
}
