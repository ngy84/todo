using ToDo.Core.Models;

namespace ToDo.Core;

/// <summary>ステータスに関する純粋なルール(D-004)。</summary>
public static class StatusRules
{
    public const string DefaultSectionName = "未分類";

    /// <summary>グループ作成時に生成する既定ステータス。</summary>
    public static IReadOnlyList<(string Name, string Color, StatusKind Kind)> Defaults { get; } = new[]
    {
        ("未着手", "#8A8A8A", StatusKind.NotStarted),
        ("進行中", "#0F7BD8", StatusKind.InProgress),
        ("完了", "#2E9E5B", StatusKind.Done),
    };

    /// <summary>種別「未着手」「完了」が各 1 つ以上あるか。</summary>
    public static bool IsValidSet(IEnumerable<Status> statuses)
    {
        var list = statuses.ToList();
        return list.Any(s => s.Kind == StatusKind.NotStarted) && list.Any(s => s.Kind == StatusKind.Done);
    }

    /// <summary>並び順の先頭にある、指定種別のステータス。</summary>
    public static Status? FirstOfKind(IEnumerable<Status> statuses, StatusKind kind) =>
        statuses.Where(s => s.Kind == kind).OrderBy(s => s.SortOrder).FirstOrDefault();

    /// <summary>
    /// 別グループへ移動する際のステータス対応付け。種別が一致するものの先頭を返す。
    /// 一致が無ければ「未着手」先頭にフォールバックする。
    /// </summary>
    public static Status? MapToGroup(Status current, IEnumerable<Status> targetStatuses)
    {
        var list = targetStatuses.ToList();
        return FirstOfKind(list, current.Kind) ?? FirstOfKind(list, StatusKind.NotStarted);
    }
}
