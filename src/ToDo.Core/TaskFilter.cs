namespace ToDo.Core;

/// <summary>固定のスマートビュー(仕様 4.9)。</summary>
public enum SmartView
{
    /// <summary>すべて。</summary>
    All = 0,
    /// <summary>今日が期限のタスク(未完了)。</summary>
    Today = 1,
    /// <summary>期限切れの未完了タスク。</summary>
    Overdue = 2,
    /// <summary>フラグ付き。</summary>
    Flagged = 3,
    /// <summary>ふりかえり(統計の画面。今日の消化状況とヒートマップ。タスクの一覧は出さない。M16。D-031)。</summary>
    Review = 4,
}

/// <summary>複数タグ指定時の組み合わせ方。</summary>
public enum TagMatchMode
{
    Any = 0,
    All = 1,
}

/// <summary>タスク一覧の絞り込み条件(横断ビュー用)。</summary>
public class TaskFilter
{
    public SmartView View { get; set; } = SmartView.All;

    /// <summary>指定するとそのセクション内に限定し、手動の並び順で返す。</summary>
    public Guid? SectionId { get; set; }

    /// <summary>指定するとそのグループの全セクションのタスクに限定する(かんばん用)。</summary>
    public Guid? GroupId { get; set; }

    /// <summary>true ならかんばんの列内の並び順(KanbanOrder)で返す。</summary>
    public bool OrderForKanban { get; set; }
    public IReadOnlyList<Guid> TagIds { get; set; } = Array.Empty<Guid>();
    public TagMatchMode TagMode { get; set; } = TagMatchMode.Any;
    public string? Keyword { get; set; }
    public bool HideDone { get; set; }

    /// <summary>指定すると、その日(ローカル日付)に完了したタスクだけに絞る(完了数の棒・ヒートマップのクリック。D-032)。</summary>
    public DateTime? CompletedOn { get; set; }

    /// <summary>指定すると、その日が予定のタスクだけに絞る(期限がその日 ∪ 今日のタスクに設定した日がその日。完了を含む)。</summary>
    public DateTime? PlannedOn { get; set; }
}

/// <summary>期限の判定ルール(純粋関数)。時刻はすべてローカル時刻。</summary>
public static class DueRules
{
    /// <summary>未完了で、期限を過ぎているか。時刻なしの期限は当日いっぱいまで有効。</summary>
    public static bool IsOverdue(DateTime? due, bool hasTime, DateTime localNow, bool isDone)
    {
        if (isDone || due is not { } d) return false;
        return hasTime ? d < localNow : d.Date < localNow.Date;
    }

    /// <summary>期限が今日か(完了・未完了を問わない)。</summary>
    public static bool IsDueToday(DateTime? due, DateTime localNow) =>
        due is { } d && d.Date == localNow.Date;
}
