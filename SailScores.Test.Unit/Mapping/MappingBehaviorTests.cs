using System;
using System.Collections.Generic;
using System.Globalization;
using SailScores.Core.Mapping;
using SailScores.Core.Model.OpenWeatherMap;
using SailScores.Test.Unit.Mapping.Coverage;
using SailScores.Web.Mapping;
using SailScores.Web.Models.SailScores;
using Xunit;
using Db = SailScores.Database.Entities;
using Model = SailScores.Core.Model;

namespace SailScores.Test.Unit.Mapping;

/// <summary>
/// What the conversions do beyond copying properties: shared objects in a converted
/// graph, null lists, number parsing and formatting, and derived values.
/// </summary>
public class MappingBehaviorTests
{
    // ---- Linked graphs ----

    [Fact]
    public void Series_ToModelGraph_EachScorePointsToItsRace()
    {
        var series = new DbGraphFixture().Series.ToModelGraph();

        Assert.NotEmpty(series.Races);
        foreach (var race in series.Races)
        {
            Assert.All(race.Scores, s => Assert.Same(race, s.Race));
            Assert.Contains(race.Series, s => ReferenceEquals(s, series));
        }
        Assert.Same(series.Races[0].Fleet, series.Races[1].Fleet);
    }

    [Fact]
    public void RaceList_MapListPerItem_DoesNotShare()
    {
        // The reason for the list overload: one ToModelGraph() call per item gives each
        // item its own graph, so the races' shared fleet becomes separate copies.
        var races = new DbGraphFixture().Races;

        var perItem = races.MapList(r => r.ToModelGraph());
        var together = races.ToModelGraph();

        Assert.NotSame(perItem[0].Fleet, perItem[1].Fleet);
        Assert.Same(together[0].Fleet, together[1].Fleet);
    }

    [Fact]
    public void ToModelGraph_NullSource_ReturnsNull()
    {
        Assert.Null(((Db.Club)null).ToModelGraph());
        Assert.Null(((Db.Series)null).ToModelGraph());
        Assert.Null(((Db.Race)null).ToModelGraph());
        Assert.Empty(((IEnumerable<Db.Race>)null).ToModelGraph());
    }

    [Fact]
    public void MapList_NullSource_GivesEmptyList()
    {
        IEnumerable<Db.BoatClass> source = null;

        var result = source.MapList(b => b.ToModel());

        Assert.NotNull(result);
        Assert.Empty(result);
    }

    // ---- Derived values ----

    [Fact]
    public void CurrentWeatherResponse_ToModel_SetsCreatedDateToNow()
    {
        var before = DateTime.Now;

        var weather = FilledObjectFactory.Create<CurrentWeatherResponse>().ToModel();

        Assert.InRange(weather.CreatedDate!.Value, before, DateTime.Now);
    }

    [Fact]
    public void Series_ToSummary_NamesTheFleets()
    {
        var series = FilledObjectFactory.Create<Model.Series>();
        var fleet = new Model.Fleet { Name = "Lasers" };
        series.Races = new List<Model.Race> { new() { Fleet = fleet }, new() { Fleet = fleet } };
        Assert.Equal("Lasers", series.ToSummary().FleetName);

        series.Races.Add(new Model.Race { Fleet = new Model.Fleet { Name = "Optis" } });
        Assert.Equal("Multiple Fleets", series.ToSummary().FleetName);

        series.Races = new List<Model.Race> { new() };
        Assert.Equal("No Fleet", series.ToSummary().FleetName);

        series.Races = null;
        Assert.Null(series.ToSummary().FleetName);
    }

    // ---- Code points: text box ↔ number ----

    [Theory]
    [InlineData("2.5", "2.5")]
    [InlineData("2,5", "25")] // a thousands separator in en-US
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("x", null)]
    public void ScoreViewModel_CodePointsString_IsParsed(string text, string expected)
    {
        WithCulture("en-US", () =>
        {
            var score = new ScoreViewModel { CodePointsString = text };
            var expectedValue = expected == null
                ? (decimal?)null
                : decimal.Parse(expected, CultureInfo.InvariantCulture);

            Assert.Equal(expectedValue, score.ToModel().CodePoints);
            Assert.Equal(expectedValue, score.ToDto().CodePoints);
        });
    }

    [Fact]
    public void Score_CodePoints_UseCurrentCulture()
    {
        WithCulture("de-DE", () =>
        {
            Assert.Equal("2,5", new Model.Score { CodePoints = 2.5m }.ToViewModel().CodePointsString);
            Assert.Equal(2.5m, new ScoreViewModel { CodePointsString = "2,5" }.ToModel().CodePoints);
        });
    }

    [Fact]
    public void Score_WithoutCodePoints_GivesEmptyText()
    {
        Assert.Equal(string.Empty, new Model.Score().ToViewModel().CodePointsString);
    }

    private static void WithCulture(string name, Action action)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
