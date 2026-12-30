using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

public class LinearHighPointCalculatorTests
{
    private static readonly DateTime Day = new(2026, 6, 6);

    private static ScoringSystem MakeSystem(
        ScoringSystemSettings settings,
        ScoringCalculatorType type = ScoringCalculatorType.LinearHighPoint) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Linear High Point test",
        CalculatorType = type,
        DiscardPattern = "0",
        EffectiveDiscardMethod = DiscardMethod.RaceCountPattern,
        EffectiveSettings = settings,
        ScoreCodes = new List<ScoreCode>
        {
            Code("DNC", "FIX", 0m, started: false, cameToStart: false),
            Code("DNS", "FIX", 0m, started: false, cameToStart: true),
            Code("DNF", "FIN+", 1m, started: true, cameToStart: true),
            Code("MAN", "MAN", null, started: true, cameToStart: true),
            Code("FIX", "FIX", 12m, started: true, cameToStart: true),
            Code("TIE", "TIE", null, started: true, cameToStart: true)
        },
        InheritedScoreCodes = new List<ScoreCode>()
    };

    private static ScoreCode Code(string name, string formula, decimal? value, bool started, bool cameToStart) => new()
    {
        Name = name,
        Formula = formula,
        FormulaValue = value,
        Started = started,
        CameToStart = cameToStart,
        Finished = formula == "TIE",
        AdjustOtherScores = formula == "FIN+",
        Discardable = true
    };

    private static (SeriesResults Results, List<Competitor> Competitors) Score(
        ScoringSystemSettings settings,
        params string[][] eventResults) =>
        Score(MakeSystem(settings), eventResults);

    private static (SeriesResults Results, List<Competitor> Competitors) ScoreVarc(
        ScoringSystemSettings settings,
        params string[][] eventResults) =>
        Score(MakeSystem(settings, ScoringCalculatorType.VarcLinearHighPoint), eventResults);

    private static (SeriesResults Results, List<Competitor> Competitors) Score(
        ScoringSystem system,
        string[][] eventResults)
    {
        var competitors = eventResults[0]
            .Select((_, index) => new Competitor { Id = Guid.NewGuid(), Name = $"C{index}" })
            .ToList();
        var races = new List<Race>();
        for (var eventIndex = 0; eventIndex < eventResults.Length; eventIndex++)
        {
            var race = new Race
            {
                Id = Guid.NewGuid(),
                Name = $"Race {eventIndex + 1}",
                Order = 1,
                Date = Day.AddDays(eventIndex),
                State = RaceState.Raced,
                Scores = new List<Score>()
            };
            for (var competitorIndex = 0; competitorIndex < competitors.Count; competitorIndex++)
            {
                var result = eventResults[eventIndex][competitorIndex];
                if (result == null)
                {
                    continue;
                }

                var score = new Score
                {
                    Id = Guid.NewGuid(),
                    Competitor = competitors[competitorIndex],
                    CompetitorId = competitors[competitorIndex].Id,
                    Race = race,
                    RaceId = race.Id
                };
                if (int.TryParse(result, out var place))
                {
                    score.Place = place;
                }
                else if (result.Split('@') is [var code, var placeText])
                {
                    score.Code = code;
                    score.Place = int.Parse(placeText);
                }
                else if (result.Split('=') is [var pointsCode, var points])
                {
                    score.Code = pointsCode;
                    score.CodePoints = decimal.Parse(points);
                }
                else
                {
                    score.Code = result;
                }
                race.Scores.Add(score);
            }
            races.Add(race);
        }

        var series = new Series
        {
            Id = Guid.NewGuid(),
            Name = "Linear High Point test",
            Races = races,
            Competitors = competitors,
            ScoringSystem = system
        };
        var results = ScoringCalculatorRegistry.CreateCalculator(system.CalculatorType, system)
            .CalculateResults(series);
        return (results, competitors);
    }

    private static decimal? ScoreValue(SeriesResults results, Competitor competitor, int raceNumber) =>
        results.Results[competitor].CalculatedScores
            .Single(pair => pair.Key.Name == $"Race {raceNumber}").Value.ScoreValue;

    [Fact]
    public void Registration_LinearHighPoint_RequiresCountAndPositiveStep()
    {
        var system = MakeSystem(new ScoringSystemSettings());

        var errors = ScoringCalculatorRegistry.GetValidationErrors(new ScoringSystem(), system).ToList();

        Assert.Contains(errors, error => error.PropertyName == nameof(ScoringSystemSettings.ScoresToCount));
        var registration = ScoringCalculatorRegistry.Get(ScoringCalculatorType.LinearHighPoint);
        Assert.False(new ScoringCalculatorRegistration().DncCountsWhenNotDiscarded);
        Assert.True(registration.DncCountsWhenNotDiscarded);
        Assert.DoesNotContain(registration.Fields,
            field => field.PropertyName == nameof(ScoringSystemSettings.NormalizeDivisionChampionships));
        var normalRecipe = SailScores.Core.Scoring.Systems.LinearHighPoint.Create(system);
        Assert.IsType<SailScores.Core.Scoring.Totals.LinearHighPointTotals>(normalRecipe.Total);
        Assert.Single(normalRecipe.Adjustments);
        Assert.Equal(2, normalRecipe.Discards.Count);
        var generalWithSetting = SailScores.Core.Scoring.Systems.LinearHighPoint.Create(MakeSystem(
            new ScoringSystemSettings { NormalizeDivisionChampionships = true }));
        Assert.IsType<SailScores.Core.Scoring.Totals.LinearHighPointTotals>(generalWithSetting.Total);
        var varc = ScoringCalculatorRegistry.Get(ScoringCalculatorType.VarcLinearHighPoint);
        Assert.True(varc.DncCountsWhenNotDiscarded);
        Assert.Equal(
            registration.Fields.Select(f => f.PropertyName)
                .Append(nameof(ScoringSystemSettings.ReduceForSmallFleets))
                .Append(nameof(ScoringSystemSettings.NormalizeDivisionChampionships)),
            varc.Fields.Select(f => f.PropertyName));
        var varcSystem = MakeSystem(new ScoringSystemSettings { NormalizeDivisionChampionships = true });
        varcSystem.CalculatorType = ScoringCalculatorType.VarcLinearHighPoint;
        Assert.IsType<SailScores.Core.Scoring.Totals.LinearHighPointTotals>(
            SailScores.Core.Scoring.Systems.LinearHighPoint.Varc(MakeSystem(new ScoringSystemSettings())).Total);
        var botyRecipe = SailScores.Core.Scoring.Systems.LinearHighPoint.Varc(varcSystem);
        Assert.IsType<SailScores.Core.Scoring.Totals.LinearBoatOfYearTotal>(botyRecipe.Total);
        Assert.Empty(botyRecipe.Adjustments);
        Assert.Empty(botyRecipe.Discards);
        Assert.Equal(new[] { "HighestTotal", "LinearBoatOfYearTieBreak" },
            botyRecipe.Ranking.Steps.Select(step => step.GetType().Name));
        Assert.False(ScoringSystemSettings.FromJson(
            ScoringSystemSettings.ToJson(new ScoringSystemSettings { NormalizeDivisionChampionships = false }))
            .NormalizeDivisionChampionships);
        var invalidStep = MakeSystem(new ScoringSystemSettings { ScoresToCount = 3, LinearPointStep = 0 });
        Assert.Contains(
            ScoringCalculatorRegistry.GetValidationErrors(new ScoringSystem(), invalidStep),
            error => error.PropertyName == nameof(ScoringSystemSettings.LinearPointStep));
        var parent = MakeSystem(new ScoringSystemSettings { ScoresToCount = 3, LinearPointStep = 2 });
        var child = new ScoringSystem { Settings = new ScoringSystemSettings { MinimumScore = 40 } };
        Assert.Empty(ScoringCalculatorRegistry.GetValidationErrors(child, parent));
        Assert.Null(ScoringCalculatorRegistry.GetSummaryRollupError(
            SummaryRollupMode.ChildScoreAsRace, system));
    }

    [Fact]
    public void CalculateResults_ConfiguredStep_LosesThatManyPointsPerPlace()
    {
        var (results, competitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 2, LinearPointStep = 2 },
            new[] { "1", "2", "3", "4", "5" });

        Assert.Equal(100m, ScoreValue(results, competitors[0], 1));
        Assert.Equal(98m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(96m, ScoreValue(results, competitors[2], 1));
    }

    [Fact]
    public void CalculateResults_NonConsecutiveEnteredPlaces_UsesThosePlacesIncludingTies()
    {
        var (results, competitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 1, LinearPointStep = 3 },
            new[] { "1", "5", "5", "9" });

        Assert.Equal(100m, ScoreValue(results, competitors[0], 1));
        Assert.Equal(86.5m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(86.5m, ScoreValue(results, competitors[2], 1));
        Assert.Equal(76m, ScoreValue(results, competitors[3], 1));
    }

    [Fact]
    public void CalculateResults_TiedPlaces_ProvisionsAveragePointsAndSmallFleetPerfectScore()
    {
        var (results, competitors) = ScoreVarc(
            new ScoringSystemSettings
            {
                ScoresToCount = 3,
                MinimumStarters = 2,
                ReduceForSmallFleets = true,
                MinimumScore = 40
            },
            new[] { "1", "2", "2", "4" });

        Assert.Equal(99m, ScoreValue(results, competitors[0], 1));
        Assert.Equal(97.5m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(97.5m, ScoreValue(results, competitors[2], 1));
        Assert.Equal(96m, ScoreValue(results, competitors[3], 1));
        Assert.All(results.Results.Values.SelectMany(r => r.CalculatedScores.Values),
            score => Assert.Equal(99m, score.PerfectScoreValue));
    }

    [Fact]
    public void CalculateResults_GeneralSystemWithSmallFleetSetting_IgnoresIt()
    {
        var (results, competitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 1, ReduceForSmallFleets = true },
            new[] { "1", "2" });

        Assert.Equal(100m, ScoreValue(results, competitors[0], 1));
        Assert.Equal(99m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(100m, results.Results[competitors[0]].PointsPossible);
    }

    [Fact]
    public void CalculateResults_TieCode_SharesAveragePointsWithBoatAhead()
    {
        var (results, competitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 5 },
            new[] { "1", "2", "TIE@3", "4", "5" });

        Assert.Equal(98.5m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(98.5m, ScoreValue(results, competitors[2], 1));
        Assert.Equal(97m, ScoreValue(results, competitors[3], 1));
    }

    [Fact]
    public void CalculateResults_CodeScores_FloorsFixedAndManualScoresButPreservesDncDns()
    {
        var (results, competitors) = ScoreVarc(
            new ScoringSystemSettings
            {
                ScoresToCount = 5,
                MinimumScore = 40,
                ReduceForSmallFleets = true
            },
            new[] { "1", "MAN=20", "DNS", "DNC", "FIX" });

        Assert.Equal(98m, ScoreValue(results, competitors[0], 1));
        Assert.Equal(40m, ScoreValue(results, competitors[1], 1));
        Assert.Equal(0m, ScoreValue(results, competitors[2], 1));
        Assert.Equal(0m, ScoreValue(results, competitors[3], 1));
        Assert.Equal(40m, ScoreValue(results, competitors[4], 1));
    }

    [Theory]
    [InlineData(null, 12)]
    [InlineData(5, 12)]
    [InlineData(40, 40)]
    public void CalculateResults_FixedCode_UsesFixedValueUnlessBelowMinimum(int? minimum, int expected)
    {
        var (results, competitors) = ScoreVarc(
            new ScoringSystemSettings { ScoresToCount = 1, MinimumScore = minimum, ReduceForSmallFleets = true },
            new[] { "1", "FIX", "DNC" });

        Assert.Equal(expected, ScoreValue(results, competitors[1], 1));
    }

    [Fact]
    public void CalculateResults_MinimumStarters_ExcludesRaceButCountsDiscardedParticipation()
    {
        var (results, competitors) = ScoreVarc(
            new ScoringSystemSettings
            {
                ScoresToCount = 1,
                MinimumStarters = 2,
                ReduceForSmallFleets = true
            },
            new[] { "1", "2" },
            new[] { "2", "1" },
            new[] { "1", null });

        var a = results.Results[competitors[0]];
        Assert.True(a.CalculatedScores.Single(pair => pair.Key.Name == "Race 3").Value.Discard);
        Assert.Equal(97m, a.TotalScore);
        Assert.Equal(97m, a.PointsPossible);
        Assert.Equal(a.PointsPossible, results.Results[competitors[1]].PointsPossible);
        Assert.Equal(2m, a.ColumnValues["linearParticipationCount"].Value);
        Assert.Equal(97m, a.ColumnValues["linearPeakScore"].Value);
        Assert.Equal(2m, results.Results[competitors[1]].ColumnValues["linearParticipationCount"].Value);
    }

    [Fact]
    public void CalculateResults_TiedTotals_UsesCountedFirstsThenLatestCommonCountedEvent()
    {
        var (firstsResults, firstsCompetitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 2, MinimumStarters = 2 },
            new[] { "1", "2", "3" },
            new[] { "3", "2", "1" });

        Assert.Equal(firstsResults.Results[firstsCompetitors[0]].TotalScore,
            firstsResults.Results[firstsCompetitors[1]].TotalScore);
        var aRank = firstsResults.Results[firstsCompetitors[0]].Rank;
        var bRank = firstsResults.Results[firstsCompetitors[1]].Rank;
        Assert.True(aRank < bRank, $"A rank {aRank}; B rank {bRank}");

        var (headToHeadResults, headToHeadCompetitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 2, MinimumStarters = 2 },
            new[] { "1", "2" },
            new[] { "2", "1" });

        Assert.True(headToHeadResults.Results[headToHeadCompetitors[1]].Rank
            < headToHeadResults.Results[headToHeadCompetitors[0]].Rank);

        var (discardResults, discardCompetitors) = Score(
            new ScoringSystemSettings { ScoresToCount = 1, MinimumStarters = 2 },
            new[] { "1", "2" },
            new[] { "1", "2" },
            new[] { "2", "1" });

        Assert.Equal(discardResults.Results[discardCompetitors[0]].TotalScore,
            discardResults.Results[discardCompetitors[1]].TotalScore);
        Assert.Equal(discardResults.Results[discardCompetitors[0]].Rank,
            discardResults.Results[discardCompetitors[1]].Rank);
    }

    [Fact]
    public void CalculateResults_SummaryChildRankAsRace_UsesRankedParticipantsAndTies()
    {
        var settings = new ScoringSystemSettings
        {
            ScoresToCount = 1,
            MinimumStarters = 3,
            ReduceForSmallFleets = true
        };
        var system = MakeSystem(settings, ScoringCalculatorType.VarcLinearHighPoint);
        var competitors = Enumerable.Range(0, 4)
            .Select(index => new Competitor { Id = Guid.NewGuid(), Name = $"C{index}" })
            .ToList();
        var childRace = new Race { Id = Guid.NewGuid(), Date = Day, State = RaceState.Raced, Scores = [] };
        var childSeries = new Series
        {
            Id = Guid.NewGuid(),
            Season = new Season { UrlName = "season" },
            UrlName = "event",
            Races = new List<Race> { childRace }
        };
        var childResults = new FlatResults
        {
            CalculatedScores = competitors.Select((competitor, index) => new FlatSeriesScore
            {
                CompetitorId = competitor.Id,
                Rank = index < 2 ? 1 : index == 2 ? 3 : null
            }).ToList()
        };
        var eventRace = new SeriesAsRace(childSeries, childResults, SummaryRollupMode.ChildRankAsRace);
        var summary = new Series
        {
            Id = Guid.NewGuid(),
            Name = "Annual",
            Races = new List<Race> { eventRace },
            Competitors = competitors,
            ScoringSystem = system
        };

        var results = ScoringCalculatorRegistry.CreateCalculator(system.CalculatorType, system)
            .CalculateResults(summary);

        var eventScores = results.Results.Values
            .Select(result => result.CalculatedScores.Single().Value.ScoreValue)
            .ToList();
        Assert.Equal(new decimal?[] { 97.5m, 97.5m, 96m, 0m }, eventScores);
        Assert.Equal(new decimal?[] { 1m, 1m, 1m, 0m }, results.Results.Values
            .Select(result => result.ColumnValues["linearParticipationCount"].Value)
            .ToArray());
    }
}
