using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.7.0: バックアップ(ZIP)と復元。実ファイルの SQLite DB で検証する。</summary>
public sealed class BackupServiceTests : IDisposable
{
    private sealed class FileFactory : IDbContextFactory<TodoDbContext>
    {
        private readonly string _file;
        public FileFactory(string file) => _file = file;
        public TodoDbContext CreateDbContext() => new(new DbContextOptionsBuilder<TodoDbContext>()
            .UseSqlite(new SqliteConnectionStringBuilder { DataSource = _file, Pooling = false }.ToString()).Options);
    }

    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 8, 7, 6, 5, 4, 3, 2 };

    private readonly string _root = Path.Combine(Path.GetTempPath(), "todo-bk-" + Guid.NewGuid().ToString("N"));
    private readonly string _dbFile;
    private readonly AttachmentStore _store;
    private readonly FileFactory _factory;
    private readonly TodoService _svc;
    private readonly BackupService _backup;
    private readonly string _auto;

    public BackupServiceTests()
    {
        Directory.CreateDirectory(_root);
        _dbFile = Path.Combine(_root, "live", "todo.db");
        Directory.CreateDirectory(Path.GetDirectoryName(_dbFile)!);
        _store = new AttachmentStore(Path.Combine(_root, "live", "attachments"));
        _auto = Path.Combine(_root, "auto");
        _factory = new FileFactory(_dbFile);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, attachments: _store);
        _backup = new BackupService(_dbFile, _store, () => _factory.CreateDbContext(), "9.9.9");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private string Zip(string name = "backup.zip") => Path.Combine(_root, name);

    private async Task<(Group g, Section s, TaskItem t, Attachment a)> Seed(string title = "元のタスク")
    {
        var g = await _svc.CreateGroupAsync("グループ");
        var s = g.Sections.Single();
        var t = await _svc.CreateTaskAsync(s.Id, title);
        await _svc.AddTagToTaskAsync(t.Id, "タグ");
        await _svc.AddSubtaskAsync(t.Id, "サブタスク");
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 7, 1), false);
        using var ms = new MemoryStream(PngBytes);
        var a = await _svc.AddAttachmentAsync(t.Id, ms, "画像.png");
        return (g, s, t, a);
    }

    // ───────── バックアップ ─────────

    [Fact]
    public async Task Export_CreatesZipWithManifestDbAndAttachments()
    {
        var (_, _, t, a) = await Seed();

        var info = await _backup.ExportAsync(Zip());

        Assert.Equal("9.9.9", info.AppVersion);
        Assert.Equal(1, info.TaskCount);
        Assert.Equal(1, info.AttachmentCount);
        Assert.False(string.IsNullOrEmpty(info.LastMigration));

        using var zip = ZipFile.OpenRead(Zip());
        var names = zip.Entries.Select(e => e.FullName).ToList();
        Assert.Contains("manifest.json", names);
        Assert.Contains("todo.db", names);
        Assert.Contains("attachments/" + a.StoredPath, names);
        Assert.False(File.Exists(Zip() + ".tmp"));
    }

    [Fact]
    public async Task Export_DoesNotChangeTheLiveData()
    {
        var (_, s, t, a) = await Seed();
        await _backup.ExportAsync(Zip());

        Assert.Single(await _svc.GetTasksAsync(s.Id));
        Assert.True(_store.Exists(a.StoredPath));
    }

    [Fact]
    public async Task Export_ExcludesFilesThatAreNotRegistered()
    {
        await Seed();
        var stray = Path.Combine(_store.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stray);
        File.WriteAllText(Path.Combine(stray, "stray.txt"), "x");

        await _backup.ExportAsync(Zip());

        using var zip = ZipFile.OpenRead(Zip());
        Assert.DoesNotContain(zip.Entries, e => e.FullName.EndsWith("stray.txt"));
    }

    [Fact]
    public async Task Export_OverwritesAnExistingFile()
    {
        await Seed();
        File.WriteAllText(Zip(), "old content");
        await _backup.ExportAsync(Zip());
        using var zip = ZipFile.OpenRead(Zip());       // 有効な ZIP に置き換わっている
        Assert.Contains(zip.Entries, e => e.FullName == "todo.db");
    }

    [Fact]
    public async Task ReadInfo_ReturnsTheManifest()
    {
        await Seed();
        await _backup.ExportAsync(Zip());
        var info = _backup.ReadInfo(Zip());
        Assert.Equal(1, info.TaskCount);
        Assert.Equal("9.9.9", info.AppVersion);
    }

    // ───────── 復元 ─────────

    [Fact]
    public async Task Restore_BringsBackTheOriginalData_AndAttachments()
    {
        var (g, s, t, a) = await Seed();
        var original = File.ReadAllBytes(_svc.GetAttachmentFullPath(a));
        await _backup.ExportAsync(Zip());

        // バックアップ後にデータを壊す(削除・追加)
        await _svc.DeleteGroupAsync(g.Id);
        var g2 = await _svc.CreateGroupAsync("別のグループ");
        await _svc.CreateTaskAsync(g2.Sections.Single().Id, "後から作ったタスク");
        Assert.False(_store.Exists(a.StoredPath));

        var info = await _backup.RestoreAsync(Zip(), _auto);

        Assert.Equal(1, info.TaskCount);
        var groups = await _svc.GetGroupsAsync();
        Assert.Equal(new[] { "グループ" }, groups.Select(x => x.Name));
        var restored = (await _svc.GetTasksAsync(groups.Single().Sections.Single().Id)).Single();
        Assert.Equal("元のタスク", restored.Title);
        Assert.Equal(new[] { "タグ" }, restored.Tags.Select(x => x.Name));
        Assert.Equal(new[] { "サブタスク" }, restored.Subtasks.Select(x => x.Title));
        Assert.Equal(new DateTime(2026, 7, 1), restored.DueDate);

        var att = Assert.Single(restored.Attachments);
        Assert.Equal(original, File.ReadAllBytes(_svc.GetAttachmentFullPath(att)));
        Assert.True(att.IsImage);
    }

    [Fact]
    public async Task Restore_ReplacesAttachmentsThatWereAddedAfterTheBackup()
    {
        var (_, _, t, a) = await Seed();
        await _backup.ExportAsync(Zip());
        using var ms = new MemoryStream(new byte[] { 1, 2, 3 });
        var later = await _svc.AddAttachmentAsync(t.Id, ms, "後から.bin");

        await _backup.RestoreAsync(Zip(), _auto);

        Assert.False(_store.Exists(later.StoredPath));                 // バックアップに無い添付は消える
        Assert.True(_store.Exists(a.StoredPath));
        Assert.Equal(1, _store.EnumerateRelativePaths().Count());
    }

    [Fact]
    public async Task Restore_CreatesAnAutomaticBackupOfTheCurrentData_First()
    {
        await Seed("バックアップ時点");
        await _backup.ExportAsync(Zip());
        var g = await _svc.CreateGroupAsync("復元前に存在したデータ");

        await _backup.RestoreAsync(Zip(), _auto);

        var autoZip = Assert.Single(Directory.GetFiles(_auto, "auto-before-restore-*.zip"));
        // 自動バックアップには復元前のデータ(後から作ったグループ)が含まれる
        var verify = new BackupService(_dbFile, _store, () => _factory.CreateDbContext(), "9.9.9");
        var info = verify.ReadInfo(autoZip);
        Assert.True(info.TaskCount >= 1);
        Assert.DoesNotContain(await _svc.GetGroupsAsync(), x => x.Id == g.Id);     // 復元後には存在しない
    }

    [Fact]
    public async Task Restore_ThenTheAppKeepsWorking()
    {
        var (_, s, _, _) = await Seed();
        await _backup.ExportAsync(Zip());
        await _backup.RestoreAsync(Zip(), _auto);

        var groups = await _svc.GetGroupsAsync();
        var section = groups.Single().Sections.Single();
        var t = await _svc.CreateTaskAsync(section.Id, "復元後に追加");
        await _svc.CompleteTaskAsync(t.Id);
        Assert.Equal(2, (await _svc.GetTasksAsync(section.Id)).Count);
    }

    // ───────── 拒否されるバックアップ ─────────

    [Fact]
    public async Task Restore_RejectsFilesThatAreNotZip_AndLeavesDataUntouched()
    {
        await Seed();
        var bad = Zip("bad.zip");
        File.WriteAllText(bad, "this is not a zip");

        await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(bad, _auto));

        Assert.Single(await _svc.GetGroupsAsync());
        Assert.False(Directory.Exists(_auto) && Directory.GetFiles(_auto).Length > 0);   // 自動バックアップも作らない
    }

    [Fact]
    public async Task Restore_RejectsZipWithoutManifest()
    {
        await Seed();
        var path = Zip("nomanifest.zip");
        using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("todo.db");
            await using var s = e.Open();
            s.Write(new byte[] { 1, 2, 3 });
        }
        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(path, _auto));
        Assert.Contains("manifest", ex.Message);
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task Restore_RejectsZipSlipPaths()
    {
        await Seed();
        await _backup.ExportAsync(Zip("good.zip"));
        var evil = Zip("evil.zip");
        File.Copy(Zip("good.zip"), evil);
        using (var z = ZipFile.Open(evil, ZipArchiveMode.Update))
        {
            var e = z.CreateEntry("attachments/../../../escaped.txt");
            await using var s = e.Open();
            s.Write("x"u8);
        }

        await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(evil, _auto));

        Assert.False(File.Exists(Path.Combine(_root, "escaped.txt")));
        Assert.False(File.Exists(Path.Combine(Path.GetTempPath(), "escaped.txt")));
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task Restore_RejectsABackupMadeByANewerSchema()
    {
        await Seed();
        await _backup.ExportAsync(Zip("src.zip"));
        // 未来のマイグレーションが適用済みの DB を含むバックアップを作る
        var future = Zip("future.zip");
        var extractDir = Path.Combine(_root, "x");
        ZipFile.ExtractToDirectory(Zip("src.zip"), extractDir);
        using (var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(extractDir, "todo.db"), Pooling = false }.ToString()))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('99990101000000_FromTheFuture', '9.0.0')";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
        ZipFile.CreateFromDirectory(extractDir, future);

        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(future, _auto));
        Assert.Contains("新しい", ex.Message);
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task Restore_RejectsACorruptDatabase()
    {
        await Seed();
        await _backup.ExportAsync(Zip("src.zip"));
        var extractDir = Path.Combine(_root, "y");
        ZipFile.ExtractToDirectory(Zip("src.zip"), extractDir);
        File.WriteAllBytes(Path.Combine(extractDir, "todo.db"), new byte[200]);   // DB を壊す
        var broken = Zip("broken.zip");
        ZipFile.CreateFromDirectory(extractDir, broken);

        await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(broken, _auto));
        Assert.Single(await _svc.GetGroupsAsync());
    }

    [Fact]
    public async Task Restore_RejectsANewerFormatVersion()
    {
        await Seed();
        var path = Zip("newformat.zip");
        using (var z = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            var e = z.CreateEntry("manifest.json");
            await using var s = e.Open();
            var json = JsonSerializer.Serialize(new
            {
                Format = "ToDoBackup", FormatVersion = 99,
                Info = new { AppVersion = "99", CreatedUtc = DateTime.UtcNow, LastMigration = "x", TaskCount = 0, AttachmentCount = 0 },
            });
            s.Write(System.Text.Encoding.UTF8.GetBytes(json));
        }
        var ex = await Assert.ThrowsAsync<BackupException>(() => _backup.RestoreAsync(path, _auto));
        Assert.Contains("新しい形式", ex.Message);
    }

    [Fact]
    public async Task ReadInfo_RejectsMissingFile()
    {
        await Task.CompletedTask;
        Assert.Throws<BackupException>(() => _backup.ReadInfo(Zip("nope.zip")));
    }
}
