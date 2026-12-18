using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Scoring.Systems;

// Scores an SHRS series (docs/ScoringSystems/Shrs2026.md). Both stages are in one series: the
// Qualifying Series' RaceSets, then the Final Series' RaceSets, each with a heat per finals fleet
// that sailed that finals race (Gold, Silver...).
//
// The scoring pipeline (recipe Shrs2026) scores each stage on its own:
//   - the Qualifying Series, every boat (an incomplete qualifying race is left out once a finals
//     race has results: "the last race of the Qualifying Series for which all heats were
//     completed");
//   - each finals fleet, its own boats and heats only, so its discards and averages are its own
//     and its codes count its own heat (5.1, 5.2, 5.4, 5.6).
// Then the event: a boat's score is its qualifying score plus its finals score (5.5); Gold ranks
// before Silver and so on; equal scores by the SHRS tie-break (5.7, ShrsTies). Until a finals
// race has results, the event is the Qualifying Series (1.5). A boat has no score, not DNC, in
// a finals race its fleet didn't sail (4.5).
public sealed class ShrsCalculator : IScoringCalculator
{
    private readonly ScoringPipeline _pipeline;

    public ShrsCalculator(ScoringSystem system)
    {
        _pipeline = new ScoringPipeline(system, Shrs2026.Create(system));
    }

    public SeriesResults CalculateResults(Series series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var results = Score(series);
        AddTrend(results, series);
        return results;
    }

    public decimal? CalculateAbsentCompetitorScore(Series series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var stages = ShrsStages.Split(series);
        var qualifying = _pipeline.CalculateAbsentCompetitorScore(stages.Qualifying);
        if (!stages.FinalsStarted)
        {
            return qualifying;
        }
        var final = _pipeline.CalculateAbsentCompetitorScore(stages.Fleets[^1].Series);
        return qualifying == null && final == null ? null : (qualifying ?? 0m) + (final ?? 0m);
    }

    private SeriesResults Score(Series series)
    {
        var stages = ShrsStages.Split(series);
        var qualifying = _pipeline.CalculateResults(stages.Qualifying);
        var fleets = stages.FinalsStarted
            ? stages.Fleets.Select(f => (Fleet: f, Results: _pipeline.CalculateResults(f.Series))).ToList()
            : [];

        var finalColumns = fleets
            .SelectMany(f => f.Results.Races.OfType<RaceSetColumn>())
            .GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => Merge(g.ToList()));

        var results = new SeriesResults
        {
            Races = [.. qualifying.Races, .. finalColumns.Values.OrderBy(c => c.Number).ThenBy(c => c.Date)],
            Competitors = stages.Competitors.ToList(),
            NumberOfDiscards = qualifying.NumberOfDiscards,
            DiscardMethod = qualifying.DiscardMethod,
            LowerScoreWins = true,
            Results = new Dictionary<Competitor, SeriesCompetitorResults>(),
            ScoreCodesUsed = MergeCodes([qualifying, .. fleets.Select(f => f.Results)]),
            AppliedScoreCodeGroupSummaries = [.. new[] { qualifying }.Concat(fleets.Select(f => f.Results))
                .SelectMany(r => r.AppliedScoreCodeGroupSummaries ?? [])
                .GroupBy(s => s.Description)
                .Select(g => g.First())]
        };

        var fleetOf = new Dictionary<Competitor, (ShrsFleet Fleet, SeriesResults Results)>();
        foreach (var (fleet, fleetResults) in fleets)
        {
            foreach (var competitor in fleet.Series.Competitors)
            {
                fleetOf[competitor] = (fleet, fleetResults);
            }
        }

