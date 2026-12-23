using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;
using SailScores.Core.Scoring.Systems;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

public class LinearBoatOfYearTests
{
    private static readonly ScoringWorkspace Workspace = new()
    {
        System = new ScoringSystem { CalculatorType = ScoringCalculatorType.VarcLinearHighPoint }
    };

    [Fact]
    public void Apply_DivisionsHaveDifferentCeilings_NormalizesEachBoatAgainstItsDivision()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var b = new Competitor { Id = Guid.NewGuid(), Name = "B" };
        var x = Division("X", Entry(a, 630m, 700m, 9m, 100m));
        var y = Division("Y", Entry(b, 540m, 600m, 6m, 98m));
        var results = Results([a, b], [x, y]);

        new LinearBoatOfYearTotal().Apply(Workspace, results, []);

        Assert.Equal(90m, results.Results[a].TotalScore);
        Assert.Equal(90m, results.Results[b].TotalScore);
        Assert.Equal(700m, results.Results[a].PointsPossible);
        Assert.Equal(600m, results.Results[b].PointsPossible);
        Assert.Null(results.Results[a].CalculatedScores[y].ScoreValue);
        Assert.True(new LinearBoatOfYearTieBreak().Compare(Workspace, results.Results[a], results.Results[b]) < 0);
    }

    [Fact]
    public void CalculateResults_DivisionChildren_RanksNormalizedScoresAndBreaksTies()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var b = new Competitor { Id = Guid.NewGuid(), Name = "B" };
        var x = Division("X", Entry(a, 630m, 700m, 9m, 100m));
        var y = Division("Y", Entry(b, 540m, 600m, 6m, 98m));
        x.Scores.Single().Competitor = a;
        y.Scores.Single().Competitor = b;
        var system = new ScoringSystem
        {
            CalculatorType = Workspace.System.CalculatorType,
            EffectiveSettings = new ScoringSystemSettings { NormalizeDivisionChampionships = true },
            ScoreCodes = [new ScoreCode { Name = "DNC", Formula = "FIX", FormulaValue = 0m }]
        };
        var recipe = LinearHighPoint.Varc(system);
        Assert.IsType<LinearBoatOfYearTotal>(recipe.Total);
        Assert.Empty(recipe.Adjustments);
        Assert.Empty(recipe.Discards);
        var series = new Series { Races = [x, y], Competitors = [a, b] };

        var results = new ScoringPipeline(system, recipe).CalculateResults(series);

        Assert.Equal(90m, results.Results[a].TotalScore);
        Assert.Equal(90m, results.Results[b].TotalScore);
        Assert.Equal(1, results.Results[a].Rank);
        Assert.Equal(2, results.Results[b].Rank);
    }

    [Fact]
    public void Compare_EqualTotalsAndParticipation_UsesBestCountedEvent()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var b = new Competitor { Id = Guid.NewGuid(), Name = "B" };
        var division = Division("X", Entry(a, 630m, 700m, 7m, 100m), Entry(b, 630m, 700m, 7m, 97m));
        var results = Results([a, b], [division]);
        new LinearBoatOfYearTotal().Apply(Workspace, results, []);

        Assert.True(new LinearBoatOfYearTieBreak().Compare(Workspace, results.Results[a], results.Results[b]) < 0);
    }

    [Theory]
    [InlineData(ScoringCalculatorType.LinearHighPoint, false)]
    [InlineData(ScoringCalculatorType.VarcLinearHighPoint, false)]
    [InlineData(ScoringCalculatorType.TopXHighPoint, true)]
    public void Apply_DivisionCalculator_OnlyLinearHighPointAccepted(ScoringCalculatorType type, bool rejected)
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var results = Results([a], [Division("X", type, Entry(a, 630m, 700m, 7m, 100m))]);

        var error = Record.Exception(() => new LinearBoatOfYearTotal().Apply(Workspace, results, []));

        Assert.Equal(rejected, error is InvalidOperationException);
    }

    [Fact]
    public void Apply_DivisionHasInconsistentDenominators_RejectsResults()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var b = new Competitor { Id = Guid.NewGuid(), Name = "B" };
        var division = Division("X", Entry(a, 630m, 700m, 7m, 100m), Entry(b, 540m, 600m, 7m, 97m));
        var results = Results([a, b], [division]);

        Assert.Throws<InvalidOperationException>(() => new LinearBoatOfYearTotal().Apply(Workspace, results, []));
    }

    [Fact]
    public void Apply_CompetitorAppearsInTwoDivisions_RejectsAmbiguousResult()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var x = Division("X", Entry(a, 630m, 700m, 7m, 100m));
        var y = Division("Y", Entry(a, 540m, 600m, 6m, 98m));
        var results = Results([a], [x, y]);

        Assert.Throws<InvalidOperationException>(() => new LinearBoatOfYearTotal().Apply(Workspace, results, []));
    }

    [Fact]
    public void Apply_NoEligibleEvents_LeavesBoatUnranked()
    {
        var a = new Competitor { Id = Guid.NewGuid(), Name = "A" };
        var division = Division("X", Entry(a, 0m, 0m, 0m, 0m));
        var results = Results([a], [division]);

        new LinearBoatOfYearTotal().Apply(Workspace, results, []);

        Assert.Null(results.Results[a].TotalScore);
    }

    [Fact]
    public void SeriesAsRace_ChildIsSummary_UsesSavedEventDatesAndState()
    {
        var series = new Series
        {
            Id = Guid.NewGuid(),
            Type = SeriesType.Summary,
            Season = new Season { UrlName = "season" },
            Races = []
        };
        var firstDate = new DateTime(2026, 3, 1);
        var lastDate = new DateTime(2026, 9, 1);
        var child = new SeriesAsRace(series, new FlatResults
        {
            Races = [
                new FlatRace { Date = firstDate, State = RaceState.Raced },
                new FlatRace { Date = lastDate, State = RaceState.Raced }
            ]
        }, SummaryRollupMode.ChildScoreAsRace);

        Assert.Equal(RaceState.Raced, child.State);
        Assert.Equal(firstDate, child.StartDate);
        Assert.Equal(lastDate, child.EndDate);
    }

    private static FlatSeriesScore Entry(Competitor competitor, decimal earned, decimal possible,
        decimal participation, decimal peak) => new()
    {
        CompetitorId = competitor.Id,
        Rank = 1,
        PointsEarned = earned,
        PointsPossible = possible,
        TotalScore = earned,
        ColumnValues = new Dictionary<string, ScoringColumnValue>
        {
            [LinearBoatOfYearTotal.ParticipationKey] = new() { Value = participation },
            [LinearBoatOfYearTotal.PeakScoreKey] = new() { Value = peak }
        }
    };

    // Division championships are scored with the general Linear High Point system.
    private static SeriesAsRace Division(string name, params FlatSeriesScore[] scores) =>
        Division(name, ScoringCalculatorType.LinearHighPoint, scores);

    private static SeriesAsRace Division(string name, ScoringCalculatorType type, params FlatSeriesScore[] scores)
    {
        var series = new Series
        {
            Id = Guid.NewGuid(),
            Name = name,
            Season = new Season { UrlName = "season" },
            Races = [new Race { Date = new DateTime(2026, 1, 1), State = RaceState.Raced }]
        };
        return new SeriesAsRace(series, new FlatResults
        {
            CalculatorType = type,
            CalculatedScores = scores
        }, SummaryRollupMode.ChildScoreAsRace);
    }

    private static SeriesResults Results(Competitor[] competitors, SeriesAsRace[] divisions) => new()
    {
        Competitors = competitors,
        Races = divisions.Cast<Race>().ToList(),
        Results = competitors.ToDictionary(c => c, c => new SeriesCompetitorResults
        {
            Competitor = c,
            CalculatedScores = divisions.ToDictionary(r => (Race)r, r => new CalculatedScore
            {
                RawScore = new Score { Race = r, CompetitorId = c.Id },
                ScoreValue = 0m
            })
        })
    };
}
