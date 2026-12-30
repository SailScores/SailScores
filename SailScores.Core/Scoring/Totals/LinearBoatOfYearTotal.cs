using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Totals;

// A child series represents one division championship, not one event.
public sealed class LinearBoatOfYearTotal : ITotalRule
{
    public const string ParticipationKey = "linearParticipationCount";
    public const string PeakScoreKey = "linearPeakScore";

    public void Apply(ScoringWorkspace workspace, SeriesResults results, IEnumerable<Score> scores)
    {
        results.IsPercentSystem = true;
        results.LowerScoreWins = false;

        var divisions = results.SailedRaces.Select(ReadDivision).ToList();
        foreach (var competitor in results.Competitors)
        {
            ScoreCompetitor(competitor, results.Results[competitor], divisions);
        }
    }

    // A division championship and its boats' scores. Throws when it can't be used for BOTY.
    private static Division ReadDivision(Race race)
    {
        if (race is not SeriesAsRace division || division.RollupMode != SummaryRollupMode.ChildScoreAsRace)
        {
            throw new InvalidOperationException(
                "BOTY requires a summary series using child division championship scores.");
        }
        var child = division.ChildResults;
        if (child == null || !Systems.LinearHighPoint.IsLinear(child.CalculatorType)
            || child.CalculatedScores == null)
        {
            throw new InvalidOperationException(
                $"Recalculate division '{division.Name}' with the Linear High Point scoring system before BOTY.");
        }
        var entries = child.CalculatedScores.ToList();
        if (entries.Any(s => !s.PointsPossible.HasValue || !s.PointsEarned.HasValue)
            || entries.Select(s => s.PointsPossible).Distinct().Count() > 1)
        {
            throw new InvalidOperationException(
                $"Division '{division.Name}' does not have a shared points-possible denominator.");
        }
        return new Division(division, entries.ToDictionary(s => s.CompetitorId));
    }

    private static void ScoreCompetitor(Competitor competitor, SeriesCompetitorResults standing,
        List<Division> divisions)
    {
        var found = RankedDivisions(competitor, standing, divisions);
        if (found.Count > 1)
        {
            throw new InvalidOperationException(
                $"Competitor '{competitor}' is ranked in more than one BOTY division.");
        }
        if (found.Count == 0 || found[0].Score.PointsPossible == 0m)
        {
            standing.TotalScore = null;
            if (found.Count > 0)
            {
                standing.CalculatedScores[found[0].Race].ScoreValue = null;
            }
            return;
        }

        var (race, childScore) = found[0];
        if (childScore.PointsPossible < 0m
            || childScore.ColumnValues?.GetValueOrDefault(ParticipationKey)?.Value is not decimal participation
            || childScore.ColumnValues.GetValueOrDefault(PeakScoreKey)?.Value is not decimal peak)
        {
            throw new InvalidOperationException(
                $"Division '{race.Name}' lacks BOTY scoring details. Recalculate its championship.");
        }

        var percent = childScore.PointsEarned.Value * 100m / childScore.PointsPossible.Value;
        standing.TotalScore = percent;
        standing.PointsEarned = childScore.PointsEarned;
        standing.PointsPossible = childScore.PointsPossible;
        standing.ColumnValues[ParticipationKey] = new ScoringColumnValue { Value = participation };
        standing.ColumnValues[PeakScoreKey] = new ScoringColumnValue { Value = peak };
        standing.CalculatedScores[race].ScoreValue = percent;
        standing.CalculatedScores[race].PerfectScoreValue = 100m;
    }

    // The divisions the boat is ranked in. Clears its score in the others.
    private static List<(SeriesAsRace Race, FlatSeriesScore Score)> RankedDivisions(Competitor competitor,
        SeriesCompetitorResults standing, List<Division> divisions)
    {
        var found = new List<(SeriesAsRace Race, FlatSeriesScore Score)>();
        foreach (var (division, entries) in divisions)
        {
            if (entries.TryGetValue(competitor.Id, out var score) && score.Rank.HasValue)
            {
                found.Add((division, score));
            }
            else if (standing.CalculatedScores.TryGetValue(division, out var missing))
            {
                missing.ScoreValue = null;
            }
        }
        return found;
    }

    private sealed record Division(SeriesAsRace Race, Dictionary<Guid, FlatSeriesScore> Entries);
}
