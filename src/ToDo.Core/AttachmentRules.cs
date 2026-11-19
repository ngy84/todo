using System.Text;

namespace ToDo.Core;

/// <summary>添付ファイルの判定・整形(純粋関数)。</summary>
public static class AttachmentRules
{
    /// <summary>1 ファイルの上限(100MB)。</summary>
    public const long MaxFileBytes = 100L * 1024 * 1024;

    /// <summary>1 タスクあたりの上限(50 ファイル)。</summary>
    public const int MaxPerTask = 50;

    /// <summary>表示用ファイル名の最大長。</summary>
    public const int MaxNameLength = 200;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff",
    };

    // 開くと実行・解釈されうる形式。添付はできるが、開く前に警告する
    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".com", ".scr", ".msi", ".bat", ".cmd", ".ps1", ".psm1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".hta", ".cpl", ".reg", ".jar", ".lnk", ".url", ".appx", ".msix", ".dll",
    };

    private static readonly Dictionary<string, string> Mime = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = "image/png", [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif",
        [".bmp"] = "image/bmp", [".webp"] = "image/webp", [".ico"] = "image/x-icon", [".tif"] = "image/tiff", [".tiff"] = "image/tiff",
        [".pdf"] = "application/pdf", [".txt"] = "text/plain", [".csv"] = "text/csv", [".json"] = "application/json",
        [".zip"] = "application/zip", [".doc"] = "application/msword", [".xls"] = "application/vnd.ms-excel",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
    };

    public static bool HasImageExtension(string fileName) => ImageExtensions.Contains(Path.GetExtension(fileName));

    public static bool IsExecutable(string fileName) => ExecutableExtensions.Contains(Path.GetExtension(fileName));

    public static string MimeType(string fileName) =>
        Mime.TryGetValue(Path.GetExtension(fileName), out var m) ? m : "application/octet-stream";

    /// <summary>先頭のバイト列が画像形式(PNG / JPEG / GIF / BMP / WebP / ICO / TIFF)か。</summary>
    public static bool LooksLikeImage(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47) return true;     // PNG
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return true;                      // JPEG
        if (h.Length >= 4 && h[0] == 'G' && h[1] == 'I' && h[2] == 'F' && h[3] == '8') return true;          // GIF
        if (h.Length >= 2 && h[0] == 'B' && h[1] == 'M') return true;                                        // BMP
        if (h.Length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
            && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return true;                      // WebP
        if (h.Length >= 4 && h[0] == 0 && h[1] == 0 && h[2] == 1 && h[3] == 0) return true;                  // ICO
        if (h.Length >= 4 && ((h[0] == 'I' && h[1] == 'I' && h[2] == 0x2A && h[3] == 0)
            || (h[0] == 'M' && h[1] == 'M' && h[2] == 0 && h[3] == 0x2A))) return true;                     // TIFF
        return false;
    }

    /// <summary>画像として扱うか。拡張子が画像で、かつ内容も画像形式のときのみ(拡張子の偽装は通常ファイル扱い)。</summary>
    public static bool IsImage(string fileName, ReadOnlySpan<byte> header) =>
        HasImageExtension(fileName) && LooksLikeImage(header);

    /// <summary>表示用のファイル名を整える(パス区切り・使用できない文字を除く)。空なら「ファイル」。</summary>
    public static string SanitizeFileName(string? name)
    {
        var n = Path.GetFileName((name ?? "").Replace('\\', '/'));
        var sb = new StringBuilder();
        var invalid = Path.GetInvalidFileNameChars();
        foreach (var c in n) if (!invalid.Contains(c) && !char.IsControl(c)) sb.Append(c);
        var result = sb.ToString().Trim().TrimEnd('.');
        if (result.Length == 0) return "ファイル";
        if (result.Length <= MaxNameLength) return result;

        // 長すぎる場合は本体だけを切り詰め、拡張子は残す(画像判定・関連付けに必要)
        var ext = Path.GetExtension(result);
        if (ext.Length > 16) ext = "";
        return result[..(MaxNameLength - ext.Length)].TrimEnd(' ', '.') + ext;
    }

    /// <summary>サイズの表示(例: 1.5 MB)。</summary>
    public static string FormatSize(long bytes)
    {
        if (bytes < 1024) return $"{bytes} B";
        double v = bytes;
        string[] units = { "KB", "MB", "GB" };
        var i = -1;
        do { v /= 1024; i++; } while (v >= 1024 && i < units.Length - 1);
        return $"{v:0.#} {units[i]}";
    }
}
