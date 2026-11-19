using System.Text.RegularExpressions;

namespace ToDo.Core;

/// <summary>貼り付けたテキスト 1 行から決まる、追加するタスク 1 件(サブタスクつき)。</summary>
public sealed record ParsedTask(string Title, IReadOnlyList<string> Subtasks);

/// <summary>テキスト → 追加するタスクの変換結果。</summary>
/// <param name="Tasks">追加するタスク(上限まで)。</param>
/// <param name="SubtaskCount">Tasks に含まれるサブタスクの合計。</param>
/// <param name="OmittedCount">上限を超えて追加しないタスクの数。</param>
public sealed record BulkTextResult(IReadOnlyList<ParsedTask> Tasks, int SubtaskCount, int OmittedCount)
{
    public bool Truncated => OmittedCount > 0;
}

/// <summary>
/// クイック追加欄に貼り付けた複数行のテキストを、追加するタスクの一覧へ変換する(M10-3。D-024。純粋関数)。
/// 1 行 1 タスク。先頭にタブ/スペースのある行は、直前のインデントなしの行のサブタスクにする(階層は 1 つだけ。
/// より深いインデントもすべてそのタスクのサブタスク)。空行・前後の空白・箇条書きの記号(<c>-</c> <c>*</c> <c>•</c> <c>・</c>
/// と <c>- [ ]</c> / <c>- [x]</c>)は取り除く。タスクは <see cref="MaxTasks"/> 件まで。
/// </summary>
public static class BulkTextParser
{
    public const int MaxTasks = 500;

    // 箇条書きの記号。「-」「*」「+」は後ろに空白が必要(「-5度」のような題名は崩さない)。日本語の「•」「・」は空白なしでも記号とみなす。チェックボックス付き(- [ ] / - [x])も対象
    private static readonly Regex Bullet = new(@"^(?:[-*+]\s+\[[ xX]\]\s+|[-*+]\s+|[•・]\s*)", RegexOptions.Compiled);

    public static BulkTextResult Parse(string? text)
    {
        var tasks = new List<(string Title, List<string> Subs)>();
        var omitted = 0;
        var omittingParent = false;     // 上限を超えたタスクのサブタスクは捨てる

        foreach (var raw in (text ?? "").Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None))
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            var indented = char.IsWhiteSpace(raw[0]);
            var trimmed = raw.Trim();
            if (trimmed is "-" or "*" or "+") continue;   // 記号だけの行
            var title = Bullet.Replace(trimmed, "").Trim();
            if (title.Length == 0) continue;

            if (indented && (tasks.Count > 0 || omittingParent))
            {
                if (!omittingParent) tasks[^1].Subs.Add(title);
                continue;
            }

            if (tasks.Count >= MaxTasks)
            {
                omitted++;
                omittingParent = true;
                continue;
            }
            omittingParent = false;
            tasks.Add((title, new List<string>()));
        }

        var result = tasks.Select(t => new ParsedTask(t.Title, t.Subs)).ToList();
        return new BulkTextResult(result, result.Sum(t => t.Subtasks.Count), omitted);
    }
}
