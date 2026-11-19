namespace ToDo.Core;

/// <summary>起動時に開く画面の設定(設定画面で選ぶ)。</summary>
public enum StartupMode
{
    /// <summary>最後に開いていた画面(既定)。</summary>
    Last,
    Today,
    All,
}

/// <summary>起動時に開く画面(スマートビュー or グループ/セクション)。</summary>
public sealed record StartupTarget(SmartView? View, Guid? NodeId);

/// <summary>
/// 起動時の画面の決定(D-022)。最後の画面は「view:Today」「node:&lt;GUID&gt;」の文字列で保存する。
/// 保存なし・壊れた値・削除済みのグループ/セクションのときは「今日」にする。
/// </summary>
public static class StartupViewRules
{
    public static StartupMode ParseMode(string? value) => value switch
    {
        "today" => StartupMode.Today,
        "all" => StartupMode.All,
        _ => StartupMode.Last,
    };

    public static string ModeToString(StartupMode mode) => mode switch
    {
        StartupMode.Today => "today",
        StartupMode.All => "all",
        _ => "last",
    };

    public static string EncodeView(SmartView view) => "view:" + view;

    public static string EncodeNode(Guid nodeId) => "node:" + nodeId.ToString("D");

    /// <summary>起動時に開く画面を決める。<paramref name="nodeExists"/> はグループ/セクションの存在確認。</summary>
    public static StartupTarget Resolve(StartupMode mode, string? last, Func<Guid, bool> nodeExists)
    {
        var fallback = new StartupTarget(SmartView.Today, null);
        switch (mode)
        {
            case StartupMode.Today: return fallback;
            case StartupMode.All: return new StartupTarget(SmartView.All, null);
        }

        if (string.IsNullOrEmpty(last)) return fallback;
        if (last.StartsWith("view:", StringComparison.Ordinal)
            && Enum.TryParse<SmartView>(last["view:".Length..], out var view) && Enum.IsDefined(view))
            return new StartupTarget(view, null);
        if (last.StartsWith("node:", StringComparison.Ordinal)
            && Guid.TryParse(last["node:".Length..], out var id) && nodeExists(id))
            return new StartupTarget(null, id);
        return fallback;
    }
}
