using System.Globalization;

namespace ToDo.Core;

/// <summary>CSV 1 行ぶんのタスク(取り込み・書き出しで共通)。メモは <c>Memo</c>、サブタスクはタイトルのみ。</summary>
public sealed record CsvTask(
    string Title, string Section, string Status,
    DateTime? Due, bool DueHasTime, DateTime? Notify,
    IReadOnlyList<string> Tags, bool Flag, bool Today, string Memo, IReadOnlyList<string> Subtasks,
    DateTime? Start = null);

public sealed record CsvImportRow(int Line, CsvTask Task);
public sealed record CsvImportError(int Line, string Message);

/// <summary>取り込みのプレビュー。エラーの行はスキップする。<see cref="FatalError"/> があるときは何も取り込めない。</summary>
public sealed record CsvImportPreview(
    IReadOnlyList<CsvImportRow> Rows, IReadOnlyList<CsvImportError> Errors, int OmittedRows, string? FatalError)
{
    public bool CanImport => FatalError == null && Rows.Count > 0;
}

/// <summary>
/// タスクの CSV の書式(M10-4。D-024)。1 行目は見出しで、列は見出し名で対応づける(並びは自由、未知の列は無視)。
/// 列: タイトル(必須)/ セクション / ステータス / 開始日 / 期限 / 通知 / タグ(<c>;</c> 区切り)/ フラグ / 今日のタスク / メモ / サブタスク(<c>|</c> 区切り)。
/// 日付は <c>yyyy-MM-dd</c> / <c>yyyy/M/d</c>(時刻つきも)。純粋関数。
/// </summary>
public static class TaskCsv
{
    public const int MaxRows = 1000;

