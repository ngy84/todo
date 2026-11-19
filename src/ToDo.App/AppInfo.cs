namespace ToDo.App;

/// <summary>アプリのバージョン(ToDo.App.csproj の Version。D-012: vX.Y.Z)。</summary>
public static class AppInfo
{
    /// <summary>例: "0.7.0"。</summary>
    public static string VersionText { get; } = Resolve();

    private static string Resolve()
    {
        var v = typeof(AppInfo).Assembly.GetName().Version;
        return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{Math.Max(v.Build, 0)}";
    }
}
