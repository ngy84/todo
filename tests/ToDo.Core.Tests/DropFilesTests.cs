using System.Text;
using ToDo.Core;

namespace ToDo.Core.Tests;

public class DropFilesTests
{
    /// <summary>DROPFILES 形式のデータを組み立てる(ワイド文字)。</summary>
    private static byte[] Build(IEnumerable<string> paths, bool wide = true, int offset = 20, bool terminate = true, byte[]? trailing = null)
    {
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write(offset);          // pFiles
        w.Write(0); w.Write(0);   // pt
        w.Write(0);               // fNC
        w.Write(wide ? 1 : 0);    // fWide
        while (ms.Length < offset) ms.WriteByte(0);
        foreach (var p in paths)
        {
            w.Write(Encoding.Unicode.GetBytes(p));
            w.Write((ushort)0);
        }
        if (terminate) w.Write((ushort)0);
        if (trailing != null) w.Write(trailing);
        return ms.ToArray();
    }

    [Fact]
    public void ParsesAllPaths_InOrder()
    {
        var paths = new[] { @"C:\a\one.txt", @"C:\a\二つ目.pdf", @"D:\b\three.png" };
        Assert.Equal(paths, DropFiles.ParsePaths(Build(paths)));
    }

    [Fact]
    public void ParsesManyMoreThan16Files()
    {
        // WinRT の StorageItems は 16 件で切れるが、生の FileDrop からは全件取れる
        var paths = Enumerable.Range(1, 120).Select(i => $@"C:\files\f{i:000}.txt").ToList();
        var parsed = DropFiles.ParsePaths(Build(paths));
        Assert.Equal(120, parsed.Count);
        Assert.Equal(paths, parsed);
    }

    [Fact]
    public void StopsAtTheDoubleNull_IgnoringTrailingData()
    {
        var data = Build(new[] { @"C:\x.txt" }, trailing: Encoding.Unicode.GetBytes(@"C:\ignored.txt"));
        Assert.Equal(new[] { @"C:\x.txt" }, DropFiles.ParsePaths(data));
    }

    [Fact]
    public void SinglePath() =>
        Assert.Equal(new[] { @"C:\only.txt" }, DropFiles.ParsePaths(Build(new[] { @"C:\only.txt" })));

    [Fact]
    public void RespectsTheStartOffset()
    {
        // pFiles がヘッダーより後ろ(余白あり)を指す場合
        Assert.Equal(new[] { @"C:\y.txt" }, DropFiles.ParsePaths(Build(new[] { @"C:\y.txt" }, offset: 32)));
    }

    [Fact]
    public void MissingFinalTerminator_StillReturnsCompleteEntries()
    {
        // 終端の NUL が無くても、NUL で終わっているパスまでは取れる
        Assert.Equal(new[] { @"C:\z.txt" }, DropFiles.ParsePaths(Build(new[] { @"C:\z.txt" }, terminate: false)));
    }

    [Fact]
    public void NonWideFormat_IsNotSupported_ReturnsEmpty() =>
        Assert.Empty(DropFiles.ParsePaths(Build(new[] { @"C:\x.txt" }, wide: false)));

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(19)]
    public void TooShortData_ReturnsEmpty(int length) =>
        Assert.Empty(DropFiles.ParsePaths(new byte[length]));

    [Fact]
    public void OffsetBeyondData_ReturnsEmpty()
    {
        var data = Build(new[] { @"C:\x.txt" });
        BitConverter.GetBytes(9999).CopyTo(data, 0);
        Assert.Empty(DropFiles.ParsePaths(data));
    }

    [Fact]
    public void OffsetInsideHeader_ReturnsEmpty()
    {
        var data = Build(new[] { @"C:\x.txt" });
        BitConverter.GetBytes(4).CopyTo(data, 0);
        Assert.Empty(DropFiles.ParsePaths(data));
    }

    [Fact]
    public void EmptyList_ReturnsEmpty() =>
        Assert.Empty(DropFiles.ParsePaths(Build(Array.Empty<string>())));

    [Fact]
    public void OddTrailingByte_DoesNotThrow()
    {
        var data = Build(new[] { @"C:\x.txt" }).Concat(new byte[] { 0x41 }).ToArray();
        Assert.Equal(new[] { @"C:\x.txt" }, DropFiles.ParsePaths(data));
    }
}