    public static readonly string[] Header =
        { "タイトル", "セクション", "ステータス", "開始日", "期限", "通知", "タグ", "フラグ", "今日のタスク", "メモ", "サブタスク" };

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["タイトル"] = "タイトル", ["title"] = "タイトル", ["名前"] = "タイトル",
        ["セクション"] = "セクション", ["section"] = "セクション",
        ["ステータス"] = "ステータス", ["status"] = "ステータス", ["状態"] = "ステータス",
        ["開始日"] = "開始日", ["start"] = "開始日", ["開始"] = "開始日",
        ["期限"] = "期限", ["due"] = "期限", ["期日"] = "期限",
        ["通知"] = "通知", ["notify"] = "通知", ["通知日時"] = "通知",
        ["タグ"] = "タグ", ["tags"] = "タグ", ["tag"] = "タグ",
        ["フラグ"] = "フラグ", ["flag"] = "フラグ",
        ["今日のタスク"] = "今日のタスク", ["today"] = "今日のタスク", ["今日"] = "今日のタスク",
        ["メモ"] = "メモ", ["memo"] = "メモ", ["note"] = "メモ", ["説明"] = "メモ",
        ["サブタスク"] = "サブタスク", ["subtasks"] = "サブタスク", ["subtask"] = "サブタスク",
    };

    private static readonly string[] DateFormats =
    {
        "yyyy-MM-dd", "yyyy-M-d", "yyyy/M/d", "yyyy/MM/dd",
    };
    private static readonly string[] DateTimeFormats =
    {
        "yyyy-MM-dd HH:mm", "yyyy-MM-dd H:mm", "yyyy-M-d H:mm", "yyyy/M/d H:mm", "yyyy/MM/dd HH:mm", "yyyy-MM-ddTHH:mm",
        "yyyy-MM-dd HH:mm:ss", "yyyy/M/d H:mm:ss",
    };

    private static readonly HashSet<string> Truthy = new(StringComparer.OrdinalIgnoreCase)
        { "1", "true", "yes", "y", "t", "x", "はい", "○", "〇", "✓", "✔", "⚑", "あり", "済" };

    /// <summary>テンプレート(見出し行 + 例 2 行)。</summary>
    public static string Template()
    {
        var rows = new List<IEnumerable<string?>>
        {
            Header,
            new[] { "レポートを書く", "仕事", "進行中", "2026-11-25", "2026-12-01 17:00", "2026-12-01 09:00", "重要;報告", "1", "1", "第 1 章まで", "構成を決める|下書き|見直し" },
            new[] { "牛乳を買う", "", "", "", "", "", "", "", "", "", "" },
        };
        return Csv.Write(rows);
    }

    /// <summary>タスクを CSV にする(見出し付き。取り込みと同じ書式で往復できる)。</summary>
    public static string Write(IEnumerable<CsvTask> tasks)
    {
        var rows = new List<IEnumerable<string?>> { Header };
        foreach (var t in tasks)
            rows.Add(new[]
            {
                Guard(t.Title), Guard(t.Section), Guard(t.Status),
                FormatDate(t.Start, false), FormatDate(t.Due, t.DueHasTime), FormatDate(t.Notify, true),
                string.Join(";", t.Tags.Select(Guard)), t.Flag ? "1" : "", t.Today ? "1" : "",
                Guard(t.Memo), string.Join("|", t.Subtasks.Select(Guard)),
            });
        return Csv.Write(rows);
    }

    private static string FormatDate(DateTime? d, bool hasTime) =>
        d is not { } v ? "" : hasTime ? v.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// 表計算ソフトで開いたとき、先頭の <c>= + @</c> が数式として実行されないよう、先頭に <c>'</c> を付ける(取り込み時に取り除く)。
    /// </summary>
    internal static string Guard(string? s)
    {
        s ??= "";
        return s.Length > 0 && (s[0] is '=' or '+' or '@' or '\t' or '\r') ? "'" + s : s;
    }

    internal static string Unguard(string s) =>
        s.Length > 1 && s[0] == '\'' && (s[1] is '=' or '+' or '@' or '\t' or '\r') ? s[1..] : s;

    /// <summary>CSV のテキストを検証して、取り込むタスクの一覧(プレビュー)にする。</summary>
    public static CsvImportPreview Parse(string text)
    {
        List<CsvRecord> records;
        try { records = Csv.Parse(text); }
        catch (FormatException ex) { return Fatal(ex.Message); }
        if (records.Count == 0) return Fatal("ファイルが空です。");

        // 見出し行: 列の名前 → 位置
        var columns = new Dictionary<string, int>();
        for (var i = 0; i < records[0].Fields.Count; i++)
            if (Aliases.TryGetValue(records[0].Fields[i].Trim().TrimStart('﻿'), out var name) && !columns.ContainsKey(name))
                columns[name] = i;
        if (!columns.ContainsKey("タイトル"))
            return Fatal("1 行目に「タイトル」の列がありません。見出し行(タイトル,セクション,…)が必要です。");

        string Cell(CsvRecord r, string name) =>
            columns.TryGetValue(name, out var idx) && idx < r.Fields.Count ? r.Fields[idx].Trim() : "";

        var rows = new List<CsvImportRow>();
        var errors = new List<CsvImportError>();
        var omitted = 0;

        foreach (var r in records.Skip(1))
        {
            if (r.Fields.All(string.IsNullOrWhiteSpace)) continue;     // 空行
            if (rows.Count + errors.Count >= MaxRows) { omitted++; continue; }

            var title = Unguard(Cell(r, "タイトル"));
            if (title.Length == 0) { errors.Add(new CsvImportError(r.Line, "タイトルが空です。")); continue; }

            DateTime? start = null;
            var startText = Cell(r, "開始日");
            if (startText.Length > 0)
            {
                if (!TryParseDate(startText, out var sd, out _))
                {
                    errors.Add(new CsvImportError(r.Line, $"開始日「{startText}」の日付を読み取れません(例: 2026-12-01 または 2026/12/1)。"));
                    continue;
                }
                start = sd.Date;     // 開始日は日付だけ(時刻つきで書かれていても日付だけを使う)
            }

            DateTime? due = null;
            var dueHasTime = false;
            var dueText = Cell(r, "期限");
            if (dueText.Length > 0)
            {
                if (!TryParseDate(dueText, out var d, out dueHasTime))
                {
                    errors.Add(new CsvImportError(r.Line, $"期限「{dueText}」の日付を読み取れません(例: 2026-12-01 または 2026/12/1 17:00)。"));
                    continue;
                }
                due = d;
            }

            if (start is { } s0 && due is { } d0 && s0 > d0.Date)
            {
                errors.Add(new CsvImportError(r.Line, $"開始日「{startText}」が期限「{dueText}」より後です(開始日は期限以前にしてください)。"));
                continue;
            }

            DateTime? notify = null;
            var notifyText = Cell(r, "通知");
            if (notifyText.Length > 0)
            {
                if (!TryParseDate(notifyText, out var n, out var notifyHasTime))
                {
                    errors.Add(new CsvImportError(r.Line, $"通知「{notifyText}」の日時を読み取れません(例: 2026-12-01 09:00)。"));
                    continue;
                }
                notify = notifyHasTime ? n : n.Date.AddHours(9);   // 日付だけなら 9:00
            }

            var tags = Cell(r, "タグ").Split(new[] { ';', '；' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => Unguard(t.Trim()).TrimStart('#').Trim()).Where(t => t.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var subs = Cell(r, "サブタスク").Split(new[] { '|', '｜' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => Unguard(s.Trim())).Where(s => s.Length > 0).ToList();
            var memo = columns.TryGetValue("メモ", out var mi) && mi < r.Fields.Count ? Unguard(r.Fields[mi].Trim()) : "";

            rows.Add(new CsvImportRow(r.Line, new CsvTask(
                title, Unguard(Cell(r, "セクション")), Unguard(Cell(r, "ステータス")), due, dueHasTime, notify,
                tags, Truthy.Contains(Cell(r, "フラグ")), Truthy.Contains(Cell(r, "今日のタスク")), memo, subs, start)));
        }

        return new CsvImportPreview(rows, errors, omitted, rows.Count == 0 && errors.Count == 0 ? "取り込めるタスクの行がありません。" : null);
    }

    private static CsvImportPreview Fatal(string message) =>
        new(Array.Empty<CsvImportRow>(), Array.Empty<CsvImportError>(), 0, message);

    /// <summary>日付(時刻つきも)を読み取る。<paramref name="hasTime"/> は時刻の指定があったか。</summary>
    public static bool TryParseDate(string text, out DateTime value, out bool hasTime)
    {
        text = text.Trim();
        if (DateTime.TryParseExact(text, DateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) { hasTime = true; return true; }
        if (DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value)) { hasTime = false; return true; }
        hasTime = false;
        return false;
    }
}
