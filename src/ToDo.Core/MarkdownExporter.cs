using System.Globalization;
using System.Text;

namespace ToDo.Core;

/// <summary>Markdown 出力するサブタスク。</summary>
public sealed record MdSubtask(string Title, bool IsDone);

/// <summary>Markdown 出力するタスク。</summary>
public sealed record MdTask(
    string Title, bool IsDone, DateTime? Due, bool DueHasTime, IReadOnlyList<string> Tags, string Memo,
    IReadOnlyList<MdSubtask> Subtasks, IReadOnlyList<string> Attachments, bool Flag, bool Today, DateTime? Start = null);

public sealed record MdSection(string Name, IReadOnlyList<MdTask> Tasks);

/// <summary>Markdown 出力するグループ。<see cref="IsInbox"/>(未分類)は内部のセクションを見出しにしない。</summary>
public sealed record MdGroup(string Name, bool IsInbox, IReadOnlyList<MdSection> Sections);

/// <summary>出力のオプション。</summary>
/// <param name="IncludeDone">完了済みのタスクを含める。</param>
/// <param name="IncludeMemo">メモを含める。</param>
/// <param name="IncludeDueAndTags">期限とタグを含める。</param>
public sealed record MarkdownOptions(bool IncludeDone = true, bool IncludeMemo = true, bool IncludeDueAndTags = true);

/// <summary>
/// グループ / セクションを Markdown のチェックリストにする(M11。D-024。純粋関数)。
/// グループ → <c># 名前</c>、セクション → <c>## 名前</c>、タスク → <c>- [ ]</c> / <c>- [x]</c>。
/// サブタスクは入れ子のチェックリスト、メモはインデントした引用、添付はファイル名だけ(入れ子の項目)。
/// 期限は 📅(開始日があれば「開始 〜 期限」)、タグは <c>#</c>、フラグは ⚑、今日のタスクは ☀。出力は人が読む・貼る用で、取り込み(往復)はしない。
/// </summary>
public static class MarkdownExporter
{
    public static string Write(MdGroup group, MarkdownOptions? options = null)
    {
        options ??= new MarkdownOptions();
        var sb = new StringBuilder();
        sb.Append("# ").Append(Inline(group.Name)).Append("\n\n");

        foreach (var section in group.Sections)
        {
            var tasks = options.IncludeDone ? section.Tasks : section.Tasks.Where(t => !t.IsDone).ToList();
            if (!group.IsInbox) sb.Append("## ").Append(Inline(section.Name)).Append("\n\n");
            if (tasks.Count == 0) continue;
            foreach (var t in tasks) AppendTask(sb, t, options);
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd('\n') + "\n";
    }

    private static void AppendTask(StringBuilder sb, MdTask t, MarkdownOptions o)
    {
        sb.Append(t.IsDone ? "- [x] " : "- [ ] ");
        if (t.Flag) sb.Append("⚑ ");
        if (t.Today) sb.Append("☀ ");
        sb.Append(Inline(t.Title));
        if (o.IncludeDueAndTags)
        {
            var start = t.Start?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (t.Due is { } d)
            {
                sb.Append(" 📅 ");
                if (start != null) sb.Append(start).Append(" 〜 ");
                sb.Append(d.ToString(t.DueHasTime ? "yyyy-MM-dd HH:mm" : "yyyy-MM-dd", CultureInfo.InvariantCulture));
            }
            else if (start != null)
                sb.Append(" 📅 ").Append(start).Append(" 〜");
            foreach (var tag in t.Tags.Where(x => !string.IsNullOrWhiteSpace(x)))
                sb.Append(" #").Append(Inline(string.Concat(tag.Trim().Select(c => char.IsWhiteSpace(c) ? '-' : c))));
        }
        sb.Append('\n');

        foreach (var s in t.Subtasks)
            sb.Append(s.IsDone ? "  - [x] " : "  - [ ] ").Append(Inline(s.Title)).Append('\n');

        if (o.IncludeMemo && !string.IsNullOrWhiteSpace(t.Memo))
            foreach (var line in t.Memo.Replace("\r\n", "\n").Replace('\r', '\n').TrimEnd().Split('\n'))
                sb.Append(line.Trim().Length == 0 ? "  >" : "  > " + line.TrimEnd()).Append('\n');

        foreach (var a in t.Attachments)
            sb.Append("  - 📎 ").Append(Inline(a)).Append('\n');
    }

    /// <summary>1 行の文字列にして、Markdown の記号をエスケープする。</summary>
    public static string Inline(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length + 8);
        foreach (var c in text.Replace("\r\n", " ").Replace('\n', ' ').Replace('\r', ' ').Trim())
        {
            if (c is '\\' or '`' or '*' or '_' or '[' or ']' or '<' or '>' or '~') sb.Append('\\');
            sb.Append(c);
        }
        return sb.ToString();
    }
}
