using ToDo.Core;

namespace ToDo.Data;

/// <summary>
/// 添付ファイルの実体の保存先(アプリのデータフォルダ配下)。元ファイルは変更せず、コピーを保存する。
/// 保存名は <c>{taskId}/{attachmentId}{拡張子}</c>(元のファイル名は DB に保持)。DB には '/' 区切りの相対パスを持つ。
/// </summary>
public sealed class AttachmentStore
{
    public AttachmentStore(string root)
    {
        Root = Path.GetFullPath(root);
    }

    public string Root { get; }

    /// <summary>
    /// 保存先の相対パス(DB に保存する形式): <c>{taskId}/{attachmentId}/{ファイル名}</c>。
    /// 添付 ID のフォルダで一意にし、ファイル名はそのまま残す(既定のアプリで開いたときにタイトルとして分かるように)。
    /// Windows のパス長の上限を超えないよう、ファイル名の本体は 80 文字までに切り詰める。
    /// </summary>
    public static string RelativePath(Guid taskId, Guid attachmentId, string fileName)
    {
        var name = AttachmentRules.SanitizeFileName(fileName);
        var ext = Path.GetExtension(name);
        var stem = Path.GetFileNameWithoutExtension(name);
        if (ext.Length > 16) { ext = ""; stem = name; }
        if (stem.Length > 80) stem = stem[..80];
        stem = stem.TrimEnd(' ', '.');
        if (stem.Length == 0) stem = "ファイル";
        return $"{taskId:N}/{attachmentId:N}/{stem}{ext}";
    }

    public string FullPath(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>ストリームの内容を保存する(親フォルダは自動作成)。</summary>
    public async Task SaveAsync(string relativePath, Stream source)
    {
        var full = FullPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await using var dest = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await source.CopyToAsync(dest);
    }

    /// <summary>保存済みファイルの先頭のバイト列(画像判定用)。</summary>
    public byte[] ReadHeader(string relativePath, int count = 16)
    {
        using var s = new FileStream(FullPath(relativePath), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var buffer = new byte[count];
        var read = s.Read(buffer, 0, count);
        return buffer.AsSpan(0, read).ToArray();
    }

    public long Length(string relativePath) => new FileInfo(FullPath(relativePath)).Length;

    public bool Exists(string relativePath) => File.Exists(FullPath(relativePath));

    /// <summary>ファイルを削除する。他のプログラムが開いているなどで失敗しても例外にしない(後で孤児として整理される)。</summary>
    public bool TryDelete(string relativePath)
    {
        try
        {
            var full = FullPath(relativePath);
            if (File.Exists(full)) File.Delete(full);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>保存先にある全ファイルの相対パス('/' 区切り)。</summary>
    public IEnumerable<string> EnumerateRelativePaths()
    {
        if (!Directory.Exists(Root)) yield break;
        foreach (var file in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            yield return Path.GetRelativePath(Root, file).Replace(Path.DirectorySeparatorChar, '/');
    }

    /// <summary>空になったフォルダ(添付 ID・タスクのフォルダ)を、深い階層から順に削除する。</summary>
    public void RemoveEmptyFolders()
    {
        if (!Directory.Exists(Root)) return;
        foreach (var dir in Directory.EnumerateDirectories(Root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(d => d.Length).ToList())
        {
            try
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            }
            catch (IOException) { /* 次回に整理する */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
