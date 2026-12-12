using System;
using System.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.ShareStories;
using SailScores.Web.Services.ShareStories.Checks;
using Xunit;
using static SailScores.Test.Unit.Web.Services.ShareStories.StoryTestUtilities;

namespace SailScores.Test.Unit.Web.Services.ShareStories;

public class ShareStoryCheckTests
{
    private static ShareStoryContext Context(
        Series series,
        bool namesHidden = false,
        ShareStoryKind kind = ShareStoryKind.Series,
        ColumnVisibility sailNumbers = ColumnVisibility.Always,
        DateOnly? today = null)
    {
        var table = new ResultsTableViewModel
        {
            Results = series.FlatResults,
            SailNumberVisibility = sailNumbers
        };
        return new ShareStoryContext(
            series.FlatResults,
            new CompetitorLabeler(table, namesHidden, MakeLocalizer()),
            kind,
            today ?? Today);
    }

    private static readonly CleanSweepCheck CleanSweep = new(MakeLocalizer());
    private static readonly NewFirstPlaceCheck NewFirstPlace = new(MakeLocalizer());
    private static readonly TiedForFirstCheck TiedForFirst = new(MakeLocalizer());
    private static readonly CloseAtTopCheck CloseAtTop = new(MakeLocalizer());
    private static readonly RaceWinnersCheck RaceWinners = new(MakeLocalizer());
    private static readonly DiscardsDecidedCheck DiscardsDecided = new(MakeLocalizer());
    private static readonly ConsistentFirstCheck ConsistentFirst = new(MakeLocalizer());
    private static readonly DominantFirstCheck DominantFirst = new(MakeLocalizer());
    private static readonly MixedConditionsCheck MixedConditions =
        new(MakeLocalizer(), new ConversionService(NullLogger<ConversionService>.Instance));
    private static readonly WindCheck Wind =
        new(MakeLocalizer(), new ConversionService(NullLogger<ConversionService>.Instance));

    // Three races Ana wins.
    private static StorySeries Sweep() =>
        new StorySeries("Ana", "Ben", "Cy").Race("Ana Ben Cy").Race("Ana Cy Ben").Race("Ana Ben Cy");

    [Fact]
    public void CleanSweep_OneBoatWonEveryRace_NamesIt()
    {
        var story = CleanSweep.Check(Context(Sweep().Build()));

        Assert.Equal("Ana won all 3 races", story.Text);
        Assert.Equal(CleanSweepCheck.Strength, story.Strength);
    }

    [Fact]
    public void CleanSweep_NamesHidden_UsesSailNumber()
    {
        Assert.Equal("#101 won all 3 races", CleanSweep.Check(Context(Sweep().Build(), namesHidden: true)).Text);
    }

    [Fact]
    public void CleanSweep_NamesHiddenAndNoSailNumber_SaysOneBoat()
    {
        var builder = Sweep();
        var series = builder.Build();
        builder.Competitor("Ana").SailNumber = " ";

        Assert.Equal("One boat won all 3 races", CleanSweep.Check(Context(series, namesHidden: true)).Text);
    }

    [Fact]
    public void CleanSweep_NamesHiddenAndPageHidesSailNumbers_SaysOneBoat()
    {
        var story = CleanSweep.Check(Context(Sweep().Build(), namesHidden: true, sailNumbers: ColumnVisibility.Hidden));

        Assert.Equal("One boat won all 3 races", story.Text);
    }

    [Fact]
    public void CleanSweep_TwoRaces_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben").Race("Ana Ben").Race("Ana Ben").Build();

