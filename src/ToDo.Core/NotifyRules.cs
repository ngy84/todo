namespace ToDo.Core;

/// <summary>通知日時のクイック設定の種類(仕様 4.3)。</summary>
public enum QuickNotify
{
    OneHourLater = 0,
    ThisEvening = 1,
    TomorrowMorning = 2,
    /// <summary>期限の 10 分前。</summary>
    TenMinutesBeforeDue = 3,
    /// <summary>期限の 1 時間前。</summary>
    OneHourBeforeDue = 4,
    /// <summary>期限の前日の朝(9:00)。</summary>
    DayBeforeDue = 5,
}

/// <summary>スヌーズの選択肢(仕様 4.7)。</summary>
public enum SnoozeOption
{
    TenMinutes = 0,
    OneHour = 1,
    Tomorrow = 2,
}

/// <summary>通知日時・スヌーズの計算(純粋関数)。時刻はローカル時刻で扱い、保存時に UTC へ変換する。</summary>
public static class NotifyRules
{
    public static readonly TimeSpan EveningTime = new(18, 0, 0);
    public static readonly TimeSpan MorningTime = new(9, 0, 0);

    /// <summary>クイック設定の通知日時(ローカル)。期限が必要な種類で期限が無ければ null。</summary>
    public static DateTime? Quick(QuickNotify kind, DateTime localNow, DateTime? due, bool dueHasTime)
    {
        switch (kind)
        {
            case QuickNotify.OneHourLater:
                return Truncate(localNow.AddHours(1));
            case QuickNotify.ThisEvening:
            {
                // 今日の 18:00。既に過ぎていれば翌日の 18:00
                var t = localNow.Date + EveningTime;
                return t > localNow ? t : t.AddDays(1);
            }
            case QuickNotify.TomorrowMorning:
                return localNow.Date.AddDays(1) + MorningTime;
        }

        if (due is not { } d) return null;
        // 時刻なしの期限は当日の朝(9:00)を期限時刻とみなす
        var dueTime = dueHasTime ? d : d.Date + MorningTime;
        return kind switch
        {
            QuickNotify.TenMinutesBeforeDue => dueTime.AddMinutes(-10),
            QuickNotify.OneHourBeforeDue => dueTime.AddHours(-1),
            QuickNotify.DayBeforeDue => d.Date.AddDays(-1) + MorningTime,
            _ => null,
        };
    }

    /// <summary>スヌーズ後の通知日時(ローカル)。「明日」は翌日の 9:00。</summary>
    public static DateTime SnoozeUntil(SnoozeOption option, DateTime localNow) => option switch
    {
        SnoozeOption.TenMinutes => Truncate(localNow.AddMinutes(10)),
        SnoozeOption.OneHour => Truncate(localNow.AddHours(1)),
        _ => localNow.Date.AddDays(1) + MorningTime,
    };

    /// <summary>ローカル時刻を UTC へ変換する(夏時間の存在しない時刻は 1 時間進める)。</summary>
    public static DateTime ToUtc(DateTime local)
    {
        var unspecified = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (TimeZoneInfo.Local.IsInvalidTime(unspecified)) unspecified = unspecified.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(unspecified, TimeZoneInfo.Local);
    }

    /// <summary>UTC をローカル時刻(Kind 未指定)へ変換する。</summary>
    public static DateTime ToLocal(DateTime utc) =>
        DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.Local), DateTimeKind.Unspecified);

    /// <summary>秒以下を切り捨てる(通知日時は分単位で扱う)。</summary>
    public static DateTime Truncate(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0, t.Kind);

    /// <summary>
    /// 繰り返しタスクの次回の通知日時(ローカル)。元の「期限との差」を保って移動する。
    /// </summary>
    public static DateTime ShiftWithDue(DateTime notifyLocal, DateTime oldDue, DateTime newDue) =>
        newDue + (notifyLocal - oldDue);
}

/// <summary>1 回に表示する通知のまとめ方(見逃し通知・同時多発の抑制)。</summary>
public static class NotificationPlanner
{
    /// <summary>個別のトーストを出す上限。これを超えたら 1 件の要約にまとめる。</summary>
    public const int MaxIndividual = 3;

    public static bool ShouldSummarize(int count) => count > MaxIndividual;
}
