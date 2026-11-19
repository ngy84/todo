using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ToDo.Data;

/// <summary>バックアップ・復元の失敗(利用者に表示できる日本語のメッセージを持つ)。</summary>
public class BackupException : Exception
{
    public BackupException(string message) : base(message) { }
}

/// <summary>バックアップの内容(manifest.json)。</summary>
public sealed record BackupInfo(
    string AppVersion, DateTime CreatedUtc, string LastMigration, int TaskCount, int AttachmentCount);

/// <summary>
/// バックアップ(DB のスナップショット + 添付ファイルを ZIP にまとめる)と復元(仕様 6 章)。
/// ZIP の構成: <c>manifest.json</c> / <c>todo.db</c> / <c>attachments/{taskId}/{attachmentId}/{ファイル名}</c>。
/// 復元は SQLite のバックアップ API で稼働中の DB へ書き戻すため、アプリの再起動は不要。
/// 復元の前には現在のデータを自動でバックアップする。
/// </summary>
public sealed class BackupService
{
    private const string Format = "ToDoBackup";
    private const int FormatVersion = 1;
    private const string ManifestName = "manifest.json";
    private const string DbName = "todo.db";
    private const string AttachmentsPrefix = "attachments/";

    private readonly string _dbFile;
    private readonly AttachmentStore _store;
    private readonly Func<TodoDbContext> _contextFactory;
    private readonly string _appVersion;

    public BackupService(string dbFile, AttachmentStore store, Func<TodoDbContext> contextFactory, string appVersion)
    {
        _dbFile = dbFile;
        _store = store;
        _contextFactory = contextFactory;
        _appVersion = appVersion;
    }

    // ───────── バックアップ ─────────

    /// <summary>現在のデータを ZIP に書き出す。</summary>
    public async Task<BackupInfo> ExportAsync(string zipPath)
    {
        var work = NewTempDir();
        try
        {
            // DB は稼働中でも一貫したスナップショットを取る(バックアップ API)
            var snapshot = Path.Combine(work, DbName);
            using (var source = Open(_dbFile))
            using (var dest = Open(snapshot))
                source.BackupDatabase(dest);
            SqliteConnection.ClearAllPools();

            var info = ReadDatabaseInfo(snapshot);
            var attachmentPaths = ReadScalarList(snapshot, "SELECT StoredPath FROM Attachments");

            var tmpZip = zipPath + ".tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(zipPath))!);
            if (File.Exists(tmpZip)) File.Delete(tmpZip);

            using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
            {
                var manifest = info with { AppVersion = _appVersion, CreatedUtc = DateTime.UtcNow };
                var entry = zip.CreateEntry(ManifestName);
                await using (var s = entry.Open())
                    await JsonSerializer.SerializeAsync(s, new Manifest(Format, FormatVersion, manifest), JsonOptions);

                zip.CreateEntryFromFile(snapshot, DbName, CompressionLevel.Optimal);

                foreach (var rel in attachmentPaths)
                {
                    var full = _store.FullPath(rel);
                    if (File.Exists(full)) zip.CreateEntryFromFile(full, AttachmentsPrefix + rel, CompressionLevel.Optimal);
                }
            }

            File.Move(tmpZip, zipPath, overwrite: true);
            return info with { AppVersion = _appVersion };
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDir(work);
        }
    }

    // ───────── 復元 ─────────

