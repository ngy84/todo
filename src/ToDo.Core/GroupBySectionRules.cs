namespace ToDo.Core;

/// <summary>
/// 「セクション別」(一覧はセクションの見出しで分ける / かんばんはセクションのレーンで分ける)の状態の決定(D-023)。
/// 一覧とかんばんで状態を共有する(設定 <c>group_by_section</c>)。既定は ON。
/// </summary>
public static class GroupBySectionRules
{
    public const bool Default = true;

    /// <summary>
    /// 保存値から状態を決める。<paramref name="current"/> は新しい設定(「1」/「0」)、
    /// <paramref name="legacyListMode"/> は旧設定 <c>group_list_mode</c>(v0.7.6〜v0.7.8。「flat」ならセクション別を OFF にしていた)。
    /// 新しい設定があればそれを優先し、無ければ旧設定から移行する。どちらも無い・不正なら既定(ON)。
    /// </summary>
    public static bool Resolve(string? current, string? legacyListMode)
    {
        if (current == "1") return true;
        if (current == "0") return false;
        if (legacyListMode == "flat") return false;
        return Default;
    }

    public static string Serialize(bool value) => value ? "1" : "0";
}
