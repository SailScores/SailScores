using SailScores.Web.Services;
using System;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class RegattaRaceDateTests
{
    private static readonly DateTime Start = new(2026, 9, 12);
    private static readonly DateTime End = new(2026, 9, 14);
    private static readonly DateTime LastRace = new(2026, 9, 13);

    [Theory]
    // During the regatta: today, whatever was sailed.
    [InlineData("2026-09-13", true, "2026-09-13")]
    [InlineData("2026-09-14", false, "2026-09-14")]
    // Before or after it: the last race sailed, else the first day.
    [InlineData("2026-12-05", true, "2026-09-13")]
    [InlineData("2026-12-05", false, "2026-09-12")]
    [InlineData("2026-09-01", false, "2026-09-12")]
    public void For_TodayAndRaces_TheDate(string today, bool sailed, string expected)
    {
        Assert.Equal(DateTime.Parse(expected),
            RegattaRaceDate.For(DateTime.Parse(today), Start, End, sailed ? LastRace : null));
    }

    [Fact]
    public void For_OneDayRegattaWithoutAnEndDate_TodayOnThatDay()
    {
        Assert.Equal(Start, RegattaRaceDate.For(Start, Start, null, null));
    }

    [Fact]
    public void For_NoStartDate_Null()
    {
        Assert.Null(RegattaRaceDate.For(DateTime.Today, null, null, LastRace));
    }
}
