namespace ToDo.Core;

/// <summary>画面の密度(コントロールの大きさ・余白)。</summary>
public enum UiDensity
{
    Standard = 0,
    Compact = 1,
}

/// <summary>画面の密度の設定値の変換(純粋関数。D-034)。</summary>
public static class DensityRules
{
    /// <summary>既定の密度(標準)。</summary>
    public const UiDensity Default = UiDensity.Standard;

    /// <summary>選べる密度(設定画面の並び)。</summary>
    public static IReadOnlyList<UiDensity> Choices { get; } = new[] { UiDensity.Standard, UiDensity.Compact };

    /// <summary>保存値("standard" / "compact")にする。</summary>
    public static string Serialize(UiDensity density) => density == UiDensity.Compact ? "compact" : "standard";

    /// <summary>保存値から密度へ。未設定・不正な値は標準。</summary>
    public static UiDensity Parse(string? value) =>
        (value ?? "").Trim().ToLowerInvariant() == "compact" ? UiDensity.Compact : Default;

    public static string Label(UiDensity density) => density == UiDensity.Compact ? "コンパクト" : "標準";
}
