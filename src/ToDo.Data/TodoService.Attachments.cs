using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

// v0.6.0: 添付ファイル
public partial class TodoService
{
    public async Task<List<Attachment>> GetAttachmentsAsync(Guid taskId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await db.Attachments.AsNoTracking().Where(a => a.TaskId == taskId).OrderBy(a => a.CreatedAt).ToListAsync();
    }

    /// <summary>保存済みの添付ファイルの絶対パス。</summary>
    public string GetAttachmentFullPath(Attachment a) =>
        (Attachments ?? throw new TodoRuleException("添付ファイルの保存先が設定されていません。")).FullPath(a.StoredPath);

    /// <summary>ファイルを添付する(コピーを保存し、元のファイルは変更しない)。</summary>
    public async Task<Attachment> AddAttachmentAsync(Guid taskId, string sourcePath)
    {
        if (Directory.Exists(sourcePath)) throw new TodoRuleException("フォルダは添付できません。ファイルを選択してください。");
        if (!File.Exists(sourcePath)) throw new TodoRuleException($"ファイルが見つかりません: {Path.GetFileName(sourcePath)}");

        // 他のアプリが開いているファイルでも読めるよう、共有を許可して開く
        await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
        return await AddAttachmentAsync(taskId, source, Path.GetFileName(sourcePath));
    }

    /// <summary>ストリームの内容を添付する(クリップボードの画像など)。</summary>
    public async Task<Attachment> AddAttachmentAsync(Guid taskId, Stream source, string fileName)
    {
        var store = Attachments ?? throw new TodoRuleException("添付ファイルの保存先が設定されていません。");
        var name = AttachmentRules.SanitizeFileName(fileName);
        var sizeMessage = $"「{name}」は大きすぎます(1 ファイル {AttachmentRules.FormatSize(AttachmentRules.MaxFileBytes)} まで)。";
        if (source.CanSeek && source.Length > AttachmentRules.MaxFileBytes) throw new TodoRuleException(sizeMessage);

        await using var db = await _factory.CreateDbContextAsync();
        var task = await db.Tasks.FindAsync(taskId) ?? throw NotFound("タスク");
        if (await db.Attachments.CountAsync(a => a.TaskId == taskId) >= AttachmentRules.MaxPerTask)
            throw new TodoRuleException($"1 つのタスクに添付できるのは {AttachmentRules.MaxPerTask} ファイルまでです。");

        var id = Guid.NewGuid();
        var rel = AttachmentStore.RelativePath(taskId, id, name);
        await store.SaveAsync(rel, source);
        try
        {
            var size = store.Length(rel);
            if (size > AttachmentRules.MaxFileBytes) throw new TodoRuleException(sizeMessage);

            var attachment = new Attachment
            {
                Id = id, TaskId = taskId, FileName = name, StoredPath = rel,
                MimeType = AttachmentRules.MimeType(name), Size = size,
                IsImage = AttachmentRules.IsImage(name, store.ReadHeader(rel)),
                CreatedAt = _now(),
            };
            db.Attachments.Add(attachment);
            task.UpdatedAt = _now();
            await db.SaveChangesAsync();
            return attachment;
        }
        catch
        {
            store.TryDelete(rel);   // DB に登録できなかったファイルを残さない
            throw;
        }
    }

    /// <summary>添付を削除する(ファイルも削除)。</summary>
    public async Task RemoveAttachmentAsync(Guid attachmentId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var a = await db.Attachments.FindAsync(attachmentId) ?? throw NotFound("添付ファイル");
        var rel = a.StoredPath;
        db.Attachments.Remove(a);
        await Touch(db, a.TaskId);
        await db.SaveChangesAsync();

        if (Attachments is { } store)
        {
            // 繰り返しの他の回が同じファイルを共有しているときは、実体を残す
            if (!await db.Attachments.AnyAsync(x => x.StoredPath == rel))
                store.TryDelete(rel);
            store.RemoveEmptyFolders();
        }
    }

    /// <summary>
    /// DB に登録されていない添付ファイル(タスク・セクション・グループの削除で残ったもの、
    /// 失敗した追加の残骸)を削除する。削除系の操作の後と起動時に呼ぶ。
    /// </summary>
    public async Task PurgeOrphanAttachmentsAsync()
    {
        if (Attachments is not { } store) return;
        await using var db = await _factory.CreateDbContextAsync();
        var known = (await db.Attachments.AsNoTracking().Select(a => a.StoredPath).ToListAsync())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var rel in store.EnumerateRelativePaths().ToList())
            if (!known.Contains(rel)) store.TryDelete(rel);
        store.RemoveEmptyFolders();
    }
}
