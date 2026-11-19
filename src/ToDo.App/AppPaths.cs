namespace ToDo.App;

/// <summary>データ保存先(%LOCALAPPDATA%\ToDo\)。環境変数 TODO_DATA_DIR で上書き可能(検証用)。</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } =
        Environment.GetEnvironmentVariable("TODO_DATA_DIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ToDo");

    public static string DatabaseFile => Path.Combine(DataDirectory, "todo.db");
    public static string AttachmentsDirectory => Path.Combine(DataDirectory, "attachments");
    public static string LogDirectory => Path.Combine(DataDirectory, "logs");
    public static string BackupsDirectory => Path.Combine(DataDirectory, "backups");
}

/// <summary>簡易ログ。個人データ(タスク名等)は出力しない。</summary>
public static class AppLog
{
    public static void Error(string message, Exception? ex = null)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogDirectory);
            var file = Path.Combine(AppPaths.LogDirectory, $"{DateTime.Now:yyyyMMdd}.log");
            File.AppendAllText(file, $"{DateTime.Now:O} {message} {ex?.GetType().Name}: {ex?.Message}{Environment.NewLine}{ex?.StackTrace}{Environment.NewLine}");
        }
        catch { /* ログ失敗は無視 */ }
    }
}
