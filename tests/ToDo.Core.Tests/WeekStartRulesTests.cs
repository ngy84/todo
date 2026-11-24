using ToDo.Core;

namespace ToDo.Core.Tests;

public class WeekStartRulesTests
{
    [Theory]
    [InlineData("0", DayOfWeek.Sunday)]
    [InlineData("1", DayOfWeek.Monday)]
    [InlineData("6", DayOfWeek.Saturday)]
    [InlineData(" 3 ", DayOfWeek.Wednesday)]
    public void Parse_ValidValues(string s, DayOfWeek expected) => Assert.Equal(expected, WeekStartRules.Parse(s));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("+2")]
    public void Parse_InvalidValues_FallBackToSunday(string? s) => Assert.Equal(DayOfWeek.Sunday, WeekStartRules.Parse(s));

    [Fact] public void Serialize_RoundTrips_AllSevenDays()
    {
        foreach (var d in WeekStartRules.Choices) Assert.Equal(d, WeekStartRules.Parse(WeekStartRules.Serialize(d)));
    }

    [Fact] public void Choices_AreSevenDistinctDays_SundayFirst()
    {
        Assert.Equal(7, WeekStartRules.Choices.Distinct().Count());
        Assert.Equal(DayOfWeek.Sunday, WeekStartRules.Choices[0]);
    }

    [Theory]
    [InlineData(DayOfWeek.Sunday, "日月火水木金土")]
    [InlineData(DayOfWeek.Monday, "月火水木金土日")]
    [InlineData(DayOfWeek.Saturday, "土日月火水木金")]
    [InlineData(DayOfWeek.Wednesday, "水木金土日月火")]
    public void Order_StartsFromStartDay(DayOfWeek start, string expected) =>
        Assert.Equal(expected, string.Concat(WeekStartRules.Order(start).Select(WeekStartRules.ShortLabel)));

    [Fact] public void Position_AllSevenStartDays_ForAKnownWeek()
    {
        var sunday = new DateTime(2026, 11, 22);   // 日曜
        for (var start = 0; start < 7; start++)
            for (var offset = 0; offset < 7; offset++)
            {
                var date = sunday.AddDays(offset);
                Assert.Equal(((offset - start) % 7 + 7) % 7, WeekStartRules.Position(date, (DayOfWeek)start));
            }
    }

    [Fact] public void Position_OfStartDay_IsZero_AndTheDayBeforeIsSix()
    {
        var monday = new DateTime(2026, 11, 23);
        Assert.Equal(0, WeekStartRules.Position(monday, DayOfWeek.Monday));
        Assert.Equal(6, WeekStartRules.Position(monday.AddDays(-1), DayOfWeek.Monday));
    }

    [Fact] public void StartOfWeek_Sunday_AndMonday_AndSaturday()
    {
        var wed = new DateTime(2026, 11, 25, 14, 30, 0);
        Assert.Equal(new DateTime(2026, 11, 22), WeekStartRules.StartOfWeek(wed, DayOfWeek.Sunday));
        Assert.Equal(new DateTime(2026, 11, 23), WeekStartRules.StartOfWeek(wed, DayOfWeek.Monday));
        Assert.Equal(new DateTime(2026, 11, 21), WeekStartRules.StartOfWeek(wed, DayOfWeek.Saturday));
        Assert.Equal(wed.Date, WeekStartRules.StartOfWeek(wed, DayOfWeek.Wednesday));
    }

    [Fact] public void StartOfWeek_AcrossMonthAndYearBoundary()
    {
        Assert.Equal(new DateTime(2025, 12, 28), WeekStartRules.StartOfWeek(new DateTime(2026, 1, 1), DayOfWeek.Sunday));
        Assert.Equal(new DateTime(2025, 12, 29), WeekStartRules.StartOfWeek(new DateTime(2026, 1, 1), DayOfWeek.Monday));
    }

    [Fact] public void Labels() => Assert.Equal("水曜日", WeekStartRules.Label(DayOfWeek.Wednesday));

    // 繰り返しの日付計算は、週の開始曜日(設定)に依存しない(月曜基準で固定。引数に開始曜日を取らない)。
    // 金曜(11/20)から「2 週間隔・月 + 金」: 基準の週(月曜 11/16 始まり)には対象が残っておらず、2 週後の週の月曜 11/30 が次回
    [Fact] public void RecurrenceCalculator_Weekly2WeeksMonFri_IsFixedToMondayBasedWeeks()
    {
        var rule = new ToDo.Core.Models.Recurrence
        {
            Pattern = ToDo.Core.Models.RecurrencePattern.Weekly, Interval = 2,
            WeekdayMask = ToDo.Core.Models.Recurrence.MaskOf(DayOfWeek.Monday) | ToDo.Core.Models.Recurrence.MaskOf(DayOfWeek.Friday),
        };
        Assert.Equal(new DateTime(2026, 11, 30), RecurrenceCalculator.Next(rule, new DateTime(2026, 11, 20, 9, 0, 0)));
    }
}