    /// <summary>ZIP の manifest だけを読んで内容を返す(復元前の確認表示用)。</summary>
    public BackupInfo ReadInfo(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            return ReadManifest(zip).Info;
        }
        catch (InvalidDataException) { throw new BackupException("バックアップファイルを読み込めません(ZIP が壊れています)。"); }
        catch (FileNotFoundException) { throw new BackupException("バックアップファイルが見つかりません。"); }
    }

    /// <summary>
    /// バックアップから復元する。現在のデータはすべて置き換えられる(事前に <paramref name="autoBackupDir"/> へ自動バックアップ)。
    /// 失敗した場合、現在のデータは変更されない(検証は書き戻しの前にすべて行う)。
    /// </summary>
    public async Task<BackupInfo> RestoreAsync(string zipPath, string autoBackupDir)
    {
        var work = NewTempDir();
        try
        {
            // 1. 展開と検証(ここまでは現在のデータに一切触れない)
            BackupInfo info;
            try
            {
                using var zip = ZipFile.OpenRead(zipPath);
                info = ReadManifest(zip).Info;
                ExtractSafely(zip, work);
            }
            catch (InvalidDataException) { throw new BackupException("バックアップファイルを読み込めません(ZIP が壊れています)。"); }
            catch (FileNotFoundException) { throw new BackupException("バックアップファイルが見つかりません。"); }

            var restoredDb = Path.Combine(work, DbName);
            if (!File.Exists(restoredDb)) throw new BackupException("バックアップに DB(todo.db)が含まれていません。");
            VerifyDatabase(restoredDb);

            // 2. 現在のデータを自動バックアップ
            Directory.CreateDirectory(autoBackupDir);
            await ExportAsync(Path.Combine(autoBackupDir, $"auto-before-restore-{DateTime.Now:yyyyMMdd-HHmmss}.zip"));

            // 3. DB の書き戻し(稼働中の DB へバックアップ API で上書き)
            SqliteConnection.ClearAllPools();
            using (var source = Open(restoredDb))
            using (var dest = Open(_dbFile))
                source.BackupDatabase(dest);
            SqliteConnection.ClearAllPools();

            // 古いバージョンのバックアップは、現在のスキーマまで移行する
            await using (var ctx = _contextFactory())
                await ctx.Database.MigrateAsync();

            // 4. 添付ファイルの置き換え
            ReplaceAttachments(Path.Combine(work, "attachments"));

            return info;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            TryDeleteDir(work);
        }
    }

    // ───────── 内部 ─────────

    private sealed record Manifest(string Format, int FormatVersion, BackupInfo Info);

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static (Manifest Manifest, BackupInfo Info) ReadManifest(ZipArchive zip)
    {
        var entry = zip.GetEntry(ManifestName) ?? throw new BackupException("ToDo のバックアップファイルではありません(manifest.json がありません)。");
        Manifest? m;
        try
        {
            using var s = entry.Open();
            m = JsonSerializer.Deserialize<Manifest>(s, JsonOptions);
        }
        catch (JsonException) { throw new BackupException("バックアップの情報(manifest.json)が壊れています。"); }

        if (m == null || m.Format != Format || m.Info == null)
            throw new BackupException("ToDo のバックアップファイルではありません。");
        if (m.FormatVersion > FormatVersion)
            throw new BackupException("このバックアップは新しい形式です。アプリを最新版に更新してから復元してください。");
        return (m, m.Info);
    }

    /// <summary>ZIP を展開する。保存先の外へ出るパス(Zip Slip)や想定外の名前は拒否する。</summary>
    private static void ExtractSafely(ZipArchive zip, string targetDir)
    {
        var root = Path.GetFullPath(targetDir) + Path.DirectorySeparatorChar;
        foreach (var entry in zip.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue;   // フォルダのエントリ
            var name = entry.FullName.Replace('\\', '/');
            var allowed = name == ManifestName || name == DbName || name.StartsWith(AttachmentsPrefix, StringComparison.Ordinal);
            if (!allowed) continue;

            var dest = Path.GetFullPath(Path.Combine(targetDir, name.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase) || name.Split('/').Contains(".."))
                throw new BackupException("バックアップに不正なパスが含まれているため、復元を中止しました。");

            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            entry.ExtractToFile(dest, overwrite: true);
        }
    }

    /// <summary>復元する DB の整合性とスキーマのバージョンを確認する。</summary>
    private void VerifyDatabase(string dbFile)
    {
        try
        {
            using var conn = Open(dbFile);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA integrity_check";
                if ((cmd.ExecuteScalar() as string) != "ok") throw new BackupException("バックアップの DB が壊れています。");
            }

            var applied = ReadScalarList(dbFile, "SELECT MigrationId FROM __EFMigrationsHistory");
            using var ctx = _contextFactory();
            var known = ctx.Database.GetMigrations().ToHashSet();
            if (applied.Any(id => !known.Contains(id)))
                throw new BackupException("このバックアップは、より新しいバージョンのアプリで作成されています。アプリを更新してから復元してください。");
        }
        catch (SqliteException)
        {
            throw new BackupException("バックアップの DB を読み込めません。ファイルが壊れているか、ToDo のバックアップではありません。");
        }
    }

    private void ReplaceAttachments(string extractedRoot)
    {
        if (Directory.Exists(_store.Root))
        {
            foreach (var file in Directory.EnumerateFiles(_store.Root, "*", SearchOption.AllDirectories))
                TryDeleteFile(file);
            _store.RemoveEmptyFolders();
        }
        if (!Directory.Exists(extractedRoot)) return;

        foreach (var file in Directory.EnumerateFiles(extractedRoot, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(extractedRoot, file);
            var dest = Path.Combine(_store.Root, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    private BackupInfo ReadDatabaseInfo(string dbFile)
    {
        var migration = ReadScalarList(dbFile, "SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 1")
            .FirstOrDefault() ?? "";
        return new BackupInfo(_appVersion, DateTime.UtcNow, migration,
            CountRows(dbFile, "Tasks"), CountRows(dbFile, "Attachments"));
    }

    private static int CountRows(string dbFile, string table)
    {
        using var conn = Open(dbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static List<string> ReadScalarList(string dbFile, string sql)
    {
        using var conn = Open(dbFile);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var list = new List<string>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(r.GetString(0));
        return list;
    }

    // プールを使わず(ファイルを確実に解放できるように)開く
    private static SqliteConnection Open(string file)
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        conn.Open();
        return conn;
    }

    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "todo-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void TryDeleteDir(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static void TryDeleteFile(string file)
    {
        try { File.Delete(file); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
