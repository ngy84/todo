using System.Text;

namespace ToDo.Core;

/// <summary>CSV の 1 レコード(論理的な 1 行)。<see cref="Line"/> はファイル中で始まる行番号(1 始まり。見出し行が 1)。</summary>
public sealed record CsvRecord(int Line, IReadOnlyList<string> Fields);

/// <summary>
/// CSV の解析と書き出し(RFC 4180)。引用符(<c>"</c>)で囲んだセルの中のカンマ・改行・二重引用符(<c>""</c>)に対応する。
/// 改行は CRLF / LF / CR のどれでもよい。純粋関数(M10-4。D-024)。
/// </summary>
public static class Csv
{
    /// <summary>テキストをレコードの列に分解する。最後の改行の後ろの空レコードは作らない。引用符が閉じていないときは <see cref="FormatException"/>。</summary>
    public static List<CsvRecord> Parse(string text)
    {
        var records = new List<CsvRecord>();
        var fields = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var line = 1;
        var recordLine = 1;
        var started = false;     // 現在のレコードに、空でも 1 つ以上のセルがある(区切り・引用符・文字があった)
        var i = 0;

        void EndCell() { fields.Add(cell.ToString()); cell.Clear(); }
        void EndRecord()
        {
            EndCell();
            records.Add(new CsvRecord(recordLine, fields));
            fields = new List<string>();
            started = false;
        }
        void Begin() { if (!started) { recordLine = line; started = true; } }

        while (i < text.Length)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i += 2; continue; }
                    inQuotes = false;
                    i++;
                    continue;
                }
                if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') { cell.Append("\r\n"); line++; i += 2; continue; }
                if (c == '\n' || c == '\r') line++;
                cell.Append(c);
                i++;
                continue;
            }

            switch (c)
            {
                case '"':
                    // セルの先頭だけを引用符の開始とみなす(途中の引用符は文字として扱う)
                    Begin();
                    if (cell.Length == 0) inQuotes = true;
                    else cell.Append(c);
                    i++;
                    break;
                case ',':
                    Begin();
                    EndCell();
                    i++;
                    break;
                case '\r':
                case '\n':
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    i++;
                    if (started) EndRecord();
                    line++;
                    break;
                default:
                    Begin();
                    cell.Append(c);
                    i++;
                    break;
            }
        }

        if (inQuotes) throw new FormatException($"引用符(\")が閉じていません(行 {recordLine} から)。");
        if (started) EndRecord();
        return records;
    }

    /// <summary>セルを CSV 用に整える(カンマ・引用符・改行を含むときは引用符で囲む)。</summary>
    public static string Escape(string? value)
    {
        value ??= "";
        if (value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>レコードの列を CSV のテキストにする(行は CRLF 区切り、最後も CRLF)。</summary>
    public static string Write(IEnumerable<IEnumerable<string?>> rows)
    {
        var sb = new StringBuilder();
        foreach (var row in rows)
            sb.Append(string.Join(",", row.Select(Escape))).Append("\r\n");
        return sb.ToString();
    }

    /// <summary>
    /// ファイルの内容を文字列にする。BOM つき UTF-8 / UTF-16、BOM なし UTF-8 を認識し、UTF-8 として不正なら Shift_JIS(Excel の日本語 CSV)とみなす。
    /// </summary>
    public static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2);
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes); }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(932).GetString(bytes);
        }
    }
}
