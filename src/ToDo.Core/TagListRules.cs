namespace ToDo.Core;

/// <summary>タグ一覧の表示用の 1 件(使用件数つき)。</summary>
public sealed record TagListEntry(Guid Id, string Name, int Count);

/// <summary>表示するタグの選び方(D-022): 使用頻度順の上位 + 選択中のタグ。「もっと見る」で全件、検索語で絞り込み。</summary>
public static class TagListRules
{
    /// <summary>既定で表示する件数(頻度順の上位)。</summary>
    public const int DefaultTopCount = 8;

    /// <summary>表示結果。<see cref="HiddenCount"/> は「もっと見る」で増える件数(検索中・全件表示中は 0)。</summary>
    public sealed record Result(IReadOnlyList<TagListEntry> Items, int HiddenCount);

    /// <summary>
    /// 表示するタグを決める。並びは使用件数の多い順、同数なら名前順(大文字小文字を区別しない)。
    /// 検索語があれば名前に含まれるものすべて(選択中のタグも含めて一致したものだけ)。
    /// 検索語がなく全件表示でもなければ、上位 <paramref name="topCount"/> 件に選択中のタグを加える(選択中は隠さない)。
    /// </summary>
    public static Result Select(IEnumerable<TagListEntry> all, IReadOnlySet<Guid> selected, string? search, bool showAll,
        int topCount = DefaultTopCount)
    {
        var sorted = all
            .OrderByDescending(t => t.Count)
            .ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var term = (search ?? "").Trim();
        if (term.Length > 0)
        {
            var hits = sorted.Where(t => t.Name.Contains(term, StringComparison.CurrentCultureIgnoreCase)).ToList();
            return new Result(hits, 0);
        }

        if (showAll || sorted.Count <= topCount) return new Result(sorted, 0);

        var top = sorted.Take(topCount).Select(t => t.Id).ToHashSet();
        var shown = sorted.Where((t, i) => top.Contains(t.Id) || selected.Contains(t.Id)).ToList();
        return new Result(shown, sorted.Count - shown.Count);
    }
}
