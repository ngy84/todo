using ToDo.Core.Models;

namespace ToDo.Core;

/// <summary>バーのどの部分に当たったか。</summary>
public enum GanttHitPart
{
    /// <summary>何もない(行の外、バーの外、見出しの行、日付のないタスク)。</summary>
    None,
    /// <summary>バーの本体(全体の移動のドラッグ・クリックでの選択)。</summary>
    Body,
    /// <summary>左端(開始日の変更のドラッグ)。</summary>
    StartEdge,
    /// <summary>右端(期限の変更のドラッグ)。</summary>
    EndEdge,
}

/// <summary>当たり判定の結果。<see cref="RowIndex"/> は <see cref="GanttLayout.Rows"/> の添字、<see cref="TaskIndex"/> は日付ありの一覧の添字(タスクの行のみ。それ以外は -1)。</summary>
public readonly record struct GanttHit(int RowIndex, int TaskIndex, GanttHitPart Part);

/// <summary>
/// ガントのポインターの当たり判定とキーボードでの行の移動(M14 G2・G4。D-033。純粋関数)。
/// </summary>
public static class GanttHitTest
{
    /// <summary>端として掴める幅(DIP)の上限。バーが細いときは、バーの 1/3 まで(本体を掴めるように)。</summary>
    public const double EdgeGrab = 6;

    /// <summary>
    /// 位置(<paramref name="x"/>, <paramref name="y"/>。時間軸の左上が原点、スクロールを足した値)に当たる行とバーの部分。
    /// タスクの行でバーの上なら、左端 / 右端 / 本体。見出しの行は行だけ(Part = None)。行の外は RowIndex = -1。
    /// ◆(期限だけ)の左端は開始日を作るドラッグ、▶(開始日だけ)の右端は期限を作るドラッグになる(<see cref="GanttEdit"/>)。
    /// </summary>
    public static GanttHit Test(IReadOnlyList<GanttRow> rows, IReadOnlyList<GanttItem> dated, GanttRange range, GanttScale scale, double x, double y)
    {
        var rowIndex = GanttLayout.RowAt(rows, y);
        if (rowIndex < 0) return new GanttHit(-1, -1, GanttHitPart.None);
        var row = rows[rowIndex];
        if (row.Kind != GanttRowKind.Task) return new GanttHit(rowIndex, -1, GanttHitPart.None);

        var item = dated[row.Index];
        if (GanttRules.Rect(range, GanttRules.Bar(item.Start, item.Due), scale) is not { } rect)
            return new GanttHit(rowIndex, row.Index, GanttHitPart.None);
        if (x < rect.X || x > rect.X + rect.Width) return new GanttHit(rowIndex, row.Index, GanttHitPart.None);

        var grab = Math.Min(EdgeGrab, rect.Width / 3);
        var part = x < rect.X + grab ? GanttHitPart.StartEdge
            : x > rect.X + rect.Width - grab ? GanttHitPart.EndEdge
            : GanttHitPart.Body;
        return new GanttHit(rowIndex, row.Index, part);
    }

    // ───────── キーボードでの行の移動 ─────────

    /// <summary>
    /// 現在のタスクの行(<paramref name="current"/>。<paramref name="rows"/> の添字。-1 なら未選択)から、<paramref name="delta"/> 個先のタスクの行(見出しの行は飛ばす)。
    /// 端を越えるときは端のタスクの行で止まる(循環しない)。タスクの行が無ければ -1。
    /// </summary>
    public static int MoveSelection(IReadOnlyList<GanttRow> rows, int current, int delta)
    {
        var tasks = new List<int>();
        for (var i = 0; i < rows.Count; i++) if (rows[i].Kind == GanttRowKind.Task) tasks.Add(i);
        if (tasks.Count == 0) return -1;

        int target;
        if (current < 0)
            target = delta >= 0 ? delta - 1 : tasks.Count + delta;   // 未選択: ↓ で先頭から、↑ で末尾から数える
        else
        {
            var pos = tasks.BinarySearch(current);
            if (pos >= 0) target = pos + delta;
            else
            {
                // 見出しの行は、手前のタスク(before)と次のタスクの「間」にある。↓ は次のタスクから、↑ は手前のタスクから数える
                var before = ~pos - 1;
                target = delta > 0 ? before + delta : before + delta + 1;
            }
        }
        return tasks[Math.Clamp(target, 0, tasks.Count - 1)];
    }

    /// <summary>先頭 / 末尾のタスクの行(Home / End)。タスクの行が無ければ -1。</summary>
    public static int FirstTaskRow(IReadOnlyList<GanttRow> rows) => MoveSelection(rows, -1, 1);
    public static int LastTaskRow(IReadOnlyList<GanttRow> rows) => MoveSelection(rows, -1, -1);

    /// <summary>PageUp / PageDown で動かす行数(ビューポートに入る行数 − 1。最小 1)。</summary>
    public static int PageStep(double viewportHeight) =>
        Math.Max(1, (int)Math.Floor(viewportHeight / GanttLayout.RowHeight) - 1);

    /// <summary>
    /// 選択中の行が見える縦スクロールの位置。すでに見えていれば現在の位置のまま、上に隠れていれば行の上端、下に隠れていれば行の下端がビューポートの下端に合う位置。
    /// </summary>
    public static double ScrollToRow(IReadOnlyList<GanttRow> rows, int rowIndex, double scrollY, double viewportHeight)
    {
        if (rowIndex < 0 || rowIndex >= rows.Count) return scrollY;
        var row = rows[rowIndex];
        if (row.Y < scrollY) return row.Y;
        if (row.Bottom > scrollY + viewportHeight) return Math.Max(0, row.Bottom - viewportHeight);
        return scrollY;
    }
}

/// <summary>一覧のタスクから、ガントに載せる 1 件を作る(<see cref="TaskItem"/> は、ステータスとセクションを読み込んだもの)。</summary>
public static class GanttItems
{
    public static GanttItem From(TaskItem t) =>
        new(t.Id, t.Title, t.Section?.Name ?? "", t.StartDate, t.DueDate, t.Status?.Kind == StatusKind.Done,
            t.DueHasTime, t.Status?.Color, t.Status?.Name ?? "");

    public static IReadOnlyList<GanttItem> From(IEnumerable<TaskItem> tasks) => tasks.Select(From).ToList();
}
