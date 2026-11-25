namespace ToDo.Core;

/// <summary>
/// タスク一覧の行の 2 行目(タイトルの下)の組み立て結果。区切りの空白は、前に何かある要素の先頭に含めてある
/// (空の要素は何も出さない)ので、各要素をそのまま順に並べれば、余分な区切りのない 1 行になる。
/// </summary>
/// <param name="Location">所属(グループ / セクション)。</param>
/// <param name="Due">期限(期限切れでないとき)。</param>
/// <param name="Overdue">期限(期限切れのとき。強調表示するため別の要素にしてある)。<paramref name="Due"/> とどちらか一方だけが入る。</param>
/// <param name="StatusLead">ステータスの前の区切り(前に何かあるときだけ)。区切りとステータスの間に色丸を入れるため、ステータス本文と分けてある。</param>
/// <param name="Status">ステータス(サブタスクがあれば進捗を続ける)。区切りは含まない。</param>
/// <param name="Rest">タグ・通知日時・添付。</param>
/// <param name="Full">全文(ツールチップ用。各要素を区切りでつなげたもの)。</param>
public sealed record TaskSubLine(string Location, string Today, string Due, string Overdue, string StatusLead, string Status, string Rest, string Full)
{
    public bool IsEmpty => Full.Length == 0;
}

/// <summary>タスク一覧の行の 2 行目を、「セクション → 今日のタスクの印 → 期限 → ステータス → タグ・通知・添付」の順に組み立てる(D-023)。</summary>
public static class TaskSubLineRules
{
    public const string Separator = "   ";

    public static TaskSubLine Compose(string location, string due, bool overdue, string status, string progress,
        string tags, string notify, string attach, string today = "")
    {
        var statusText = string.Join(" ", new[] { status, progress }.Where(s => !string.IsNullOrEmpty(s)));
        var rest = string.Join(Separator, new[] { tags, notify, attach }.Where(s => !string.IsNullOrEmpty(s)));

        // 先頭の要素以外には、区切りを前置する
        var slots = new[] { location ?? "", today ?? "", due ?? "", statusText, rest };
        var withSeparator = new string[slots.Length];
        var any = false;
        for (var i = 0; i < slots.Length; i++)
        {
            withSeparator[i] = slots[i].Length == 0 ? "" : (any ? Separator : "") + slots[i];
            any |= slots[i].Length > 0;
        }

        var full = string.Join(Separator, slots.Where(s => s.Length > 0));
        return new TaskSubLine(
            Location: withSeparator[0],
            Today: withSeparator[1],
            Due: overdue ? "" : withSeparator[2],
            Overdue: overdue ? withSeparator[2] : "",
            StatusLead: statusText.Length > 0 && withSeparator[3].Length > statusText.Length ? Separator : "",
            Status: statusText,
            Rest: withSeparator[4],
            Full: full);
    }

    /// <summary>
    /// かんばんのカードの補助行(所属 → 開始前の印 → タグ → 通知 → 添付)。空の要素は出さず、区切りでつなぐ。
    /// 期限・進捗はカードが別に表示するため含めない。
    /// </summary>
    public static string ComposeCardText(string location, string startMark, string tags, string notify, string attach) =>
        string.Join(Separator, new[] { location, startMark, tags, notify, attach }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>段の数(タイトルの下。使わない段は空)。</summary>
    public const int TierCount = 3;

    /// <summary>
    /// ウィンドウの幅(レイアウト)に応じて、タイトルの下を最大 3 段に分けて組み立てる。
    /// 広い: 1 段(セクション・今日・期限・ステータス・タグ・通知・添付)。
    /// 中: 1 段目に セクション・今日・期限・ステータス、2 段目に タグ・通知・添付。
    /// 狭い: 1 段目に セクション、2 段目に 今日・期限・ステータス、3 段目に タグ・通知・添付。
    /// 空の段は <see cref="TaskSubLine.IsEmpty"/> になる(表示しない)。
    /// </summary>
    public static IReadOnlyList<TaskSubLine> ComposeTiers(LayoutMode mode, string location, string due, bool overdue, string status, string progress,
        string tags, string notify, string attach, string today = "")
    {
        var empty = Compose("", "", false, "", "", "", "", "");
        switch (mode)
        {
            case LayoutMode.Narrow:
                return new[]
                {
                    Compose(location, "", false, "", "", "", "", ""),
                    Compose("", due, overdue, status, progress, "", "", "", today),
                    Compose("", "", false, "", "", tags, notify, attach),
                };
            case LayoutMode.Medium:
                return new[]
                {
                    Compose(location, due, overdue, status, progress, "", "", "", today),
                    Compose("", "", false, "", "", tags, notify, attach),
                    empty,
                };
            default:
                return new[] { Compose(location, due, overdue, status, progress, tags, notify, attach, today), empty, empty };
        }
    }
}
