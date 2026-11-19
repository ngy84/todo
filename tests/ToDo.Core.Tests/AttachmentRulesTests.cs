using ToDo.Core;

namespace ToDo.Core.Tests;

public class AttachmentRulesTests
{
    private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0 };
    private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10 };
    private static readonly byte[] Gif = "GIF89a"u8.ToArray();
    private static readonly byte[] Bmp = "BM\0\0\0\0"u8.ToArray();
    private static readonly byte[] Webp = "RIFF\0\0\0\0WEBPVP8 "u8.ToArray();
    private static readonly byte[] Ico = { 0, 0, 1, 0, 1, 0 };
    private static readonly byte[] TiffLe = { (byte)'I', (byte)'I', 0x2A, 0 };
    private static readonly byte[] TiffBe = { (byte)'M', (byte)'M', 0, 0x2A };

    [Fact]
    public void Limits_MatchSpec()
    {
        Assert.Equal(100L * 1024 * 1024, AttachmentRules.MaxFileBytes);
        Assert.Equal(50, AttachmentRules.MaxPerTask);
    }

    [Theory]
    [InlineData("a.png")] [InlineData("a.JPG")] [InlineData("a.jpeg")] [InlineData("a.gif")] [InlineData("a.bmp")]
    [InlineData("a.webp")] [InlineData("a.ico")] [InlineData("a.tif")] [InlineData("a.TIFF")]
    public void ImageExtensions(string name) => Assert.True(AttachmentRules.HasImageExtension(name));

    [Theory]
    [InlineData("a.pdf")] [InlineData("a.txt")] [InlineData("noext")] [InlineData("a.png.zip")] [InlineData("")]
    public void NonImageExtensions(string name) => Assert.False(AttachmentRules.HasImageExtension(name));

    [Fact]
    public void LooksLikeImage_RecognizesAllSupportedSignatures()
    {
        foreach (var bytes in new[] { Png, Jpeg, Gif, Bmp, Webp, Ico, TiffLe, TiffBe })
            Assert.True(AttachmentRules.LooksLikeImage(bytes));
    }

    [Fact]
    public void LooksLikeImage_RejectsOthers()
    {
        Assert.False(AttachmentRules.LooksLikeImage("%PDF-1.7"u8));
        Assert.False(AttachmentRules.LooksLikeImage("hello world"u8));
        Assert.False(AttachmentRules.LooksLikeImage(ReadOnlySpan<byte>.Empty));
        Assert.False(AttachmentRules.LooksLikeImage("RIFF\0\0\0\0WAVEfmt "u8));   // WAV は WebP ではない
    }

    [Fact]
    public void IsImage_RequiresBothExtensionAndContent()
    {
        Assert.True(AttachmentRules.IsImage("photo.png", Png));
        Assert.False(AttachmentRules.IsImage("fake.png", "not an image"u8));    // 拡張子の偽装
        Assert.False(AttachmentRules.IsImage("photo.txt", Png));                // 画像でない拡張子
    }

    [Theory]
    [InlineData("a.exe")] [InlineData("A.BAT")] [InlineData("x.ps1")] [InlineData("x.msi")] [InlineData("x.lnk")] [InlineData("x.js")]
    public void Executables_AreDetected(string name) => Assert.True(AttachmentRules.IsExecutable(name));

    [Theory]
    [InlineData("a.pdf")] [InlineData("a.png")] [InlineData("readme")] [InlineData("a.txt")]
    public void NonExecutables(string name) => Assert.False(AttachmentRules.IsExecutable(name));

    [Theory]
    [InlineData("a.png", "image/png")]
    [InlineData("A.JPG", "image/jpeg")]
    [InlineData("doc.pdf", "application/pdf")]
    [InlineData("x.unknown", "application/octet-stream")]
    public void MimeTypes(string name, string expected) => Assert.Equal(expected, AttachmentRules.MimeType(name));

    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData(@"C:\dir\sub\report.pdf", "report.pdf")]
    [InlineData("/a/b/c.txt", "c.txt")]
    [InlineData("bad<>:name?.txt", "badname.txt")]
    [InlineData("", "ファイル")]
    [InlineData("   ", "ファイル")]
    [InlineData("...", "ファイル")]
    [InlineData(null, "ファイル")]
    public void SanitizeFileName(string? input, string expected) => Assert.Equal(expected, AttachmentRules.SanitizeFileName(input));

    [Fact]
    public void SanitizeFileName_KeepsTheExtensionWhenTruncating()
    {
        var n = AttachmentRules.SanitizeFileName(new string((char)0x3042, 300) + ".pdf");
        Assert.EndsWith(".pdf", n);
        Assert.Equal(AttachmentRules.MaxNameLength, n.Length);
    }

    [Fact]
    public void SanitizeFileName_TruncatesVeryLongNames() =>
        Assert.Equal(200, AttachmentRules.SanitizeFileName(new string('a', 500)).Length);

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1 MB")]
    [InlineData(104857600, "100 MB")]
    [InlineData(1073741824, "1 GB")]
    public void FormatSize(long bytes, string expected) => Assert.Equal(expected, AttachmentRules.FormatSize(bytes));
}