        foreach (var competitor in results.Competitors)
        {
            var q = qualifying.Results.GetValueOrDefault(competitor);
            var scores = new Dictionary<Race, CalculatedScore>(q?.CalculatedScores ?? []);
            var combined = new SeriesCompetitorResults
            {
                Competitor = competitor,
                CalculatedScores = scores,
                TotalScore = q?.TotalScore,
                TotalScoreIncludingDiscards = q?.TotalScoreIncludingDiscards,
                ColumnValues = new Dictionary<string, ScoringColumnValue>()
            };
            if (fleetOf.TryGetValue(competitor, out var f))
            {
                var fr = f.Results.Results.GetValueOrDefault(competitor);
                foreach (var (race, score) in fr?.CalculatedScores ?? [])
                {
                    // The results list the boat under its fleet, so a finals score doesn't
                    // repeat the fleet's name.
                    score.StartName = null;
                    scores[finalColumns.GetValueOrDefault(race.Id) ?? race] = score;
                }
                combined.TotalScore = Add(q?.TotalScore, fr?.TotalScore);
                combined.TotalScoreIncludingDiscards = Add(q?.TotalScoreIncludingDiscards, fr?.TotalScoreIncludingDiscards);
                combined.ColumnValues[Shrs2026.QualifyingKey] = new ScoringColumnValue { Value = q?.TotalScore };
                combined.ColumnValues[Shrs2026.FinalKey] = new ScoringColumnValue { Value = fr?.TotalScore };
                combined.Group = f.Fleet.Name;
            }
            results.Results[competitor] = combined;
        }

