using ToDo.Core.Models;

namespace ToDo.Core;

/// <summary>繰り返しの次回日付の計算(純粋関数)。日付(時刻なし)で扱う。</summary>
public static class RecurrenceCalculator
{
    private const int MaxIterations = 100_000;

    /// <summary>基準日の「次の」該当日(基準日より後の最初の日)。</summary>
    public static DateTime Next(Recurrence r, DateTime baseDate)
    {
        var b = baseDate.Date;
        var n = Math.Max(1, r.Interval);

        switch (r.Pattern)
        {
            case RecurrencePattern.Daily:
                return b.AddDays(n);

            case RecurrencePattern.Weekdays:
            {
                var d = b.AddDays(1);
                while (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) d = d.AddDays(1);
                return d;
            }

            case RecurrencePattern.Weekly:
            {
                // 曜日指定なしは基準日の曜日。N 週ごとは「基準日の週(月曜始まり)から N 週おきの週」の対象曜日
                var mask = r.WeekdayMask != 0 ? r.WeekdayMask : Recurrence.MaskOf(b.DayOfWeek);
                var weekStart = StartOfWeek(b);
                for (var k = 0; k < 4; k++)
                {
                    var ws = weekStart.AddDays(7L * n * k);
                    for (var i = 0; i < 7; i++)
                    {
                        var d = ws.AddDays(i);
                        if (d > b && (mask & Recurrence.MaskOf(d.DayOfWeek)) != 0) return d;
                    }
                }
                return b.AddDays(7L * n);   // 到達しない(mask が空でない限り k=1 までに見つかる)
            }

            case RecurrencePattern.Monthly:
            {
                var firstOfBaseMonth = new DateTime(b.Year, b.Month, 1);
                for (var k = 0; k < MaxIterations; k++)
                {
                    var month = firstOfBaseMonth.AddMonths(k * n);
                    var d = MonthlyDate(r, month, b);
                    if (d > b) return d;
                }
                throw new InvalidOperationException("次回の日付を計算できません。");
            }

            case RecurrencePattern.Yearly:
            {
                // 2/29 は平年では 2/28 に補正する(補正後の日付が以後の基準になる)
                for (var k = 0; k < MaxIterations; k++)
                {
                    var year = b.Year + k * n;
                    var d = new DateTime(year, b.Month, Math.Min(b.Day, DateTime.DaysInMonth(year, b.Month)));
                    if (d > b) return d;
                }
                throw new InvalidOperationException("次回の日付を計算できません。");
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(r));
        }
    }

    /// <summary>
    /// 完了時に生成する次回タスクの期限日。
    /// 期限基準: 元の期限から計算し、完了日より前になる場合は完了日以降の最初の該当日まで繰り上げる(過去の期限は作らない)。
    /// 完了日基準: 完了した日から計算する。
    /// </summary>
    public static DateTime NextForCompletion(Recurrence r, DateTime dueDate, DateTime completionDate)
    {
        var completed = completionDate.Date;
        if (r.Basis == RecurrenceBasis.CompletionDate) return Next(r, completed);

        var next = Next(r, dueDate);
        for (var i = 0; next < completed && i < MaxIterations; i++) next = Next(r, next);
        return next;
    }

    /// <summary>次回を生成せず繰り返しを終えるべきか(newIndex は次回タスクの通し番号)。</summary>
    public static bool IsFinished(Recurrence r, int newIndex, DateTime nextDate) => r.EndType switch
    {
        RecurrenceEnd.Count => newIndex > r.EndCount,
        RecurrenceEnd.Until => r.EndUntil is { } until && nextDate.Date > until.Date,
        _ => false,
    };

    private static DateTime StartOfWeek(DateTime d) => d.AddDays(-(((int)d.DayOfWeek + 6) % 7));

    private static DateTime MonthlyDate(Recurrence r, DateTime firstOfMonth, DateTime baseDate)
    {
        var dim = DateTime.DaysInMonth(firstOfMonth.Year, firstOfMonth.Month);
        switch (r.MonthlyMode)
        {
            case MonthlyMode.LastDay:
                return new DateTime(firstOfMonth.Year, firstOfMonth.Month, dim);

            case MonthlyMode.NthWeekday:
                return NthWeekdayOfMonth(firstOfMonth, r.NthWeek, r.NthWeekday);

            default:
            {
                var day = r.MonthDay > 0 ? r.MonthDay : baseDate.Day;
                return new DateTime(firstOfMonth.Year, firstOfMonth.Month, Math.Min(day, dim));
            }
        }
    }

    /// <summary>その月の第 nth(1〜4)または最終(-1)の指定曜日。</summary>
    public static DateTime NthWeekdayOfMonth(DateTime firstOfMonth, int nth, DayOfWeek weekday)
    {
        var dim = DateTime.DaysInMonth(firstOfMonth.Year, firstOfMonth.Month);
        if (nth < 0)
        {
            var last = new DateTime(firstOfMonth.Year, firstOfMonth.Month, dim);
            return last.AddDays(-(((int)last.DayOfWeek - (int)weekday + 7) % 7));
        }
        var offset = ((int)weekday - (int)firstOfMonth.DayOfWeek + 7) % 7;
        var day = 1 + offset + 7 * (nth - 1);
        while (day > dim) day -= 7;
        return new DateTime(firstOfMonth.Year, firstOfMonth.Month, day);
    }
}
