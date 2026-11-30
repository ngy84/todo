using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.6.0: 添付ファイル。</summary>
public sealed class TodoServiceAttachmentTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    /// <summary>実データを持たずに巨大なサイズだけを報告するストリーム(上限チェックの検証用)。</summary>
    private sealed class HugeStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => AttachmentRules.MaxFileBytes + 1;
        public override long Position { get; set; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    private static readonly byte[] PngBytes = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8 };

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly string _tmp = Path.Combine(Path.GetTempPath(), "todo-att-" + Guid.NewGuid().ToString("N"));
    private readonly string _src;
    private readonly AttachmentStore _store;
    private readonly Factory _factory;
    private readonly TodoService _svc;

    public TodoServiceAttachmentTests()
    {
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _src = Path.Combine(_tmp, "src");
        Directory.CreateDirectory(_src);
        _store = new AttachmentStore(Path.Combine(_tmp, "store"));
        _svc = new TodoService(_factory, attachments: _store);
    }

    public void Dispose()
    {
        _conn.Dispose();
        try { Directory.Delete(_tmp, recursive: true); } catch (IOException) { }
    }

    private string Src(string name, byte[]? content = null)
    {
        var p = Path.Combine(_src, name);
        File.WriteAllBytes(p, content ?? "hello"u8.ToArray());
        return p;
    }

    private async Task<(Group g, Section s, TaskItem t)> NewTask()
    {
        var g = await _svc.CreateGroupAsync("G");
        var s = g.Sections.Single();
        return (g, s, await _svc.CreateTaskAsync(s.Id, "t"));
    }

    private int StoredFileCount() => _store.EnumerateRelativePaths().Count();

    // ───────── 追加 ─────────

    [Fact]
    public async Task AddFromFile_CopiesFile_AndLeavesTheOriginalUntouched()
    {
        var (_, _, t) = await NewTask();
        var path = Src("memo.txt", "内容"u8.ToArray());
        var before = File.ReadAllBytes(path);

        var a = await _svc.AddAttachmentAsync(t.Id, path);

        Assert.True(File.Exists(path));                                      // 元は残る
        Assert.Equal(before, File.ReadAllBytes(path));                        // 変更されない
        Assert.True(_store.Exists(a.StoredPath));
        Assert.Equal(before, File.ReadAllBytes(_svc.GetAttachmentFullPath(a)));   // 同じ内容のコピー
        Assert.NotEqual(path, _svc.GetAttachmentFullPath(a));
        Assert.Equal("memo.txt", a.FileName);
        Assert.Equal(before.Length, a.Size);
        Assert.Equal("text/plain", a.MimeType);
        Assert.False(a.IsImage);
        Assert.StartsWith(t.Id.ToString("N") + "/", a.StoredPath);
        Assert.EndsWith(".txt", a.StoredPath);
    }

    [Fact]
    public async Task AnyKindOfFile_CanBeAttached()
    {
        var (_, _, t) = await NewTask();
        foreach (var name in new[] { "a.pdf", "b.docx", "c.zip", "d.exe", "noext" })
            await _svc.AddAttachmentAsync(t.Id, Src(name));
        Assert.Equal(5, (await _svc.GetAttachmentsAsync(t.Id)).Count);
    }

    [Fact]
    public async Task Image_IsDetected_ByExtensionAndContent()
    {
        var (_, _, t) = await NewTask();
        var real = await _svc.AddAttachmentAsync(t.Id, Src("photo.png", PngBytes));
        var fake = await _svc.AddAttachmentAsync(t.Id, Src("fake.png", "plain text"u8.ToArray()));   // 拡張子の偽装
        var other = await _svc.AddAttachmentAsync(t.Id, Src("data.bin", PngBytes));                   // 画像でない拡張子

        Assert.True(real.IsImage);
        Assert.False(fake.IsImage);
        Assert.False(other.IsImage);
    }

    [Fact]
    public async Task AddFromStream_Works_ForClipboardLikeImages()
    {
        var (_, _, t) = await NewTask();
        using var ms = new MemoryStream(PngBytes);
        var a = await _svc.AddAttachmentAsync(t.Id, ms, "貼り付け画像.png");
        Assert.True(a.IsImage);
        Assert.Equal(PngBytes.Length, a.Size);
        Assert.Equal(PngBytes, File.ReadAllBytes(_svc.GetAttachmentFullPath(a)));
    }

    [Fact]
    public async Task FileName_IsSanitized_AndStoredNameDoesNotDependOnIt()
    {
        var (_, _, t) = await NewTask();
        using var ms = new MemoryStream(new byte[] { 1 });
        var a = await _svc.AddAttachmentAsync(t.Id, ms, "..\\..\\evil<>.txt");
        Assert.Equal("evil.txt", a.FileName);
        Assert.StartsWith(t.Id.ToString("N") + "/", a.StoredPath);          // 保存先の外へ出ない
        Assert.True(File.Exists(_svc.GetAttachmentFullPath(a)));
        Assert.StartsWith(_store.Root, Path.GetFullPath(_svc.GetAttachmentFullPath(a)));
    }

    [Fact]
    public async Task SameFileName_CanBeAttachedTwice_WithDistinctStoredFiles()
    {
        var (_, _, t) = await NewTask();
        var p = Src("same.txt");
        var a = await _svc.AddAttachmentAsync(t.Id, p);
        var b = await _svc.AddAttachmentAsync(t.Id, p);
        Assert.NotEqual(a.StoredPath, b.StoredPath);
        Assert.Equal(2, StoredFileCount());
    }

    // ───────── 制限・エラー ─────────

    [Fact]
    public async Task TooLarge_IsRejected_BeforeAnythingIsStored()
    {
        var (_, _, t) = await NewTask();
        var ex = await Assert.ThrowsAsync<TodoRuleException>(() => _svc.AddAttachmentAsync(t.Id, new HugeStream(), "big.bin"));
        Assert.Contains("大きすぎます", ex.Message);
        Assert.Equal(0, StoredFileCount());
        Assert.Empty(await _svc.GetAttachmentsAsync(t.Id));
    }

    [Fact]
    public async Task PerTaskLimit_RejectsThe51stFile()
    {
        var (_, _, t) = await NewTask();
        var p = Src("x.txt", new byte[] { 1 });
        for (var i = 0; i < AttachmentRules.MaxPerTask; i++) await _svc.AddAttachmentAsync(t.Id, p);

        var ex = await Assert.ThrowsAsync<TodoRuleException>(() => _svc.AddAttachmentAsync(t.Id, p));
        Assert.Contains("50", ex.Message);
        Assert.Equal(AttachmentRules.MaxPerTask, (await _svc.GetAttachmentsAsync(t.Id)).Count);
        Assert.Equal(AttachmentRules.MaxPerTask, StoredFileCount());
    }

    [Fact]
    public async Task Limit_IsPerTask()
    {
        var (_, s, t1) = await NewTask();
        var t2 = await _svc.CreateTaskAsync(s.Id, "t2");
        var p = Src("x.txt", new byte[] { 1 });
        for (var i = 0; i < AttachmentRules.MaxPerTask; i++) await _svc.AddAttachmentAsync(t1.Id, p);
        await _svc.AddAttachmentAsync(t2.Id, p);   // 別のタスクには追加できる
    }

    [Fact]
    public async Task MissingFile_And_Folder_AreRejected()
    {
        var (_, _, t) = await NewTask();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.AddAttachmentAsync(t.Id, Path.Combine(_src, "nope.txt")));
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.AddAttachmentAsync(t.Id, _src));
        Assert.Equal(0, StoredFileCount());
    }

    [Fact]
    public async Task UnknownTask_IsRejected_AndLeavesNoFile()
    {
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.AddAttachmentAsync(Guid.NewGuid(), Src("a.txt")));
        Assert.Equal(0, StoredFileCount());
    }

    [Fact]
    public async Task WithoutStore_AttachmentsAreUnavailable()
    {
        var svc = new TodoService(_factory);
        var g = await svc.CreateGroupAsync("G2");
        var t = await svc.CreateTaskAsync(g.Sections.Single().Id, "t");
        await Assert.ThrowsAsync<TodoRuleException>(() => svc.AddAttachmentAsync(t.Id, Src("a.txt")));
    }

    // ───────── 削除・整理 ─────────

    [Fact]
    public async Task Remove_DeletesRowAndFile_AndTheEmptyFolder()
    {
        var (_, _, t) = await NewTask();
        var a = await _svc.AddAttachmentAsync(t.Id, Src("a.txt"));
        await _svc.RemoveAttachmentAsync(a.Id);

        Assert.Empty(await _svc.GetAttachmentsAsync(t.Id));
        Assert.False(_store.Exists(a.StoredPath));
        Assert.False(Directory.Exists(Path.Combine(_store.Root, t.Id.ToString("N"))));
    }

    [Fact]
    public async Task DeleteTask_RemovesItsFiles_ButKeepsOthers()
    {
        var (_, s, t1) = await NewTask();
        var t2 = await _svc.CreateTaskAsync(s.Id, "t2");
        var a1 = await _svc.AddAttachmentAsync(t1.Id, Src("1.txt"));
        var a2 = await _svc.AddAttachmentAsync(t2.Id, Src("2.txt"));

        await _svc.DeleteTaskAsync(t1.Id);

        Assert.False(_store.Exists(a1.StoredPath));
        Assert.True(_store.Exists(a2.StoredPath));
        await using var db = _factory.CreateDbContext();
        Assert.Equal(new[] { a2.Id }, db.Attachments.Select(x => x.Id).ToArray());
    }

    [Fact]
    public async Task DeleteSection_And_DeleteGroup_RemoveTheFilesOfTheirTasks()
    {
        var (g, s1, t1) = await NewTask();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        var t2 = await _svc.CreateTaskAsync(s2.Id, "t2");
        await _svc.AddAttachmentAsync(t1.Id, Src("1.txt"));
        await _svc.AddAttachmentAsync(t2.Id, Src("2.txt"));
        Assert.Equal(2, StoredFileCount());

        await _svc.DeleteSectionAsync(s2.Id);
        Assert.Equal(1, StoredFileCount());

        await _svc.DeleteGroupAsync(g.Id);
        Assert.Equal(0, StoredFileCount());
    }

    [Fact]
    public async Task PurgeOrphans_RemovesStrayFiles_KeepsRegisteredOnes()
    {
        var (_, _, t) = await NewTask();
        var a = await _svc.AddAttachmentAsync(t.Id, Src("a.txt"));
        var strayDir = Path.Combine(_store.Root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(strayDir);
        File.WriteAllText(Path.Combine(strayDir, "stray.bin"), "x");

        await _svc.PurgeOrphanAttachmentsAsync();

        Assert.True(_store.Exists(a.StoredPath));
        Assert.Equal(1, StoredFileCount());
        Assert.False(Directory.Exists(strayDir));
    }

    [Fact]
    public void RelativePath_UsesTaskAndAttachmentFolders_AndKeepsTheFileName()
    {
        var t = Guid.NewGuid();
        var a = Guid.NewGuid();
        Assert.Equal($"{t:N}/{a:N}/見積書.pdf", AttachmentStore.RelativePath(t, a, "見積書.pdf"));
    }

    [Fact]
    public void RelativePath_TruncatesLongNames_KeepingTheExtension()
    {
        var rel = AttachmentStore.RelativePath(Guid.NewGuid(), Guid.NewGuid(), new string('あ', 300) + ".pdf");
        var name = rel.Split('/').Last();
        Assert.EndsWith(".pdf", name);
        Assert.Equal(80 + ".pdf".Length, name.Length);
    }

    [Fact]
    public void RelativePath_NeverEndsWithADotOrSpace_AndNeverEmpty()
    {
        Assert.EndsWith("/ファイル.txt", AttachmentStore.RelativePath(Guid.NewGuid(), Guid.NewGuid(), " .txt"));
        Assert.EndsWith("/ファイル", AttachmentStore.RelativePath(Guid.NewGuid(), Guid.NewGuid(), "..."));
    }

    // ───────── 他の機能との関係 ─────────

    [Fact]
    public async Task MoveTask_KeepsAttachments()
    {
        var (g, s1, t) = await NewTask();
        var s2 = await _svc.CreateSectionAsync(g.Id, "S2");
        var a = await _svc.AddAttachmentAsync(t.Id, Src("a.txt"));
        await _svc.MoveTaskAsync(t.Id, s2.Id, 0);
        Assert.Equal(new[] { a.Id }, (await _svc.GetAttachmentsAsync(t.Id)).Select(x => x.Id));
        Assert.True(_store.Exists(a.StoredPath));
    }

    [Fact]
    public async Task GetTask_IncludesAttachments_InCreationOrder()
    {
        var (_, _, t) = await NewTask();
        await _svc.AddAttachmentAsync(t.Id, Src("first.txt"));
        await Task.Delay(5);
        await _svc.AddAttachmentAsync(t.Id, Src("second.png", PngBytes));
        var loaded = (await _svc.GetTaskAsync(t.Id))!;
        Assert.Equal(2, loaded.Attachments.Count);
        Assert.Contains(loaded.Attachments, x => x.IsImage);
    }

    [Fact]
    public async Task Search_MatchesAttachmentFileNames()
    {
        var (_, s, t) = await NewTask();
        var other = await _svc.CreateTaskAsync(s.Id, "other");
        await _svc.AddAttachmentAsync(t.Id, Src("見積書_final.pdf"));
        var r = await _svc.QueryTasksAsync(new TaskFilter { Keyword = "見積書" });
        Assert.Equal(t.Id, Assert.Single(r).Id);
        Assert.Empty(await _svc.QueryTasksAsync(new TaskFilter { Keyword = "存在しない名前" }));
    }

    [Fact]
    public async Task RecurringSuccessor_SharesAttachmentFile_UntilLastReferenceIsGone()
    {
        var (_, _, t) = await NewTask();
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 6, 15), false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });
        var a = await _svc.AddAttachmentAsync(t.Id, Src("a.txt"));

        await _svc.CompleteTaskAsync(t.Id);

        var all = await _svc.QueryTasksAsync(new TaskFilter());
        Assert.Equal(2, all.Count);
        Assert.Single(all.Single(x => x.Id == t.Id).Attachments);
        var next = all.Single(x => x.Id != t.Id);
        var copy = Assert.Single(next.Attachments);
        Assert.Equal("a.txt", copy.FileName);
        Assert.NotEqual(a.Id, copy.Id);
        Assert.Equal(a.StoredPath, copy.StoredPath);   // 実体は共有(容量を増やさない)

        // 片方の添付を外してもファイルは残り、最後の参照が無くなったら削除される
        await _svc.RemoveAttachmentAsync(a.Id);
        Assert.True(_store.Exists(copy.StoredPath));
        await _svc.RemoveAttachmentAsync(copy.Id);
        Assert.False(_store.Exists(copy.StoredPath));
    }

    [Fact]
    public async Task RecurringSuccessor_DeletingOriginalTask_KeepsSharedFile()
    {
        var (_, _, t) = await NewTask();
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 6, 15), false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });
        var a = await _svc.AddAttachmentAsync(t.Id, Src("a.txt"));
        await _svc.CompleteTaskAsync(t.Id);

        await _svc.DeleteTaskAsync(t.Id);
        Assert.True(_store.Exists(a.StoredPath));

        var next = Assert.Single(await _svc.QueryTasksAsync(new TaskFilter()));
        await _svc.DeleteTaskAsync(next.Id);
        Assert.False(_store.Exists(a.StoredPath));
    }
}
