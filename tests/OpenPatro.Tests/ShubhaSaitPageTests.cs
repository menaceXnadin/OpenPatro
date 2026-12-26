using OpenPatro.Controls;
using OpenPatro.Models;
using OpenPatro.ViewModels;
using Xunit;

namespace OpenPatro.Tests;

public sealed class ShubhaSaitPageTests
{
    [Theory]
    [InlineData(200, 1)]   // narrower than one column still shows one
    [InlineData(511, 1)]
    [InlineData(512, 2)]   // 250 + 12 + 250
    [InlineData(1036, 4)]
    [InlineData(2500, 4)]  // capped, so cards don't scatter on wide screens
    public void Month_cards_use_as_many_columns_as_fit(double width, int expected)
    {
        Assert.Equal(expected, ResponsiveColumnsPanel.GetColumnCount(width, 250, 12, 4));
    }

    [Fact]
    public void Day_shows_nepali_number_short_weekday_and_ad_date()
    {
        var record = new CalendarDayRecord
        {
            BsYear = 2083, BsMonth = 9, BsDay = 13, BsDayText = "१३", BsMonthName = "पुष",
            BsFullDate = "१३ पुष २०८३, सोमवार", NepaliWeekday = "सोमवार",
            AdDateIso = "2026-12-28", AdDateText = "December 28, 2026",
            EventSummary = "", Tithi = "", LunarText = "", Panchanga = "", DetailsPath = "", IsHoliday = false
        };

        var day = new SaitDayInfo("13", record, isPast: false, isToday: false);

        Assert.Equal("१३", day.DayText);
        Assert.Equal("सोम", day.WeekdayText);
        Assert.Contains("Mon, 28 Dec 2026", day.ToolTipText);
        Assert.Equal(1, day.ChipOpacity);
    }

    [Fact]
    public void Day_without_calendar_details_falls_back_to_the_plain_number()
    {
        var day = new SaitDayInfo("03", record: null, isPast: true, isToday: false);

        Assert.Equal("3", day.DayText);
        Assert.Equal(string.Empty, day.WeekdayText);
        Assert.True(day.ChipOpacity < 1);
    }
}
