using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;

namespace SailScores.Core.Scoring.RaceSets;

// Turns each RaceSet's heats into one column of the series (a RaceSetColumn), so the rest of
// the scoring run scores RaceSets as races. A recipe that scores RaceSets sets
// ScoringRecipe.RaceSets; without one, heats are scored as ordinary races.
//
// For each RaceSet, RaceSetScorer finds every boat's scored result (in the highest heat it
// sailed) and its place in the order of finishing places. The column's score for the boat is
// a copy of that result, with:
//   - the place in the RaceSet's order of finishing places (run on, counting on from the
//     heats above);
//   - those place's points as a preset score, for a result with no code or a code with no
//     formula (TIE), so no other step rescores it;
//   - a code scored by its formula as usual, reading the boat's heat counts (HEAT+,
//     HEAT+ LOW, EVT+).
// A boat with no result in a RaceSet is scored by the default code (DNC) as if in the lowest
// heat, and counts among that heat's scheduled boats. Races that aren't in a RaceSet stay as they are.
public sealed class RaceSetCombining
{
    // A summary series with its child series' races (SummaryRollupMode.ChildRaces) takes one
    // result per RaceSet from them, whatever its own scoring system (decided 2026-11-21).
    public static readonly RaceSetCombining ForSummary = new();

    // Codes whose boats aren't scheduled to sail in their heat, so they don't count toward
    // the heat's size (HMS: WDN, 1.3).
    public IReadOnlyCollection<string> NotScheduledCodes { get; init; } = [];

    // The series with its RaceSets' heats replaced by RaceSet columns, or the series itself
    // when no race is in a RaceSet. The series passed in isn't changed.
    public Series Combine(Series series, IScoringHost host)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(host);

        var races = (series.Races ?? []).Where(r => r != null).ToList();
        if (!races.Any(r => r.RaceSetId != null))
        {
            return series;
        }

        var raceSets = (series.RaceSets ?? [])
            .Where(rs => rs != null)
            .GroupBy(rs => rs.Id)
            .ToDictionary(g => g.Key, g => g.First());
        var competitorIds = CompetitorIds(series, races);
        var codes = new Codes(host, NotScheduledCodes);

        var groups = races
            .Where(r => r.RaceSetId != null)
            .GroupBy(r => r.RaceSetId.Value)
            .Select(g => (Id: g.Key, RaceSet: raceSets.GetValueOrDefault(g.Key), Heats: g.ToList()))
            .OrderBy(g => g.RaceSet?.Number ?? int.MaxValue)
            .ThenBy(g => g.Heats.Min(h => h.Date))
            .ToList();

        var combined = races.Where(r => r.RaceSetId == null).ToList();
        for (int i = 0; i < groups.Count; i++)
        {
            var (id, raceSet, heats) = groups[i];
            combined.Add(Column(id, raceSet, raceSet?.Number ?? i + 1, heats, competitorIds, codes));
        }