        NameColumns(results, series);
        Rank(results, fleetOf.ToDictionary(kv => kv.Key, kv => kv.Value.Fleet.Rank), stages.MultipleHeats);
        results.Competitors = results.Competitors
            .OrderBy(c => results.Results[c].Rank ?? int.MaxValue)
            .ToList();
        return results;
    }

    // The finals fleet (1 = Gold, none before the finals), then the event score, then the SHRS
    // tie-break. Boats with no score aren't ranked.
    private static void Rank(SeriesResults results, IReadOnlyDictionary<Competitor, int> fleetRank, bool multipleHeats)
    {
        var columnIndex = results.Races
            .Select((race, i) => (race, i))
            .ToDictionary(x => x.race, x => x.i + 1);
        var records = results.Results.Values.ToDictionary(
            r => r.Competitor.Id,
            r => (IReadOnlyList<ShrsRaceScore>)r.CalculatedScores
                .Where(kv => columnIndex.ContainsKey(kv.Key) && IsSailed(kv.Key))
                .Select(kv => new ShrsRaceScore(
                    columnIndex[kv.Key],
                    kv.Key is RaceSetColumn ? kv.Value.StartName : "1",
                    kv.Value.ScoreValue,
                    kv.Value.Discard))
                .ToList());

        int rank = 1;
        var groups = results.Results.Values
            .Where(r => r.TotalScore != null)
            .GroupBy(r => (Fleet: fleetRank.GetValueOrDefault(r.Competitor, 0), Total: r.TotalScore.Value))
            .OrderBy(g => g.Key.Fleet)
            .ThenBy(g => g.Key.Total);
        foreach (var group in groups)
        {
            var byId = group.ToDictionary(r => r.Competitor.Id);
            foreach (var tied in ShrsTies.Order(byId.Keys.ToList(), records, multipleHeats))
            {
                foreach (var id in tied)
                {
                    byId[id].Rank = rank;
                }
                rank += tied.Count;
            }
        }
        foreach (var unranked in results.Results.Values.Where(r => r.TotalScore == null))
        {
            unranked.Rank = null;
        }
    }

    // A RaceSet column without a name of its own is titled "Race 2" (the second qualifying race)
    // or "Final 1", whatever its number in the series.
    private static void NameColumns(SeriesResults results, Series series)
    {
        var raceSets = (series.RaceSets ?? []).Where(rs => rs != null).ToList();
        foreach (var column in results.Races.OfType<RaceSetColumn>().Where(c => String.IsNullOrWhiteSpace(c.Name)))
        {
            var raceSet = raceSets.FirstOrDefault(rs => rs.Id == (column.RaceSetId ?? column.Id));
            if (raceSet != null)
            {
                column.Name = ShrsEvent.Title(raceSets, raceSet, "Race");
            }
        }
    }

    // One column for a finals RaceSet from the fleets that sailed it.
    private static RaceSetColumn Merge(IReadOnlyList<RaceSetColumn> columns)
    {
        var first = columns[0];
        if (columns.Count == 1)
        {
            return first;
        }
        var heats = columns.SelectMany(c => c.Heats).OrderBy(h => h.StartRank ?? int.MaxValue).ToList();
        var allHeats = columns.SelectMany(c => c.AllHeats).OrderBy(h => h.StartRank ?? int.MaxValue).ToList();
        var scored = new Dictionary<Guid, RaceSetScore>();
        foreach (var column in columns)
        {
            foreach (var s in column.Result?.Scored ?? [])
            {
                int heatIndex = s.HeatIndex < column.Heats.Count ? heats.IndexOf(column.Heats[s.HeatIndex]) : s.HeatIndex;
                scored.TryAdd(s.Score.CompetitorId, new RaceSetScore
                {
                    Score = s.Score,
                    HeatIndex = heatIndex,
                    Promoted = s.Promoted,
                    PlacePoints = s.PlacePoints,
                    Place = s.Place,
                    Counts = s.Counts
                });
            }
        }
        return new RaceSetColumn(scored)
        {
            Id = first.Id,
            ClubId = first.ClubId,
            Name = first.Name,
            Date = columns.Min(c => c.Date),
            Order = first.Order,
            Fleet = first.Fleet,
            Series = first.Series,
            Season = first.Season,
            Weather = columns.Select(c => c.Weather).FirstOrDefault(w => w != null),
            State = MergedState(columns),
            RaceSetId = first.RaceSetId,
            RaceSet = first.RaceSet,
            Number = first.Number,
            HeatScoring = first.HeatScoring,
            Heats = heats,
            AllHeats = allHeats,
            Result = first.Result,
            LowestHeatCounts = first.LowestHeatCounts,
            Scores = columns.SelectMany(c => c.Scores ?? []).ToList()
        };
    }

    private static RaceState? MergedState(IReadOnlyList<RaceSetColumn> columns)
    {
        var states = columns.Select(c => c.State ?? RaceState.Raced).ToList();
        if (states.Any(s => s is RaceState.Raced or RaceState.Preliminary))
        {
            return states.All(s => s == RaceState.Raced) ? RaceState.Raced : RaceState.Preliminary;
        }
        return states.Contains(RaceState.Scheduled) ? RaceState.Scheduled : RaceState.Abandoned;
    }

    private static Dictionary<string, ScoreCodeSummary> MergeCodes(IEnumerable<SeriesResults> stageResults)
    {
        var codes = new Dictionary<string, ScoreCodeSummary>();
        foreach (var (code, summary) in stageResults.SelectMany(r => r.ScoreCodesUsed ?? []))
        {
            codes.TryAdd(code, summary);
        }
        return codes;
    }

    private static decimal? Add(decimal? a, decimal? b) => a == null && b == null ? null : (a ?? 0m) + (b ?? 0m);

    private static bool IsSailed(Race race) =>
        (race.State ?? RaceState.Raced) is RaceState.Raced or RaceState.Preliminary;

    // As ScoringPipeline: the rank before the last race (RaceSet), day or week, scored again.
    private void AddTrend(SeriesResults results, Series series)
    {
        var option = series.TrendOption ?? TrendOption.None;
        if (option == TrendOption.None)
        {
            return;
        }
        var races = (series.Races ?? []).Where(r => r != null).ToList();
        var sailed = races.Where(IsSailed).ToList();
        if (sailed.Count == 0)
        {
            return;
        }
        List<Race> earlier;
        if (option == TrendOption.PreviousRace)
        {
            var last = sailed
                .OrderBy(r => r.Date)
                .ThenBy(r => RaceSetNumber(series, r))
                .ThenBy(r => r.Order)
                .Last();
            earlier = races.Where(r => last.RaceSetId != null ? r.RaceSetId != last.RaceSetId : r.Id != last.Id).ToList();
        }
        else
        {
            var lastDate = sailed.Max(r => r.Date) ?? DateTime.Today;
            var days = option == TrendOption.PreviousWeek ? 7 : 1;
            earlier = races.Where(r => r.Date == null || r.Date <= lastDate.AddDays(-days)).ToList();
        }
        if (!earlier.Any(IsSailed))
        {
            return;
        }
        var before = series.ShallowCopy();
        before.Races = earlier;
        before.TrendOption = TrendOption.None;
        var old = Score(before);
        int maxOldRank = old.Results.Values.Max(v => v.Rank) ?? 0;
        foreach (var competitor in results.Competitors)
        {
            var now = results.Results[competitor];
            if (now?.Rank == null)
            {
                continue;
            }
            int oldRank = old.Results.GetValueOrDefault(competitor)?.Rank ?? maxOldRank + 1;
            now.Trend = oldRank - now.Rank;
        }
    }

    private static int RaceSetNumber(Series series, Race race) =>
        race.RaceSetId is Guid id
            ? series.RaceSets?.FirstOrDefault(rs => rs.Id == id)?.Number ?? 0
            : 0;
}

