namespace ToDo.Core;

/// <summary>ヒートマップの種類(色の系統)。</summary>
public enum HeatmapKind
{
    /// <summary>完了数(緑系)。</summary>
    Completed,
    /// <summary>予定作業数(青系)。完了数と見分けられる別の系統。</summary>
    Planned,
}

/// <summary>ヒートマップの段階色(0〜4 の 5 色。ライト / ダーク別。M16。D-031)。<see cref="ThemeRules"/> の配色プリセットとは独立。</summary>
public static class HeatmapPalette
{
    private static readonly string[] CompletedLight = { "#EBEDF0", "#9BE9A8", "#40C463", "#30A14E", "#216E39" };
    private static readonly string[] CompletedDark = { "#2D333B", "#1B6A35", "#26A641", "#3FCB5E", "#7EE787" };
    private static readonly string[] PlannedLight = { "#EBEDF0", "#B6D6F6", "#6FAEE6", "#2F81C9", "#174F8C" };
    private static readonly string[] PlannedDark = { "#2D333B", "#1A4F85", "#2B6CB0", "#4E9BE6", "#9DCBFA" };

    /// <summary>段階(0〜4)の色("#RRGGBB")。範囲外の段階は丸める。</summary>
    public static string Color(HeatmapKind kind, bool dark, int level)
    {
        var colors = (kind, dark) switch
        {
            (HeatmapKind.Completed, false) => CompletedLight,
            (HeatmapKind.Completed, true) => CompletedDark,
            (HeatmapKind.Planned, false) => PlannedLight,
            _ => PlannedDark,
        };
        return colors[Math.Clamp(level, 0, colors.Length - 1)];
    }

    /// <summary>今日のマスの枠の色(ライト / ダークで背景に対して見える色)。</summary>
    public static string TodayOutline(bool dark) => dark ? "#E6EDF3" : "#24292F";
}