        var copy = series.ShallowCopy();
        copy.Races = combined;
        return copy;
    }

    private static RaceSetColumn Column(
        Guid id,
        RaceSet raceSet,
        int number,
        IList<Race> heats,
        ISet<Guid> competitorIds,
        Codes codes)
    {
        var heatScoring = raceSet?.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(number);
        var ordered = heats
            .OrderBy(h => h.StartRank ?? int.MaxValue)
            .ThenBy(h => h.StartName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var counted = ordered.Where(Counts).ToList();

        var heatResults = counted.Select(h => new RaceSetHeat
        {
            Race = h,
            Scores = (h.Scores ?? [])
                .Where(s => s != null && competitorIds.Contains(s.CompetitorId))
                .ToList()
        }).ToList();
        // A boat in a heat still to sail (or abandoned) is recorded there, not missing.
        int recorded = ordered.SelectMany(h => h.Scores ?? [])
            .Where(s => s != null && competitorIds.Contains(s.CompetitorId))
            .Select(s => s.CompetitorId)
            .Distinct()
            .Count();
        var result = RaceSetScorer.Score(
            heatResults,
            heatScoring,
            competitorIds.Count,
            codes,
            unrecordedBoats: competitorIds.Count - recorded);

        var scored = result.Scored.ToDictionary(s => s.Score.CompetitorId);
        var column = new RaceSetColumn(scored)
        {
            Id = id,
            ClubId = raceSet?.ClubId ?? ordered[0].ClubId,
            Name = raceSet?.Name,
            Date = (counted.Count > 0 ? counted : ordered).Min(h => h.Date),
            Order = number,
            Fleet = ordered[0].Fleet,
            Series = ordered[0].Series,
            Season = ordered[0].Season,
            Weather = counted.FirstOrDefault(h => h.Weather != null)?.Weather,
            State = State(ordered, counted),
            RaceSetId = id,
            RaceSet = raceSet,
            Number = number,
            HeatScoring = heatScoring,
            Heats = counted,
            AllHeats = ordered,
            Result = result,
            LowestHeatCounts = LowestHeatCounts(result, heatScoring, competitorIds.Count),
            Scores = []
        };

        foreach (var rsScore in result.Scored)
        {
            var score = rsScore.Score.ShallowCopy();
            score.Race = column;
            score.RaceId = column.Id;
            score.Place = rsScore.Place;
            if (rsScore.PlacePoints is decimal points && codes.KeepsPlacePoints(score))
            {
                score.PresetScoreValue = points;
            }
            column.Scores.Add(score);
        }
        return column;
    }

    // The boats competing: the series' competitors, or every boat with a result.
    private static ISet<Guid> CompetitorIds(Series series, IEnumerable<Race> races) =>
        series.Competitors?.Count > 0
            ? series.Competitors.Select(c => c.Id).ToHashSet()
            : races.SelectMany(r => r.Scores ?? [])
                .Where(s => s != null && s.CompetitorId != Guid.Empty)
                .Select(s => s.CompetitorId)
                .ToHashSet();

    private static bool Counts(Race heat) =>
        (heat.State ?? RaceState.Raced) is RaceState.Raced or RaceState.Preliminary;

    // Raced once any heat counts; preliminary while a heat is preliminary or still to sail.
    private static RaceState State(IList<Race> heats, IList<Race> counted)
    {
        if (counted.Count == 0)
        {
            return heats.Any(h => h.State == RaceState.Scheduled)
                ? RaceState.Scheduled
                : RaceState.Abandoned;
        }
        return heats.Any(h => h.State is RaceState.Preliminary or RaceState.Scheduled)
            ? RaceState.Preliminary
            : RaceState.Raced;
    }

    private static HeatCounts LowestHeatCounts(RaceSetResult result, HeatScoring heatScoring, int eventBoats) =>
        result.All.Where(s => s.Counts.IsLowestHeat).Select(s => s.Counts).FirstOrDefault()
        // No results recorded in any heat: count the boats in the event.
        ?? new HeatCounts(heatScoring, HeatLast: eventBoats, LargestHeat: eventBoats, IsLowestHeat: true, eventBoats);

    // What RaceSetScorer asks about codes, answered from the scoring system's codes.
    private sealed class Codes : IRaceSetCodes
    {
        private readonly IScoringHost _host;
        private readonly HashSet<string> _notScheduled;

        public Codes(IScoringHost host, IEnumerable<string> notScheduled)
        {
            _host = host;
            _notScheduled = new HashSet<string>(notScheduled ?? [], StringComparer.OrdinalIgnoreCase);
        }

        // A place, with no code or a code that doesn't move the boats behind (RDG, TIE).
        public bool TakesPlace(Score score) =>
            (score.Place ?? 0) > 0
            && (String.IsNullOrWhiteSpace(score.Code) || !_host.AdjustsOtherScores(score));

        public bool IsTie(Score score) =>
            !String.IsNullOrWhiteSpace(score.Code) && _host.FormulaFor(score.Code) is TieFormula;

        public bool IsScheduled(Score score) =>
            String.IsNullOrWhiteSpace(score.Code) || !_notScheduled.Contains(score.Code);

        // The place's points stand: no code, or a code without a formula to score it (TIE).
        public bool KeepsPlacePoints(Score score) =>
            String.IsNullOrWhiteSpace(score.Code)
            || (_host.FormulaFor(score.Code)?.Step ?? FormulaStep.None) == FormulaStep.None;
    }
}
