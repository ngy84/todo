using ToDo.Core;

namespace ToDo.App;

/// <summary>画面全体で共有する表示の設定(起動時に読み込み、設定画面で変えたとき更新する)。</summary>
public static class UiSettings
{
    /// <summary>週の開始曜日(M16-1。D-031)。ヒートマップ・日付ピッカー・繰り返し(毎週)の曜日の並びに使う。</summary>
    public static DayOfWeek WeekStart { get; set; } = WeekStartRules.Default;

    /// <summary>ヒートマップの表示期間(月。1 / 2 / 3 / 6 / 12。M16。D-031)。</summary>
    public static int HeatmapMonths { get; set; } = HeatmapRules.DefaultMonths;

    /// <summary><see cref="WeekStart"/> を、日付ピッカー(<c>CalendarDatePicker.FirstDayOfWeek</c>)の型に直す。</summary>
    public static Windows.Globalization.DayOfWeek WeekStartForPicker => (Windows.Globalization.DayOfWeek)(int)WeekStart;
}
