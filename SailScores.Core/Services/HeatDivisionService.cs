using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Services
{
    // See IHeatDivisionService. The race before is read from the series' saved results (each
    // boat's points and heat in each RaceSet), so the series must have been scored since its
    // heats were entered; saving a heat rescores it.
    public class HeatDivisionService : IHeatDivisionService
    {
        private const string WithdrawnCode = "WDN";
        private const string DncCode = "DNC";
        private const int DefaultPromoteCount = 4;

        private readonly IRaceSetService _raceSetService;
        private readonly ISeriesService _seriesService;
        private readonly ICompetitorService _competitorService;
        private readonly IScoringService _scoringService;

        public HeatDivisionService(
            IRaceSetService raceSetService,
            ISeriesService seriesService,
            ICompetitorService competitorService,
            IScoringService scoringService)
        {
            _raceSetService = raceSetService;
            _seriesService = seriesService;
            _competitorService = competitorService;
            _scoringService = scoringService;
        }

        public async Task<HeatDivisionPlan> ProposeAsync(Guid seriesId, HeatDivisionChoices choices)
        {
            choices ??= new HeatDivisionChoices();
            var series = await _seriesService.GetOneSeriesAsync(seriesId).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The series wasn't found.");
            var raceSets = await _raceSetService.GetRaceSetsAsync(seriesId).ConfigureAwait(false) ?? [];
            var (target, from) = TargetAndFrom(raceSets);
            int targetNumber = target?.Number ?? (raceSets.Count == 0 ? 1 : raceSets.Max(rs => rs.Number) + 1);

            if (from == null)
            {
                return await ProposeSeedingAsync(series, target, targetNumber, choices).ConfigureAwait(false);
            }

            var unsailed = Heats(from).Where(h => (h.Scores?.Count ?? 0) == 0).ToList();
            if (unsailed.Count > 0)
            {
                return new HeatDivisionPlan
                {
                    SeriesId = seriesId,
                    TargetRaceSetId = target?.Id,
                    TargetNumber = targetNumber,
                    FromRaceSetId = from.Id,
                    FromNumber = from.Number,
                    Problem = $"Race {from.Number} has heats with no results yet. Enter them before "
                        + $"dividing the fleet for Race {targetNumber}."
                };
            }

            var afterSeeded = (from.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(from.Number))
                == HeatScoring.Separately;
            var heats = Heats(from);
            var results = await GetHistoricalResultsAsync(series).ConfigureAwait(false);
            var entries = await _raceSetService.GetEntriesAsync(heats.Select(h => h.Id)).ConfigureAwait(false);

            var eventBoatIds = EventBoatIds(raceSets, entries);
            var boats = await BoatsAsync(series.ClubId, eventBoatIds).ConfigureAwait(false);

            var withdrawn = WithdrawnIn(heats, entries);
            var returning = (choices.Returning ?? []).Where(withdrawn.Contains).Distinct().ToList();
            var stillWithdrawn = withdrawn.Except(returning).ToList();

            var (byHeat, candidates) = ResultsByHeat(heats, entries, ScoredIn(results, from.Id),
                eventBoatIds.Where(id => !withdrawn.Contains(id)), eventBoatIds.Count);

            var system = await _scoringService.GetScoringSystemFromCacheAsync(series).ConfigureAwait(false);
            int promote = from.Settings?.PromoteCount ?? system?.EffectiveSettings?.PromoteCount ?? DefaultPromoteCount;
            var options = ScheduleOptions(afterSeeded, eventBoatIds.Count - stillWithdrawn.Count);
            var schedule = ChooseSchedule(choices.Schedule, options, HmsSchedules.For(afterSeeded, promote));

            var order = afterSeeded
                ? HmsDivision.Race2Order(byHeat)
                : HmsDivision.RunOnOrder(byHeat, HmsDivision.EventTieBreak(HmsPromotion.Records(results, raceSets, from.Number + 1)));
            var proposal = HmsDivision.Propose(new DivisionRequest
            {
                Schedule = schedule,
                Order = order.Boats,
                Ties = order.Ties,
                Heats = choices.Heats,
                PreferredHeats = heats.Count,
                WithdrawalCandidates = candidates,
                Withdraw = choices.Withdraw,
                Returning = returning
            });

            return new HeatDivisionPlan
            {
                SeriesId = seriesId,
                TargetRaceSetId = target?.Id,
                TargetNumber = targetNumber,
                FromRaceSetId = from.Id,
                FromNumber = from.Number,
                Kind = afterSeeded ? HeatDivisionKind.AfterSeeded : HeatDivisionKind.AfterRunOn,
                Schedule = schedule,
                ScheduleOptions = options,
                FleetId = heats.FirstOrDefault()?.Fleet?.Id,
                Boats = boats,
                WithdrawalCandidates = candidates,
                Withdrawn = withdrawn,
                Returning = returning,
                Proposal = proposal,
                Problem = proposal.Problem
            };
        }

        // The event's boats: everyone with a result or an entry in the series' RaceSets.
        private static HashSet<Guid> EventBoatIds(IList<RaceSet> raceSets, IDictionary<Guid, IList<RaceEntry>> entries) =>
            raceSets
                .SelectMany(rs => rs.Races ?? [])
                .SelectMany(r => r.Scores ?? [])
                .Select(s => s.CompetitorId)
                .Concat(entries.Values.SelectMany(list => list).Select(e => e.CompetitorId))
                .ToHashSet();

        // Withdrawn: WDN in the race before, or entered as withdrawn in it.
        private static List<Guid> WithdrawnIn(List<Race> heats, IDictionary<Guid, IList<RaceEntry>> entries) =>
            heats.SelectMany(h => h.Scores ?? [])
                .Where(s => IsCode(s.Code, WithdrawnCode))
                .Select(s => s.CompetitorId)
                .Concat(entries.Values.SelectMany(list => list)
                    .Where(e => e.Reason == RaceEntryReason.Withdrawn)
                    .Select(e => e.CompetitorId))
                .Distinct()
                .ToList();

        // The schedule asked for when it's offered, else the one for the promote count, else the
        // first offered.
        private static HmsSchedule ChooseSchedule(HmsSchedule? asked, IReadOnlyList<HmsSchedule> options,
            HmsSchedule forPromoteCount)
        {
            if (asked is HmsSchedule a && options.Contains(a))
            {
                return a;
            }
            return options.Contains(forPromoteCount) ? forPromoteCount : options[0];
        }

        // Each boat's scored result, by heat (top first), and the boats that are candidates to
        // withdraw. A boat with no result is DNC in the lowest heat, as it is scored.
        private static (List<List<DivisionResult>> ByHeat, List<Guid> Candidates) ResultsByHeat(
            List<Race> heats,
            IDictionary<Guid, IList<RaceEntry>> entries,
            Dictionary<Guid, FlatCalculatedScore> scored,
            IEnumerable<Guid> boatIds,
            int eventBoats)
        {
            int lowest = LowestHeatIndex(heats);
            var heatIndexByName = heats.Select((h, i) => (h.StartName, i))
                .Where(x => x.StartName != null)
                .GroupBy(x => x.StartName, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().i, StringComparer.OrdinalIgnoreCase);
            var byHeat = heats.Select(_ => new List<DivisionResult>()).ToList();
            var scheduledLowest = entries.TryGetValue(heats[lowest].Id, out var lowestEntries)
                ? lowestEntries.Select(e => e.CompetitorId).ToHashSet()
                : [];
            var candidates = new List<Guid>();
            foreach (var boatId in boatIds)
            {
                scored.TryGetValue(boatId, out var score);
                bool recordedInAHeat = score?.StartName != null
                    && heatIndexByName.ContainsKey(score.StartName);
                int heatIndex = recordedInAHeat ? heatIndexByName[score.StartName] : lowest;
                var result = DivisionResultOf(boatId, score, eventBoats);
                byHeat[heatIndex].Add(result);
                // HMS 1.3(a): a boat DNC in the lowest heat, after Race 1 too: recorded DNC there,
                // or scheduled for it with no result in the race (not entered, but DNC all the
                // same). A boat with no result that wasn't scheduled there isn't one.
                bool dncInLowest = recordedInAHeat
                    ? heatIndex == lowest && IsCode(result.Code, DncCode)
                    : scheduledLowest.Contains(boatId);
                if (dncInLowest)
                {
                    candidates.Add(boatId);
                }
            }
            return (byHeat, candidates);
        }

        // A boat's result in the race before: no result is DNC, scored as the event's boats + 1.
        private static DivisionResult DivisionResultOf(Guid boatId, FlatCalculatedScore score, int eventBoats)
        {
            var code = score == null ? DncCode : score.Code;
            var place = score?.Place > 0 ? score.Place : null;
            var points = !String.IsNullOrWhiteSpace(code) && place != null
                ? place.Value
                : score?.ScoreValue ?? eventBoats + 1;
            return new DivisionResult(boatId, place, code, points);
        }

        public async Task<Guid> ConfirmAsync(Guid seriesId, HeatDivisionConfirmation confirmation, string updatedBy)
        {
            ArgumentNullException.ThrowIfNull(confirmation);
            var heats = (confirmation.Heats ?? []).Select(h => (h ?? []).ToList()).ToList();
            var withdrawn = (confirmation.Withdrawn ?? []).Distinct().ToList();
            CheckHeats(heats, withdrawn);

            var raceSets = await _raceSetService.GetRaceSetsAsync(seriesId).ConfigureAwait(false) ?? [];
            var (target, from) = TargetAndFrom(raceSets);
            bool seeding = from == null;

            Guid raceSetId = target?.Id
                ?? await CreateRaceSetAsync(seriesId, from, heats.Count, confirmation, updatedBy).ConfigureAwait(false);
            if (target != null)
            {
                await _raceSetService.ResizeStartsAsync(raceSetId, heats.Count, confirmation.RaceSetLabel,
                    confirmation.StartLabel, updatedBy).ConfigureAwait(false);
            }

            var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId).ConfigureAwait(false);
            raceSet.Settings ??= new RaceSetSettings();
            raceSet.Settings.HeatScoring = seeding ? HeatScoring.Separately : HeatScoring.RunOn;
            if (confirmation.Schedule is HmsSchedule schedule)
            {
                raceSet.Settings.PromoteCount = HmsSchedules.PromoteCount(schedule);
            }
            raceSet.UpdatedBy = updatedBy;
            await _raceSetService.SaveAsync(raceSet).ConfigureAwait(false);

            var entries = DivisionEntries(raceSet.Races.OrderBy(r => r.StartRank).ToList(), heats, withdrawn,
                (confirmation.Returned ?? []).ToHashSet(), seeding ? RaceEntryReason.Seeded : RaceEntryReason.Divided);
            await _raceSetService.SetEntriesAsync(raceSetId, entries).ConfigureAwait(false);
            return raceSetId;
        }

        private static void CheckHeats(List<List<Guid>> heats, List<Guid> withdrawn)
        {
            if (heats.Count < 1 || heats.Count > HmsSchedules.MaxHeats)
            {
                throw new RaceSetRuleException($"A race needs 1 to {HmsSchedules.MaxHeats} heats.");
            }
            if (heats.Any(h => h.Count == 0))
            {
                throw new RaceSetRuleException("Every heat needs at least one boat.");
            }
            var all = heats.SelectMany(h => h).Concat(withdrawn).ToList();
            if (all.Count != all.Distinct().Count())
            {
                throw new RaceSetRuleException("A boat is in more than one heat, or is both in a heat and withdrawn.");
            }
        }

        // A new RaceSet for the division, in the fleet of the race before (or the one chosen, for
        // seeding).
        private async Task<Guid> CreateRaceSetAsync(Guid seriesId, RaceSet from, int heatCount,
            HeatDivisionConfirmation confirmation, string updatedBy)
        {
            var fleetId = from == null
                ? confirmation.FleetId
                : Heats(from).FirstOrDefault()?.Fleet?.Id ?? confirmation.FleetId;
            if (fleetId == null)
            {
                throw new RaceSetRuleException("Choose the fleet for the heats.");
            }
            return await _raceSetService.CreateWithStartsAsync(seriesId, heatCount, fleetId.Value,
                confirmation.Date == default ? DateTime.Today : confirmation.Date,
                confirmation.RaceSetLabel, confirmation.StartLabel, updatedBy).ConfigureAwait(false);
        }

        // Each heat's boats in order; withdrawn boats are entered in the lowest heat, after its
        // boats.
        private static List<RaceEntry> DivisionEntries(List<Race> starts, List<List<Guid>> heats,
            List<Guid> withdrawn, HashSet<Guid> returned, RaceEntryReason reason)
        {
            var entries = new List<RaceEntry>();
            for (int i = 0; i < heats.Count; i++)
            {
                entries.AddRange(heats[i].Select((boat, j) => new RaceEntry
                {
                    RaceId = starts[i].Id,
                    CompetitorId = boat,
                    Order = j + 1,
                    Reason = returned.Contains(boat) ? RaceEntryReason.Returned : reason
                }));
            }
            entries.AddRange(withdrawn.Select((boat, j) => new RaceEntry
            {
                RaceId = starts[^1].Id,
                CompetitorId = boat,
                Order = heats[^1].Count + j + 1,
                Reason = RaceEntryReason.Withdrawn
            }));
            return entries;
        }

        private async Task<HeatDivisionPlan> ProposeSeedingAsync(Series series, RaceSet target, int targetNumber,
            HeatDivisionChoices choices)
        {
            var fleetId = choices.FleetId
                ?? target?.Races?.FirstOrDefault()?.Fleet?.Id;
            if (fleetId == null)
            {
                return new HeatDivisionPlan
                {
                    SeriesId = series.Id,
                    TargetRaceSetId = target?.Id,
                    TargetNumber = targetNumber,
                    Kind = HeatDivisionKind.Seeding,
                    Problem = "Choose the fleet to seed."
                };
            }
            var competitors = await _competitorService.GetCompetitorsAsync(series.ClubId, fleetId, false)
                .ConfigureAwait(false) ?? [];
            var boats = competitors.Select(ToBoat).OrderBy(b => b.SailNumber, StringComparer.OrdinalIgnoreCase).ToList();
            var ids = boats.Select(b => b.Id).ToHashSet();
            var seeded = (choices.Seeded ?? []).Where(ids.Contains).Distinct().ToList();
            var order = HmsDivision.SeedingOrder(seeded, boats.Select(b => (b.Id, b.SailNumber)));
            var proposal = HmsDivision.Propose(new DivisionRequest { Order = order, Heats = choices.Heats });
            return new HeatDivisionPlan
            {
                SeriesId = series.Id,
                TargetRaceSetId = target?.Id,
                TargetNumber = targetNumber,
                Kind = HeatDivisionKind.Seeding,
                FleetId = fleetId,
                Boats = boats,
                Seeded = seeded,
                Proposal = proposal,
                Problem = proposal.Problem
            };
        }

        // The RaceSet to divide (the last, while it has no results) and the one to divide it from
        // (the one before it with results); either can be null.
        private static (RaceSet Target, RaceSet From) TargetAndFrom(IList<RaceSet> raceSets)
        {
            var ordered = raceSets.OrderBy(rs => rs.Number).ToList();
            var last = ordered.LastOrDefault();
            if (last == null)
            {
                return (null, null);
            }
            if (!HasResults(last))
            {
                return (last, ordered.Take(ordered.Count - 1).LastOrDefault(HasResults));
            }
            return (null, last);
        }

        private static bool HasResults(RaceSet raceSet) =>
            (raceSet.Races ?? []).Any(r => (r.Scores?.Count ?? 0) > 0);

        // The heats that count, top first (abandoned heats left out).
        private static List<Race> Heats(RaceSet raceSet) =>
            (raceSet.Races ?? [])
                .Where(r => r.State != RaceState.Abandoned)
                .OrderBy(r => r.StartRank ?? int.MaxValue)
                .ToList();

        private static int LowestHeatIndex(List<Race> heats)
        {
            int lowest = heats.FindLastIndex(h => (h.Scores?.Count ?? 0) > 0);
            return lowest < 0 ? Math.Max(0, heats.Count - 1) : lowest;
        }

        // A6 and B6 are for 24 boats or more (the Advice Notes).
        private static IReadOnlyList<HmsSchedule> ScheduleOptions(bool afterSeeded, int boats)
        {
            var four = afterSeeded ? HmsSchedule.A4 : HmsSchedule.B4;
            var six = afterSeeded ? HmsSchedule.A6 : HmsSchedule.B6;
            return boats >= 24 ? [four, six] : [four];
        }

        private async Task<FlatResults> GetHistoricalResultsAsync(Series series) =>
            await _seriesService.GetHistoricalResults(series).ConfigureAwait(false);

        // Each boat's saved result in the RaceSet's column.
        private static Dictionary<Guid, FlatCalculatedScore> ScoredIn(FlatResults results, Guid raceSetId) =>
            (results?.CalculatedScores ?? [])
                .Select(cs => (cs.CompetitorId, Score: cs.Scores?.FirstOrDefault(s => s.RaceId == raceSetId)))
                .Where(x => x.Score != null)
                .GroupBy(x => x.CompetitorId)
                .ToDictionary(g => g.Key, g => g.First().Score);

        private async Task<List<HeatDivisionBoat>> BoatsAsync(Guid clubId, ISet<Guid> ids)
        {
            var competitors = await _competitorService.GetCompetitorsAsync(clubId, null, true).ConfigureAwait(false) ?? [];
            return competitors.Where(c => ids.Contains(c.Id)).Select(ToBoat)
                .OrderBy(b => b.SailNumber, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static HeatDivisionBoat ToBoat(Competitor c) => new()
        {
            Id = c.Id,
            SailNumber = c.SailNumber,
            AlternativeSailNumber = c.AlternativeSailNumber,
            Name = c.Name
        };

        private static bool IsCode(string code, string expected) =>
            String.Equals(code?.Trim(), expected, StringComparison.OrdinalIgnoreCase);
    }
}