        Assert.Null(CleanSweep.Check(Context(series)));
    }

    [Fact]
    public void CleanSweep_WinScoredWithCode_DoesNotCount()
    {
        var series = new StorySeries("Ana", "Ben").Race("Ana Ben").Race("Ana Ben").Race("Ben Ana:DSQ").Build();

        Assert.Null(CleanSweep.Check(Context(series)));
    }

    [Fact]
    public void TiedForFirst_TwoRankedFirst_NamesBoth()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di", "Ed").Race("Ana Ben Cy Di Ed").Race("Ben Ana Cy Di Ed").Build();

        var story = TiedForFirst.Check(Context(series));

        Assert.Equal("Ana and Ben tied for first after 2 races", story.Text);
    }

    [Fact]
    public void TiedForFirst_NamesHiddenAndNoSailNumbers_CountsBoats()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di", "Ed").Race("Ana Ben Cy Di Ed").Race("Ben Ana Cy Di Ed").Build();

        var story = TiedForFirst.Check(Context(series, namesHidden: true, sailNumbers: ColumnVisibility.Hidden));

        Assert.Equal("2 boats tied for first after 2 races", story.Text);
    }

    [Fact]
    public void TiedForFirst_FourBoatsAfterTwoRaces_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di").Race("Ana Ben Cy Di").Race("Ben Ana Cy Di").Build();

        Assert.Null(TiedForFirst.Check(Context(series)));
    }

    [Fact]
    public void TiedForFirst_FourBoatsAfterThreeRaces_NamesBoth()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ana Ben Di Cy").Race("Ben Cy Ana Di").Race("Cy Ana Ben Di")
            .Build();

        Assert.Equal("Ana and Ben tied for first after 3 races", TiedForFirst.Check(Context(series)).Text);
    }

    [Fact]
    public void TiedForFirst_OneFirst_IsNoStory()
    {
        Assert.Null(TiedForFirst.Check(Context(Sweep().Build())));
    }

    [Fact]
    public void CloseAtTop_LevelOnPointsButRanked_SaysTieBreak()
    {
        var series = new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy")
            .Standing("Ana", 1, 5).Standing("Ben", 2, 5)
            .Build();

        var story = CloseAtTop.Check(Context(series));

        Assert.Equal("Ana first on the tie-break after 3 races", story.Text);
        Assert.Equal(CloseAtTopCheck.TieBreakStrength, story.Strength);
    }

    [Fact]
    public void CloseAtTop_OnePointApart_GivesMargin()
    {
        var series = new StorySeries("Ana", "Ben", "Cy").Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy").Build();

        Assert.Equal("Ana first by 1 pt after 3 races", CloseAtTop.Check(Context(series)).Text);
    }

    [Fact]
    public void CloseAtTop_HalfPointNamesHiddenNoSailNumbers_GivesMarginOnly()
    {
        var series = new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy")
            .Standing("Ana", 1, 4.5m)
            .Build();

        var story = CloseAtTop.Check(Context(series, namesHidden: true, sailNumbers: ColumnVisibility.Hidden));

        Assert.Equal($"{0.5m:0.##} pts between first and second after 3 races", story.Text);
    }

    [Fact]
    public void CloseAtTop_ClearMargin_IsNoStory()
    {
        Assert.Null(CloseAtTop.Check(Context(Sweep().Build())));
    }

    [Fact]
    public void CloseAtTop_PercentSystem_IsNoStory()
    {
        var builder = new StorySeries("Ana", "Ben", "Cy").Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy");
        builder.IsPercentSystem = true;

        Assert.Null(CloseAtTop.Check(Context(builder.Build())));
    }

    private static Series NewLeader(DateOnly lastRace) =>
        new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Cy Ana").Race("Ben Cy Ana")
            .Trend("Ben", 1)
            .EndingOn(lastRace)
            .Build();

    [Fact]
    public void NewFirstPlace_RecentChange_IsStrongest()
    {
        var story = NewFirstPlace.Check(Context(NewLeader(Today.AddDays(-2))));

        Assert.Equal("Ben up to first after 3 races", story.Text);
        Assert.Equal(NewFirstPlaceCheck.FreshStrength, story.Strength);
    }

    [Fact]
    public void NewFirstPlace_OneWeekOld_IsWeaker()
    {
        var story = NewFirstPlace.Check(Context(NewLeader(Today.AddDays(-7))));

        Assert.Equal(NewFirstPlaceCheck.FreshStrength - 3 * NewFirstPlaceCheck.StrengthLostPerDay, story.Strength);
    }

    [Fact]
    public void NewFirstPlace_ThreeWeeksOld_IsNoStory()
    {
        Assert.Null(NewFirstPlace.Check(Context(NewLeader(Today.AddDays(-21)))));
    }

    [Fact]
    public void NewFirstPlace_Regatta_IsNoStory()
    {
        Assert.Null(NewFirstPlace.Check(Context(NewLeader(Today), kind: ShareStoryKind.Regatta)));
    }

    [Fact]
    public void NewFirstPlace_NoTrend_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben").Race("Ana Ben").EndingOn(Today).Build();

        Assert.Null(NewFirstPlace.Check(Context(series)));
    }

    // A series of boatCount boats where the boats named by winners win the races in turn.
    private static Series Winners(int boatCount, params int[] winners)
    {
        var names = Enumerable.Range(1, boatCount).Select(i => $"B{i}").ToArray();
        var builder = new StorySeries(names);
        foreach (var winner in winners)
        {
            builder.Race(string.Join(' ', names.Skip(winner - 1).Concat(names.Take(winner - 1))));
        }
        return builder.Build();
    }

    [Fact]
    public void RaceWinners_MoreBoatsThanRaces_CountsWinnersAgainstRaces()
    {
        var story = RaceWinners.Check(Context(Winners(6, 1, 2, 3, 4, 1)));

        Assert.Equal("4 different race winners in 5 races", story.Text);
        Assert.Equal(46, story.Strength);
    }

    [Fact]
    public void RaceWinners_EveryRaceADifferentWinner_IsStrongest()
    {
        var story = RaceWinners.Check(Context(Winners(6, 1, 2, 3, 4, 5)));

        Assert.Equal("5 different race winners in 5 races", story.Text);
        Assert.Equal(RaceWinnersCheck.MaximumStrength, story.Strength);
    }

    [Fact]
    public void RaceWinners_LongSeries_CountsWinnersAgainstBoats()
    {
        // 7 of 12 boats won in 18 races: too few for the races, but many for the fleet.
        var story = RaceWinners.Check(Context(Winners(12, 1, 2, 3, 4, 5, 6, 7, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1)));

        Assert.Equal("7 of 12 boats won a race in 18 races", story.Text);
        Assert.Equal(42, story.Strength);
    }

    [Fact]
    public void RaceWinners_EveryBoatWon_SaysAll()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ana Ben Cy Di").Race("Ben Ana Cy Di").Race("Cy Ana Ben Di").Race("Di Ana Ben Cy").Race("Ana Ben Cy Di")
            .Build();

        Assert.Equal("All 4 boats won a race in 5 races", RaceWinners.Check(Context(series)).Text);
    }

    [Fact]
    public void RaceWinners_BoatNeverFinished_IsNotCounted()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di", "Ed")
            .Race("Ana Ben Cy Di Ed:DNC").Race("Ben Ana Cy Di Ed:DNC").Race("Cy Ana Ben Di Ed:DNC")
            .Race("Di Ana Ben Cy Ed:DNC").Race("Ana Ben Cy Di Ed:DNC").Race("Ana Ben Cy Di Ed:DNC")
            .Build();

        Assert.Equal("All 4 boats won a race in 6 races", RaceWinners.Check(Context(series)).Text);
    }

    [Fact]
    public void RaceWinners_BigFleetNoBoatWonMuch_SaysSo()
    {
        // 9 winners in 20 races is too few for a fleet of 30, but no one won more than 3.
        var story = RaceWinners.Check(Context(
            Winners(30, 1, 1, 1, 2, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9)));

        Assert.Equal("No boat won more than 3 of 20 races", story.Text);
        Assert.Equal(RaceWinnersCheck.NoDominantBoatStrength, story.Strength);
    }

    [Fact]
    public void RaceWinners_BothStories_TellsStronger()
    {
        // 10 of 12 boats won (47) beats no boat winning more than 2 of 20 (45).
        var story = RaceWinners.Check(Context(
            Winners(12, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10)));

        Assert.Equal("10 of 12 boats won a race in 20 races", story.Text);
    }

    [Fact]
    public void RaceWinners_OneBoatWonMany_IsNoStory()
    {
        Assert.Null(RaceWinners.Check(Context(
            Winners(30, 1, 1, 1, 1, 1, 1, 1, 1, 2, 3, 4, 5, 1, 1, 1, 1, 1, 1, 1, 1))));
    }

    [Fact]
    public void RaceWinners_FewWinners_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Cy Ana Ben").Race("Ana Ben Cy").Race("Ana Ben Cy")
            .Build();

        Assert.Null(RaceWinners.Check(Context(series)));
    }

    private static Series Windy(decimal? first, decimal? second, decimal? gust = null) =>
        new StorySeries("Ana", "Ben").Race("Ana Ben", first, gust).Race("Ben Ana", second, gust).Build();

    [Fact]
    public void Wind_AllLight_GivesMaximumInKnots()
    {
        // 2.5 m/s is 4.9 knots.
        Assert.Equal("2 races sailed in light air, none over 5 kt", Wind.Check(Context(Windy(1.5m, 2.5m))).Text);
    }

    [Fact]
    public void Wind_ClubUsesMph_GivesMph()
    {
        var series = Windy(1.5m, 2.5m);
        var setUnits = typeof(FlatRace).GetProperty(nameof(FlatRace.WindSpeedUnits))!;
        foreach (var race in series.FlatResults.Races)
        {
            setUnits.SetValue(race, "MPH");
        }

        // 2.5 m/s is 5.6 mph.
        Assert.Equal("2 races sailed in light air, none over 6 mph", Wind.Check(Context(series)).Text);
    }

    [Fact]
    public void Wind_AllBreezy_GivesMinimum()
    {
        // 9 m/s is 17.5 knots.
        Assert.Equal("2 races sailed in a breeze, none under 17 kt", Wind.Check(Context(Windy(9m, 10m))).Text);
    }

    [Fact]
    public void Wind_StrongGust_GivesGust()
    {
        var story = Wind.Check(Context(Windy(5m, 6m, gust: 13.5m)));

        Assert.Equal("Gusts to 26 kt over 2 races", story.Text);
        Assert.Equal(WindCheck.GustStrength, story.Strength);
    }

    [Fact]
    public void Wind_OneRaceUnrecorded_IsNoStory()
    {
        Assert.Null(Wind.Check(Context(Windy(1.5m, null))));
    }

    [Fact]
    public void Wind_AllZero_IsNoStory()
    {
        Assert.Null(Wind.Check(Context(Windy(0m, 0m))));
    }

    [Fact]
    public void Wind_Ordinary_IsNoStory()
    {
        Assert.Null(Wind.Check(Context(Windy(4m, 5m))));
    }

    private static StorySeries DiscardsMatter() =>
        new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy")
            .Standing("Ana", 1, 5).Standing("Ben", 2, 6)
            .AllRacesTotal("Ana", 9).AllRacesTotal("Ben", 7);

    [Fact]
    public void DiscardsDecided_AnotherBoatAheadOnAllRaces_SaysDiscardsPutFirstThere()
    {
        var story = DiscardsDecided.Check(Context(DiscardsMatter().Build()));

        Assert.Equal("Discards put Ana first after 3 races", story.Text);
        Assert.Equal(DiscardsDecidedCheck.Strength, story.Strength);
    }

    [Fact]
    public void DiscardsDecided_NamesHiddenAndNoSailNumbers_SaysDiscardsDecided()
    {
        var story = DiscardsDecided.Check(
            Context(DiscardsMatter().Build(), namesHidden: true, sailNumbers: ColumnVisibility.Hidden));

        Assert.Equal("Discards decided first place after 3 races", story.Text);
    }

    [Fact]
    public void DiscardsDecided_FirstAlsoAheadOnAllRaces_IsNoStory()
    {
        var series = DiscardsMatter().AllRacesTotal("Ben", 10).Build();

        Assert.Null(DiscardsDecided.Check(Context(series)));
    }

    [Fact]
    public void DiscardsDecided_NoDiscards_IsNoStory()
    {
        Assert.Null(DiscardsDecided.Check(Context(Sweep().Build())));
    }

    [Fact]
    public void ConsistentFirst_NeverWorseThanSecond_SaysSo()
    {
        var series = new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ana Ben Cy Di").Race("Ben Ana Cy Di").Race("Ana Cy Ben Di").Race("Cy Ana Ben Di").Race("Ana Ben Cy Di")
            .Build();

        var story = ConsistentFirst.Check(Context(series));

        Assert.Equal("Ana never placed worse than 2nd in 5 races", story.Text);
        Assert.Equal(ConsistentFirstCheck.SecondStrength, story.Strength);
    }

    [Fact]
    public void ConsistentFirst_SecondInThreeBoatFleet_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Cy Ben").Race("Cy Ana Ben").Race("Ana Ben Cy")
            .Build();

        Assert.Null(ConsistentFirst.Check(Context(series)));
    }

    [Fact]
    public void ConsistentFirst_NeverWorseThanThird_IsWeaker()
    {
        var story = ConsistentFirst.Check(Context(ThirdAtWorst("Ana", "Ben", "Cy", "Di", "Ed", "Flo")));

        Assert.Equal("Ana never placed worse than 3rd in 5 races", story.Text);
        Assert.Equal(ConsistentFirstCheck.ThirdStrength, story.Strength);
    }

    [Fact]
    public void ConsistentFirst_ThirdInFiveBoatFleet_IsNoStory()
    {
        Assert.Null(ConsistentFirst.Check(Context(ThirdAtWorst("Ana", "Ben", "Cy", "Di", "Ed"))));
    }

    [Fact]
    public void ConsistentFirst_EntryThatNeverSailed_DoesNotCountTowardFleet()
    {
        // Five boats sailed; the sixth was scored DNC every race.
        var series = new StorySeries("Ana", "Ben", "Cy", "Di", "Ed", "Flo")
            .Race("Ana Ben Cy Di Ed Flo:DNC").Race("Ben Cy Ana Di Ed Flo:DNC").Race("Ana Cy Ben Di Ed Flo:DNC")
            .Race("Di Ana Ben Cy Ed Flo:DNC").Race("Ana Ben Cy Di Ed Flo:DNC")
            .Build();

        Assert.Null(ConsistentFirst.Check(Context(series)));
    }

    // Ana places 1, 3, 1, 2, 1 against the rest of the fleet.
    private static Series ThirdAtWorst(params string[] names)
    {
        var others = string.Join(' ', names.Skip(4));
        return new StorySeries(names)
            .Race($"Ana Ben Cy Di {others}").Race($"Ben Cy Ana Di {others}").Race($"Ana Cy Ben Di {others}")
            .Race($"Di Ana Ben Cy {others}").Race($"Ana Ben Cy Di {others}")
            .Build();
    }

    [Fact]
    public void ConsistentFirst_MissedARace_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Cy Ben").Race("Ben Cy Ana:DNC").Race("Ana Ben Cy")
            .Race("Ana Ben Cy")
            .Build();

        Assert.Null(ConsistentFirst.Check(Context(series)));
    }

    [Fact]
    public void ConsistentFirst_WonEveryRace_IsNoStory()
    {
        var series = new StorySeries("Ana", "Ben")
            .Race("Ana Ben").Race("Ana Ben").Race("Ana Ben").Race("Ana Ben").Race("Ana Ben")
            .Build();

        Assert.Null(ConsistentFirst.Check(Context(series)));
    }

    // Ana wins the first `wins` of `races` races in a fleet of `boats`; Ben wins the rest.
    private static Series Dominant(int races, int wins, int boats = 4)
    {
        var names = new[] { "Ana", "Ben", "Cy", "Di", "Ed" }.Take(boats).ToArray();
        var builder = new StorySeries(names);
        var others = string.Join(" ", names.Skip(2));
        for (var i = 0; i < races; i++)
        {
            builder.Race((i < wins ? "Ana Ben " : "Ben Ana ") + others);
        }
        return builder.Build();
    }

    [Fact]
    public void DominantFirst_WonMostRaces_CountsWins()
    {
        var story = DominantFirst.Check(Context(Dominant(races: 40, wins: 30)));

        Assert.Equal("Ana won 30 of 40 races", story.Text);
        Assert.Equal(65, story.Strength);
    }

    [Fact]
    public void DominantFirst_NamesHiddenAndNoSailNumbers_SaysBoatInFirst()
    {
        var story = DominantFirst.Check(Context(Dominant(races: 8, wins: 5), namesHidden: true, sailNumbers: ColumnVisibility.Hidden));

        Assert.Equal("The boat in first won 5 of 8 races", story.Text);
    }

    [Theory]
    [InlineData(25, 13, DominantFirstCheck.MinimumStrength)]
    [InlineData(40, 39, DominantFirstCheck.MaximumStrength)]
    public void DominantFirst_ShareOfWins_SetsStrength(int races, int wins, int strength)
    {
        Assert.Equal(strength, DominantFirst.Check(Context(Dominant(races, wins))).Strength);
    }

    [Fact]
    public void DominantFirst_StrengthBelowCloseAtTop()
    {
        Assert.True(DominantFirstCheck.MaximumStrength < CloseAtTopCheck.CloseStrength);
    }

    [Theory]
    [InlineData(10, 5, 4)] // half, not more than half
    [InlineData(7, 6, 4)] // too few races
    [InlineData(10, 8, 3)] // too few boats
    [InlineData(10, 10, 4)] // a clean sweep
    public void DominantFirst_NotDominant_IsNoStory(int races, int wins, int boats)
    {
        Assert.Null(DominantFirst.Check(Context(Dominant(races, wins, boats))));
    }

    // racesPerDay races a day from 2026-10-30, with the given wind speeds and directions.
    private static Series Conditions(decimal?[] speeds, decimal?[] directions, int racesPerDay = 2)
    {
        var builder = new StorySeries("Ana", "Ben");
        for (var i = 0; i < speeds.Length; i++)
        {
            builder.Race(
                i % 2 == 0 ? "Ana Ben" : "Ben Ana",
                speeds[i],
                date: new DateTime(2026, 10, 30).AddDays(i / racesPerDay),
                direction: directions[i]);
        }
        return builder.Build();
    }

    private static readonly decimal?[] VariedSpeeds = { 2.5m, 3m, 5m, 6m, 8m, 9m };
    private static readonly decimal?[] SteadySpeeds = { 5m, 5m, 5.5m, 5m, 6m, 5m };
    private static readonly decimal?[] VariedDirections = { 300m, 330m, 0m, 60m, 120m, 130m };
    private static readonly decimal?[] SteadyDirections = { 200m, 210m, 220m, 230m, 240m, 250m };
    private static readonly decimal?[] Unrecorded = new decimal?[6];

    [Fact]
    public void MixedConditions_SpeedAndDirectionVaried_GivesBoth()
    {
        var story = MixedConditions.Check(Context(Conditions(VariedSpeeds, VariedDirections)));

        // 2.5 m/s is 4.9 knots, and 9 m/s is 17.5.
        Assert.Equal("Mixed conditions over 3 days: 6 races in 4 to 18 kt, wind from NW to SE", story.Text);
        Assert.Equal(MixedConditionsCheck.SpeedAndDirectionStrength, story.Strength);
    }

    [Fact]
    public void MixedConditions_OnlySpeedVaried_GivesSpeeds()
    {
        var story = MixedConditions.Check(Context(Conditions(VariedSpeeds, SteadyDirections)));

        Assert.Equal("Mixed conditions over 3 days: 6 races in 4 to 18 kt", story.Text);
        Assert.Equal(MixedConditionsCheck.SpeedStrength, story.Strength);
    }

    [Fact]
    public void MixedConditions_OnlyDirectionVaried_GivesDirections()
    {
        var story = MixedConditions.Check(Context(Conditions(Unrecorded, VariedDirections)));

        Assert.Equal("Mixed conditions over 3 days: 6 races, wind from NW to SE", story.Text);
        Assert.Equal(MixedConditionsCheck.DirectionStrength, story.Strength);
    }

    [Fact]
    public void MixedConditions_DirectionsAcrossNorth_FindsNarrowestArc()
    {
        var directions = new decimal?[] { 300m, 340m, 20m, 60m, 30m, 10m };

        var story = MixedConditions.Check(Context(Conditions(SteadySpeeds, directions)));

        Assert.Equal("Mixed conditions over 3 days: 6 races, wind from NW to NE", story.Text);
    }

    [Fact]
    public void MixedConditions_SteadyConditions_IsNoStory()
    {
        Assert.Null(MixedConditions.Check(Context(Conditions(SteadySpeeds, SteadyDirections))));
    }

    [Fact]
    public void MixedConditions_OneDay_IsNoStory()
    {
        Assert.Null(MixedConditions.Check(Context(Conditions(VariedSpeeds, VariedDirections, racesPerDay: 6))));
    }

    [Fact]
    public void MixedConditions_SixDays_IsNoStory()
    {
        Assert.Null(MixedConditions.Check(Context(Conditions(VariedSpeeds, VariedDirections, racesPerDay: 1))));
    }

    [Fact]
    public void MixedConditions_RangeWithinLightAir_IsNoStory()
    {
        var speeds = new decimal?[] { 0.5m, 1m, 2m, 3m, 4m, 5m };

        Assert.Null(MixedConditions.Check(Context(Conditions(speeds, SteadyDirections))));
    }
}