// A finals fleet: its rank (1 = Gold), name, and its boats and heats as a series to score.
internal sealed class ShrsFleet
{
    public int Rank { get; init; }
    public string Name { get; init; }
    public Series Series { get; init; }
}

// An SHRS series split into its stages for scoring.
internal sealed class ShrsStages
{
    public IReadOnlyList<Competitor> Competitors { get; init; } = [];

    // The Qualifying Series, every boat.
    public Series Qualifying { get; init; }

    // The finals fleets, Gold first.
    public IReadOnlyList<ShrsFleet> Fleets { get; init; } = [];

    // A finals heat that counts has a result.
    public bool FinalsStarted { get; init; }

    // A qualifying race had more than one heat, or there are finals fleets.
    public bool MultipleHeats { get; init; }

    // The series' boats, or when it lists none the boats with a result.
    private static List<Competitor> CompetitorsOf(Series series, List<Race> races) =>
        series.Competitors?.Count > 0
            ? series.Competitors.ToList()
            : races.SelectMany(r => r.Scores ?? [])
                .Where(s => s?.Competitor != null && s.Competitor.Id != Guid.Empty)
                .Select(s => s.Competitor)
                .GroupBy(c => c.Id)
                .Select(g => g.First())
                .ToList();

    // Once finals have started, results are taken at the last qualifying race in which every
    // heat was completed.
    private static List<Race> CompletedQualifying(List<Race> qualifyingRaces)
    {
        var incomplete = qualifyingRaces
            .Where(r => r.RaceSetId != null)
            .GroupBy(r => r.RaceSetId.Value)
            .Where(g => g.Any(h => !Counts(h) || (h.Scores?.Count ?? 0) == 0))
            .Select(g => g.Key)
            .ToHashSet();
        return qualifyingRaces.Where(r => r.RaceSetId is not Guid id || !incomplete.Contains(id)).ToList();
    }

