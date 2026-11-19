namespace ToDo.Core.Models;

public enum RecurrencePattern
{
    Daily = 0,
    Weekly = 1,
    Monthly = 2,
    Yearly = 3,
    /// <summary>平日(月〜金)のみ。</summary>
    Weekdays = 4,
}

public enum MonthlyMode
{
    /// <summary>毎月 N 日(存在しない日は月末に補正)。</summary>
    DayOfMonth = 0,
    /// <summary>毎月末日。</summary>
    LastDay = 1,
    /// <summary>毎月 第 N 曜日。</summary>
    NthWeekday = 2,
}

public enum RecurrenceEnd
{
    None = 0,
    /// <summary>回数指定(最初の 1 回を含む総回数)。</summary>
    Count = 1,
    /// <summary>終了日指定(その日まで)。</summary>
    Until = 2,
}

public enum RecurrenceBasis
{
    /// <summary>次の期限は元の期限から計算する。</summary>
    DueDate = 0,
    /// <summary>次の期限は完了した日から計算する。</summary>
    CompletionDate = 1,
}

/// <summary>
/// タスクの繰り返し設定(仕様 4.4)。各タスクが自分の設定を持ち、完了時に次回タスクへ複製される。
/// 繰り返しタスクには期限が必須(基準日として使う)。
/// </summary>
public class Recurrence
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaskId { get; set; }
    public TaskItem? Task { get; set; }

    public RecurrencePattern Pattern { get; set; } = RecurrencePattern.Daily;

    /// <summary>N 日/週/か月/年ごとの N(1 以上)。平日パターンでは無視する。</summary>
    public int Interval { get; set; } = 1;

    /// <summary>毎週: 対象の曜日。ビット i が <see cref="DayOfWeek"/> の値 i(日=0)に対応。0 のときは基準日の曜日。</summary>
    public int WeekdayMask { get; set; }

    public MonthlyMode MonthlyMode { get; set; } = MonthlyMode.DayOfMonth;

    /// <summary>毎月 N 日の N(1〜31)。0 のときは基準日の日。</summary>
    public int MonthDay { get; set; }

    /// <summary>第 N 曜日の N(1〜4、-1 で最終)。</summary>
    public int NthWeek { get; set; } = 1;
    public DayOfWeek NthWeekday { get; set; } = DayOfWeek.Monday;

    public RecurrenceEnd EndType { get; set; } = RecurrenceEnd.None;
    public int EndCount { get; set; }
    public DateTime? EndUntil { get; set; }

    public RecurrenceBasis Basis { get; set; } = RecurrenceBasis.DueDate;

    /// <summary>この繰り返しの何回目のタスクか(1 始まり)。回数指定の終了判定に使う。</summary>
    public int Index { get; set; } = 1;

    public static int MaskOf(DayOfWeek day) => 1 << (int)day;

    /// <summary>設定内容(パターン・間隔・終了条件・基準)をコピーする。Id・TaskId・Index は変更しない。</summary>
    public void CopyRuleFrom(Recurrence o)
    {
        Pattern = o.Pattern; Interval = o.Interval; WeekdayMask = o.WeekdayMask;
        MonthlyMode = o.MonthlyMode; MonthDay = o.MonthDay; NthWeek = o.NthWeek; NthWeekday = o.NthWeekday;
        EndType = o.EndType; EndCount = o.EndCount; EndUntil = o.EndUntil; Basis = o.Basis;
    }

    /// <summary>設定内容を複製する(Id・TaskId は別、Index は引数で指定)。</summary>
    public Recurrence CloneWithIndex(int index) => new()
    {
        Pattern = Pattern, Interval = Interval, WeekdayMask = WeekdayMask,
        MonthlyMode = MonthlyMode, MonthDay = MonthDay, NthWeek = NthWeek, NthWeekday = NthWeekday,
        EndType = EndType, EndCount = EndCount, EndUntil = EndUntil, Basis = Basis, Index = index,
    };

    /// <summary>入力値の検証。問題があればメッセージを返し、なければ null。</summary>
    public string? Validate()
    {
        if (Pattern != RecurrencePattern.Weekdays && Interval < 1) return "間隔は 1 以上を指定してください。";
        if (Pattern == RecurrencePattern.Monthly)
        {
            if (MonthlyMode == MonthlyMode.DayOfMonth && MonthDay is < 0 or > 31) return "日付は 1〜31 を指定してください。";
            if (MonthlyMode == MonthlyMode.NthWeekday && NthWeek is not (1 or 2 or 3 or 4 or -1))
                return "第 N 曜日の N は 1〜4 または「最終」を指定してください。";
        }
        if (EndType == RecurrenceEnd.Count && EndCount < 1) return "回数は 1 以上を指定してください。";
        if (EndType == RecurrenceEnd.Until && EndUntil == null) return "終了日を指定してください。";
        return null;
    }
}