    // The finals fleets, Gold first, each with its boats and heats.
    private static List<ShrsFleet> FinalsFleets(
        Series series,
        List<Race> finalHeats,
        List<Competitor> competitors,
        Dictionary<Guid, RaceSet> raceSets)
    {
        var fleetHeats = finalHeats
            .GroupBy(h => (h.StartName ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Min(h => h.StartRank ?? int.MaxValue))
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // A boat is in the fleet it has most finals results in, the better fleet of equals;
        // a boat with none (withdrawn, say) is in the lowest fleet (4.2).
        var fleetOf = competitors.ToDictionary(c => c.Id, c => FleetIndex(c.Id, fleetHeats));
        var fleets = new List<ShrsFleet>();
        for (int i = 0; i < fleetHeats.Count; i++)
        {
            var members = competitors.Where(c => fleetOf[c.Id] == i).ToList();
            fleets.Add(new ShrsFleet
            {
                Rank = i + 1,
                Name = fleetHeats[i].Key,
                Series = Copy(series, fleetHeats[i].ToList(), members, raceSets)
            });
        }
        return fleets;
    }

    private static int FleetIndex(Guid competitorId, List<IGrouping<string, Race>> fleetHeats)
    {
        var counts = fleetHeats
            .Select((g, i) => (Index: i, Count: g.Count(h => h.Scores?.Any(s => s?.CompetitorId == competitorId) == true)))
            .Where(x => x.Count > 0)
            .OrderByDescending(x => x.Count)
            .ThenBy(x => x.Index)
            .ToList();
        return counts.Count > 0 ? counts[0].Index : fleetHeats.Count - 1;
    }

    public static ShrsStages Split(Series series)
    {
        var races = (series.Races ?? []).Where(r => r != null).ToList();
        var raceSets = (series.RaceSets ?? []).Where(rs => rs != null)
            .GroupBy(rs => rs.Id)
            .ToDictionary(g => g.Key, g => g.First());
        var competitors = CompetitorsOf(series, races);

        bool IsFinal(Race r) => r.RaceSetId is Guid id && raceSets.GetValueOrDefault(id)?.Settings?.IsFinal == true;
        var finalHeats = races.Where(IsFinal).ToList();
        var qualifyingRaces = races.Where(r => !IsFinal(r)).ToList();
        bool finalsStarted = finalHeats.Any(h => Counts(h) && (h.Scores?.Count ?? 0) > 0);

        if (finalsStarted)
        {
            qualifyingRaces = CompletedQualifying(qualifyingRaces);
        }

        var qualifying = Copy(series, qualifyingRaces, competitors, raceSets);

        var fleets = finalsStarted
            ? FinalsFleets(series, finalHeats, competitors, raceSets)
            : new List<ShrsFleet>();

        bool multipleHeats = fleets.Count > 0 || qualifyingRaces
            .Where(r => r.RaceSetId != null)
            .GroupBy(r => r.RaceSetId)
            .Any(g => g.Count() > 1);

        return new ShrsStages
        {
            Competitors = competitors,
            Qualifying = qualifying,
            Fleets = fleets,
            FinalsStarted = finalsStarted,
            MultipleHeats = multipleHeats
        };
    }

    private static bool Counts(Race heat) =>
        (heat.State ?? RaceState.Raced) is RaceState.Raced or RaceState.Preliminary;

    // The series with only these races and competitors; its RaceSets' heats scored separately
    // whatever is stored (every SHRS race is). The series passed in isn't changed.
    private static Series Copy(Series series, List<Race> races, List<Competitor> competitors,
        IReadOnlyDictionary<Guid, RaceSet> raceSets)
    {
        var ids = races.Where(r => r.RaceSetId != null).Select(r => r.RaceSetId.Value).ToHashSet();
        var copy = series.ShallowCopy();
        copy.Races = races;
        copy.Competitors = competitors;
        copy.TrendOption = TrendOption.None;
        copy.RaceSets = raceSets.Values
            .Where(rs => ids.Contains(rs.Id))
            .Select(rs => new RaceSet
            {
                Id = rs.Id,
                ClubId = rs.ClubId,
                SeriesId = rs.SeriesId,
                Number = rs.Number,
                Name = rs.Name,
                Races = rs.Races,
                Settings = new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = rs.Settings?.Stage }
            })
            .ToList();
        return copy;
    }
}
