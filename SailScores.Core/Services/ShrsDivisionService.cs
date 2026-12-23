using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Services
{
    // See IShrsDivisionService. Movement reads the race before's heats and results; the finals
    // ranking reads the series' saved results (each boat's points in each qualifying RaceSet),
    // so the series must have been scored since the heats were entered.
    public class ShrsDivisionService : IShrsDivisionService
    {
        private const string DncCode = "DNC";
        private const string DefaultRaceSetLabel = "Race";

        private readonly IRaceSetService _raceSetService;
        private readonly ISeriesService _seriesService;
        private readonly ICompetitorService _competitorService;
        private readonly IScoringService _scoringService;

        public ShrsDivisionService(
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

        public async Task<ShrsDivisionPlan> ProposeAsync(Guid seriesId, ShrsDivisionChoices choices)
        {
            choices ??= new ShrsDivisionChoices();
            var series = await _seriesService.GetOneSeriesAsync(seriesId).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The series wasn't found.");
            var raceSets = (await _raceSetService.GetRaceSetsAsync(seriesId).ConfigureAwait(false) ?? [])
                .OrderBy(rs => rs.Number).ToList();
            var system = await _scoringService.GetScoringSystemFromCacheAsync(series).ConfigureAwait(false);
            var label = ScoringCalculatorRegistry.Find(system?.CalculatorType)?.RaceSetLabel ?? DefaultRaceSetLabel;
            string Title(RaceSet rs) => ShrsEvent.Title(raceSets, rs, label);

            if (raceSets.Any(ShrsEvent.IsFinal))
            {
                return new ShrsDivisionPlan
                {
                    SeriesId = seriesId,
                    Kind = ShrsDivisionKind.Finals,
                    Problem = "The finals have started. Add each finals race on the races and heats page: "
                        + "each fleet keeps its boats."
                };
            }

            var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).ToList();
            var (target, from) = TargetAndFrom(qualifying);
            var complete = qualifying.Where(IsComplete).ToList();
            bool qualifyingComplete = system?.EffectiveSettings?.QualifyingRaces is int planned && complete.Count >= planned;
            var incomplete = qualifying.Where(rs => !IsComplete(rs)).Select(Title).ToList();
            bool ahead = choices.Ahead && CanPlanAhead(qualifying);
            bool finals = !ahead && (choices.Finals ?? qualifyingComplete) && complete.Count > 0;
            if (ahead)
            {
                target = null;
            }
            int targetNumber = target != null ? qualifying.IndexOf(target) + 1 : qualifying.Count + 1;
            IReadOnlyList<string> laterPlanned = target == null ? [] : qualifying.Skip(targetNumber).Select(Title).ToList();
            var context = new Context(seriesId, target, targetNumber, label, complete.Count > 0, qualifyingComplete,
                incomplete, laterPlanned);

            if (ahead)
            {
                return await ProposePlannedAsync(series, system, raceSets, qualifying, Title, context).ConfigureAwait(false);
            }
            if (finals)
            {
                return await ProposeFinalsAsync(series, system, complete, raceSets, choices, context).ConfigureAwait(false);
            }
            if (from == null)
            {
                return await ProposeSeedingAsync(series, system, choices, context).ConfigureAwait(false);
            }
            return await ProposeMovementAsync(series, system, raceSets, from, Title(from), choices, context)
                .ConfigureAwait(false);
        }

        private sealed record Context(Guid SeriesId, RaceSet Target, int TargetNumber, string Label,
            bool CanDivideIntoFinals, bool QualifyingComplete, IReadOnlyList<string> Incomplete,
            IReadOnlyList<string> LaterPlanned);

        private async Task<ShrsDivisionPlan> ProposeSeedingAsync(Series series, ScoringSystem system,
            ShrsDivisionChoices choices, Context context)
        {
            var fleetId = choices.FleetId ?? context.Target?.Races?.FirstOrDefault()?.Fleet?.Id ?? series.FleetId;
            if (fleetId == null)
            {
                return Plan(context, ShrsDivisionKind.Seeding) with { Problem = "Choose the fleet to seed." };
            }
            var competitors = await _competitorService.GetCompetitorsAsync(series.ClubId, fleetId, false)
                .ConfigureAwait(false) ?? [];
            var boats = competitors.Select(ToBoat).OrderBy(b => b.SailNumber, StringComparer.OrdinalIgnoreCase).ToList();
            var ids = boats.Select(b => b.Id).ToHashSet();
            var seeded = (choices.Seeded ?? []).Where(ids.Contains).Distinct().ToList();
            var order = HmsDivision.SeedingOrder(seeded, boats.Select(b => (b.Id, b.SailNumber)));

            int needed = Math.Max(1, ShrsMovement.HeatCount(boats.Count));
            int existing = context.Target?.Races?.Count ?? 0;
            var options = Enumerable.Range(1, Math.Min(RaceSetService.MaxStarts, Math.Max(Math.Max(needed + 1, existing), 2)))
                .Where(n => n == 1 || n <= boats.Count)
                .ToList();
            int heats = FirstOffered(options, needed, choices.Heats, existing);
            var proposal = boats.Count == 0
                ? new ShrsDivisionProposal { Problem = "The fleet has no active boats." }
                : ShrsMovement.Seed(order, heats);
            return Plan(context, ShrsDivisionKind.Seeding) with
            {
                FleetId = fleetId,
                Boats = boats,
                Seeded = seeded,
                Heats = proposal.Heats,
                HeatNames = QualifyingHeatNames(context.Target, system, proposal.Heats.Count),
                HeatCountOptions = options,
                Problem = proposal.Problem
            };
        }

        private async Task<ShrsDivisionPlan> ProposeMovementAsync(Series series, ScoringSystem system,
            IList<RaceSet> raceSets, RaceSet from, string fromTitle, ShrsDivisionChoices choices, Context context)
        {
            var heats = HeatsOf(from);
            var plan = Plan(context, ShrsDivisionKind.Movement) with
            {
                FromRaceSetId = from.Id,
                FromTitle = fromTitle,
                FleetId = heats.FirstOrDefault()?.Fleet?.Id
            };
            if (heats.Count == 0 || heats.Any(h => (h.Scores?.Count ?? 0) == 0))
            {
                return plan with
                {
                    Problem = $"{fromTitle} has heats with no results yet. Enter them before dividing the fleet "
                        + $"for {plan.TargetTitle}."
                };
            }

            var entries = await _raceSetService.GetEntriesAsync(raceSets.SelectMany(rs => rs.Races ?? []).Select(r => r.Id))
                .ConfigureAwait(false) ?? new Dictionary<Guid, IList<RaceEntry>>();
            var eventBoatIds = raceSets
                .SelectMany(rs => rs.Races ?? [])
                .SelectMany(r => r.Scores ?? [])
                .Select(s => s.CompetitorId)
                .Concat(entries.Values.SelectMany(list => list).Select(e => e.CompetitorId))
                .ToHashSet();
            var boats = await BoatsAsync(series.ClubId, eventBoatIds).ConfigureAwait(false);
            var sailNumbers = boats.ToDictionary(b => b.Id, b => b.SailNumber);
            string Sail(Guid id) => sailNumbers.TryGetValue(id, out var sail) ? sail : "";

            var heatsBefore = heats
                .Select(h => (IReadOnlyList<ShrsHeatResult>)(h.Scores ?? [])
                    .Select(s => new ShrsHeatResult(s.CompetitorId, s.Place, s.Code, Sail(s.CompetitorId)))
                    .ToList())
                .ToList();
            var inRace = heatsBefore.SelectMany(h => h).Select(r => r.CompetitorId).ToHashSet();
            var newBoats = boats.Where(b => !inRace.Contains(b.Id)).Select(b => b.Id).ToList();

            var methods = heats.Count == 2
                ? new List<ShrsMovementMethod> { ShrsMovementMethod.Table, ShrsMovementMethod.OddEven }
                : new List<ShrsMovementMethod> { ShrsMovementMethod.Table };
            var stored = ShrsEvent.Movement(raceSets);
            var method = FirstOffered(methods, ShrsMovementMethod.Table, choices.Method, stored);
            var proposal = ShrsMovement.Propose(heatsBefore, method, newBoats);

            var before = new Dictionary<Guid, ShrsBefore>();
            for (int h = 0; h < heats.Count; h++)
            {
                var ordered = ShrsMovement.HeatOrder(heatsBefore[h]);
                for (int p = 0; p < ordered.Count; p++)
                {
                    var result = ordered[p];
                    before.TryAdd(result.CompetitorId, new ShrsBefore(heats[h].StartName, p + 1,
                        String.IsNullOrWhiteSpace(result.Code)
                            ? result.Place?.ToString(CultureInfo.InvariantCulture)
                            : result.Code.Trim()));
                }
            }

            return plan with
            {
                Boats = boats,
                Heats = proposal.Heats,
                HeatNames = QualifyingHeatNames(context.Target, system, proposal.Heats.Count, heats),
                HeatCountOptions = [heats.Count],
                Method = method,
                MethodOptions = methods,
                Before = before,
                NewBoats = newBoats,
                Problem = proposal.Problem
            };
        }

        // Pre-assignment (3.2): the race after the last, which has no results yet, from Race 1's
        // seeding bands and every qualifying heat's boats so far (ShrsRotation).
        private async Task<ShrsDivisionPlan> ProposePlannedAsync(Series series, ScoringSystem system,
            IList<RaceSet> raceSets, IList<RaceSet> qualifying, Func<RaceSet, string> title, Context context)
        {
            var last = qualifying[^1];
            var lastHeats = HeatsOf(last);
            var plan = Plan(context, ShrsDivisionKind.Planned) with
            {
                FromRaceSetId = qualifying[0].Id,
                FromTitle = title(qualifying[0]),
                FleetId = lastHeats.FirstOrDefault()?.Fleet?.Id
            };
            var entries = await _raceSetService.GetEntriesAsync(raceSets.SelectMany(rs => rs.Races ?? []).Select(r => r.Id))
                .ConfigureAwait(false) ?? new Dictionary<Guid, IList<RaceEntry>>();
            List<Guid> BoatsIn(Race heat) =>
                (entries.TryGetValue(heat.Id, out var list) ? list : [])
                    .OrderBy(e => e.Order)
                    .Select(e => e.CompetitorId)
                    .Concat((heat.Scores ?? []).OrderBy(s => s.Place ?? int.MaxValue).Select(s => s.CompetitorId))
                    .Distinct()
                    .ToList();
            if (lastHeats.Any(h => BoatsIn(h).Count == 0))
            {
                return plan with
                {
                    Problem = $"{title(last)} has heats with no boats yet. Divide the fleet for {title(last)} "
                        + $"before planning {plan.TargetTitle}."
                };
            }

            var firstRace = HeatsOf(qualifying[0]).Select(h => (IReadOnlyList<Guid>)BoatsIn(h)).ToList();
            var past = qualifying.SelectMany(HeatsOf).Select(h => (IReadOnlyList<Guid>)BoatsIn(h)).ToList();
            var eventBoatIds = past.SelectMany(h => h).ToHashSet();
            var boats = await BoatsAsync(series.ClubId, eventBoatIds).ConfigureAwait(false);
            var inFirst = firstRace.SelectMany(h => h).ToHashSet();
            var newBoats = boats.Where(b => !inFirst.Contains(b.Id)).Select(b => b.Id).ToList();
            var proposal = ShrsRotation.Propose(firstRace, past, lastHeats.Count, newBoats);

            return plan with
            {
                Boats = boats,
                Heats = proposal.Heats,
                HeatNames = QualifyingHeatNames(null, system, proposal.Heats.Count, lastHeats),
                HeatCountOptions = [lastHeats.Count],
                NewBoats = newBoats,
                Problem = proposal.Problem
            };
        }

        private async Task<ShrsDivisionPlan> ProposeFinalsAsync(Series series, ScoringSystem system,
            IList<RaceSet> complete, IList<RaceSet> raceSets, ShrsDivisionChoices choices, Context context)
        {
            var results = await _seriesService.GetHistoricalResults(series).ConfigureAwait(false);
            var nonDiscardable = (system?.ScoreCodes ?? []).Concat(system?.InheritedScoreCodes ?? [])
                .Where(c => c.Discardable == false && !String.IsNullOrWhiteSpace(c.Name))
                .Select(c => c.Name.Trim())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var records = new Dictionary<Guid, IReadOnlyList<ShrsRaceScore>>();
            var keep = new Dictionary<Guid, IReadOnlySet<int>>();
            foreach (var competitor in results?.CalculatedScores ?? [])
            {
                var (scores, kept) = QualifyingRecord(competitor, complete, nonDiscardable);
                if (scores.Count > 0)
                {
                    records[competitor.CompetitorId] = scores;
                    keep[competitor.CompetitorId] = kept;
                }
            }

            int seriesDiscards = SeriesDiscards(system?.EffectiveDiscardPattern, complete.Count);
            int discards = ShrsFinals.DivisionDiscards(complete.Count, seriesDiscards);
            bool multipleHeats = complete.Any(rs => HeatsOf(rs).Count > 1);
            var ranking = ShrsFinals.Rank(records, discards, multipleHeats, keep);

            var last = complete[^1];
            var candidates = HeatsOf(last).SelectMany(h => h.Scores ?? [])
                .Where(s => String.Equals(s.Code?.Trim(), DncCode, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.CompetitorId)
                .Distinct()
                .ToList();
            var withdrawn = (choices.Withdraw ?? []).Where(records.ContainsKey).Distinct().ToList();

            // As many fleets as the last qualifying race had heats (4.1), unless the scorer
            // chooses fewer, or more, up to the five fleet names, when the event says so.
            int heatFleets = Math.Max(1, HeatsOf(last).Count);
            var options = Enumerable.Range(1, Math.Max(heatFleets, ShrsFinals.FleetNames.Count))
                .Where(n => n == 1 || n <= records.Count)
                .ToList();
            int fleets = choices.Heats is int asked && options.Contains(asked) ? asked : heatFleets;
            var proposal = ShrsFinals.Divide(ranking.Boats, fleets, withdrawn, ranking.Ties);
            var boats = await BoatsAsync(series.ClubId, records.Keys.ToHashSet()).ConfigureAwait(false);

            return Plan(context, ShrsDivisionKind.Finals) with
            {
                TargetRaceSetId = null,
                TargetTitle = "Final 1",
                FleetId = HeatsOf(last).FirstOrDefault()?.Fleet?.Id,
                Boats = boats,
                Heats = proposal.Fleets,
                HeatNames = Enumerable.Range(1, proposal.Fleets.Count).Select(ShrsFinals.FleetName).ToList(),
                HeatCountOptions = options,
                Ranking = ranking,
                RankingRaces = complete.Select(rs => ShrsEvent.Title(raceSets, rs, context.Label)).ToList(),
                RankingDiscards = discards,
                TemporaryDiscard = discards > seriesDiscards,
                TiesAcrossFleets = proposal.TiesAcrossFleets,
                WithdrawalCandidates = candidates,
                Withdrawn = withdrawn,
                Problem = proposal.Problem
            };
        }

        // One boat's scores in the completed qualifying races (numbered from 1), and the races
        // whose score can't be discarded.
        private static (List<ShrsRaceScore> Scores, HashSet<int> Kept) QualifyingRecord(
            FlatModel.FlatSeriesScore competitor, IList<RaceSet> complete, HashSet<string> nonDiscardable)
        {
            var scores = new List<ShrsRaceScore>();
            var kept = new HashSet<int>();
            for (int i = 0; i < complete.Count; i++)
            {
                var score = competitor.Scores?.FirstOrDefault(s => s.RaceId == complete[i].Id);
                if (score == null)
                {
                    continue;
                }
                scores.Add(new ShrsRaceScore(i + 1, score.StartName, score.ScoreValue, false));
                if (!String.IsNullOrWhiteSpace(score.Code) && nonDiscardable.Contains(score.Code.Trim()))
                {
                    kept.Add(i + 1);
                }
            }
            return (scores, kept);
        }

        private const string RacesChanged = "The races changed while you were dividing. Reload the page and try again.";

        // What every confirm step needs: the series, the scorer's division, the race date and
        // who made it.
        private sealed record Confirming(Guid SeriesId, ShrsDivisionConfirmation Confirmation,
            List<List<Guid>> Heats, DateTime Date, string UpdatedBy);

        public async Task<Guid> ConfirmAsync(Guid seriesId, ShrsDivisionConfirmation confirmation, string updatedBy)
        {
            ArgumentNullException.ThrowIfNull(confirmation);
            var heats = (confirmation.Heats ?? []).Select(h => (h ?? []).ToList()).ToList();
            CheckHeats(heats, confirmation.Kind == ShrsDivisionKind.Finals ? "fleet" : "heat");

            var raceSets = (await _raceSetService.GetRaceSetsAsync(seriesId).ConfigureAwait(false) ?? [])
                .OrderBy(rs => rs.Number).ToList();
            if (raceSets.Any(ShrsEvent.IsFinal))
            {
                throw new RaceSetRuleException("The finals have started. Add each finals race on the races and heats page.");
            }
            var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).ToList();
            var date = confirmation.Date == default ? DateTime.Today : confirmation.Date;
            var confirming = new Confirming(seriesId, confirmation, heats, date, updatedBy);

            var (raceSetId, reason) = confirmation.Kind == ShrsDivisionKind.Finals
                ? (await CreateFinalsAsync(confirming, qualifying).ConfigureAwait(false), RaceEntryReason.Divided)
                : await ConfirmQualifyingAsync(confirming, qualifying).ConfigureAwait(false);

            await SetDivisionEntriesAsync(raceSetId, heats, reason).ConfigureAwait(false);
            return raceSetId;
        }

        private static void CheckHeats(List<List<Guid>> heats, string word)
        {
            if (heats.Count < 1 || heats.Count > RaceSetService.MaxStarts)
            {
                throw new RaceSetRuleException($"A race needs 1 to {RaceSetService.MaxStarts} {word}s.");
            }
            if (heats.Any(h => h.Count == 0))
            {
                throw new RaceSetRuleException($"Every {word} needs at least one boat.");
            }
            var all = heats.SelectMany(h => h).ToList();
            if (all.Count != all.Distinct().Count())
            {
                throw new RaceSetRuleException($"A boat is in more than one {word}.");
            }
        }

        // The finals RaceSet, one start per fleet, Gold first.
        private async Task<Guid> CreateFinalsAsync(Confirming confirming, List<RaceSet> qualifying)
        {
            var confirmation = confirming.Confirmation;
            var last = qualifying.LastOrDefault(IsComplete)
                ?? throw new RaceSetRuleException("Complete a qualifying race before dividing into finals.");
            var fleetId = HeatsOf(last).FirstOrDefault()?.Fleet?.Id ?? confirmation.FleetId
                ?? throw new RaceSetRuleException("Choose the fleet for the finals.");
            var starts = confirming.Heats.Select((_, i) => new RaceSetStart(ShrsFinals.FleetName(i + 1), i + 1)).ToList();
            return await _raceSetService.CreateWithStartsAsync(confirming.SeriesId, starts, fleetId, confirming.Date,
                new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Final },
                confirmation.RaceSetLabel, confirmation.StartLabel, confirming.UpdatedBy).ConfigureAwait(false);
        }

        // A qualifying race: the next one resized to the division's heats, or a new one (Race 1,
        // or a race planned after the last), saved with its movement method.
        private async Task<(Guid RaceSetId, RaceEntryReason Reason)> ConfirmQualifyingAsync(
            Confirming confirming, List<RaceSet> qualifying)
        {
            var confirmation = confirming.Confirmation;
            var (target, from) = TargetAndFrom(qualifying);
            bool seeding = confirmation.Kind == ShrsDivisionKind.Seeding;
            bool planned = confirmation.Kind == ShrsDivisionKind.Planned;
            if (planned)
            {
                // A new race after the last, with its fleet and heat names.
                if (!CanPlanAhead(qualifying))
                {
                    throw new RaceSetRuleException(RacesChanged);
                }
                (target, from) = (null, qualifying[^1]);
            }
            else if (seeding != (from == null))
            {
                throw new RaceSetRuleException(RacesChanged);
            }

            Guid raceSetId;
            if (target != null)
            {
                raceSetId = target.Id;
                await _raceSetService.ResizeStartsAsync(raceSetId, confirming.Heats.Count, confirmation.RaceSetLabel,
                    confirmation.StartLabel, confirming.UpdatedBy).ConfigureAwait(false);
            }
            else
            {
                raceSetId = await CreateQualifyingAsync(confirming, from, seeding).ConfigureAwait(false);
            }

            var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId).ConfigureAwait(false);
            raceSet.Settings ??= new RaceSetSettings();
            raceSet.Settings.HeatScoring = HeatScoring.Separately;
            raceSet.Settings.Stage = RaceSetStage.Qualifying;
            raceSet.Settings.Movement = seeding || planned ? null : confirmation.Method ?? ShrsMovementMethod.Table;
            raceSet.UpdatedBy = confirming.UpdatedBy;
            await _raceSetService.SaveAsync(raceSet).ConfigureAwait(false);
            return (raceSetId, seeding ? RaceEntryReason.Seeded : RaceEntryReason.Divided);
        }

        // A new qualifying RaceSet, in the fleet of the race before (or the one chosen, for
        // seeding), with the event's heat names.
        private async Task<Guid> CreateQualifyingAsync(Confirming confirming, RaceSet from, bool seeding)
        {
            var confirmation = confirming.Confirmation;
            var fleetId = seeding
                ? confirmation.FleetId
                : HeatsOf(from).FirstOrDefault()?.Fleet?.Id ?? confirmation.FleetId;
            if (fleetId == null)
            {
                throw new RaceSetRuleException("Choose the fleet for the heats.");
            }
            var series = await _seriesService.GetOneSeriesAsync(confirming.SeriesId).ConfigureAwait(false);
            var system = series == null ? null
                : await _scoringService.GetScoringSystemFromCacheAsync(series).ConfigureAwait(false);
            var names = QualifyingHeatNames(null, system, confirming.Heats.Count, from == null ? null : HeatsOf(from));
            var starts = names.Select((name, i) => new RaceSetStart(name, i + 1)).ToList();
            return await _raceSetService.CreateWithStartsAsync(confirming.SeriesId, starts, fleetId.Value, confirming.Date,
                new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Qualifying },
                confirmation.RaceSetLabel, confirmation.StartLabel, confirming.UpdatedBy).ConfigureAwait(false);
        }

        // Each heat's boats, in order, as the RaceSet's entries.
        private async Task SetDivisionEntriesAsync(Guid raceSetId, List<List<Guid>> heats, RaceEntryReason reason)
        {
            var saved = await _raceSetService.GetRaceSetAsync(raceSetId).ConfigureAwait(false);
            var heatsByRank = saved.Races.OrderBy(r => r.StartRank).ToList();
            var entries = new List<RaceEntry>();
            for (int i = 0; i < heats.Count; i++)
            {
                entries.AddRange(heats[i].Select((boat, j) => new RaceEntry
                {
                    RaceId = heatsByRank[i].Id,
                    CompetitorId = boat,
                    Order = j + 1,
                    Reason = reason
                }));
            }
            await _raceSetService.SetEntriesAsync(raceSetId, entries).ConfigureAwait(false);
        }

        // The first of the choices that's offered, else the fallback.
        private static T FirstOffered<T>(ICollection<T> offered, T fallback, params T?[] choices) where T : struct
        {
            foreach (var choice in choices)
            {
                if (choice is T c && offered.Contains(c))
                {
                    return c;
                }
            }
            return fallback;
        }

        private static ShrsDivisionPlan Plan(Context context, ShrsDivisionKind kind) => new()
        {
            SeriesId = context.SeriesId,
            Kind = kind,
            TargetRaceSetId = context.Target?.Id,
            TargetTitle = $"{context.Label} {context.TargetNumber}",
            LaterPlanned = context.LaterPlanned,
            CanDivideIntoFinals = context.CanDivideIntoFinals,
            QualifyingComplete = context.QualifyingComplete,
            IncompleteQualifying = context.Incomplete
        };

        // The qualifying RaceSet to divide and the one to divide it from (the last before it with
        // results); either can be null. The target is the next race to sail: the first of the
        // races at the end with no results yet (any after it were planned ahead).
        private static (RaceSet Target, RaceSet From) TargetAndFrom(IList<RaceSet> qualifying)
        {
            int next = qualifying.Count;
            while (next > 0 && !HasResults(qualifying[next - 1]))
            {
                next--;
            }
            var from = next > 0 ? qualifying[next - 1] : null;
            return next < qualifying.Count ? (qualifying[next], from) : (null, from);
        }

        // A race can be planned after the last qualifying race once that one is divided and
        // before it has results (afterwards the movement table divides the next race).
        private static bool CanPlanAhead(IList<RaceSet> qualifying) =>
            qualifying.Count > 0 && !HasResults(qualifying[^1]) && HeatsOf(qualifying[^1]).Count > 0;

        private static bool HasResults(RaceSet raceSet) =>
            (raceSet.Races ?? []).Any(r => (r.Scores?.Count ?? 0) > 0);

        // Every heat that wasn't abandoned has results, as the Qualifying Series counts races.
        private static bool IsComplete(RaceSet raceSet)
        {
            var heats = HeatsOf(raceSet);
            return heats.Count > 0 && heats.All(h =>
                (h.State ?? RaceState.Raced) is RaceState.Raced or RaceState.Preliminary && (h.Scores?.Count ?? 0) > 0);
        }

        // The heats that count, heat 1 first (abandoned heats left out).
        private static List<Race> HeatsOf(RaceSet raceSet) =>
            (raceSet.Races ?? [])
                .Where(r => r.State != RaceState.Abandoned)
                .OrderBy(r => r.StartRank ?? int.MaxValue)
                .ToList();

        // A qualifying race's heat names: the target's own, else the race before's style, else
        // numbers (letters when the system says so).
        private static IReadOnlyList<string> QualifyingHeatNames(RaceSet target, ScoringSystem system, int count,
            IList<Race> before = null)
        {
            var existing = (target?.Races ?? []).OrderBy(r => r.StartRank).Select(r => r.StartName).ToList();
            var style = existing.Concat((before ?? []).Select(r => r.StartName)).FirstOrDefault(n => !String.IsNullOrWhiteSpace(n));
            bool numbered = style != null
                ? Int32.TryParse(style, out _)
                : !(system?.EffectiveSettings?.LetteredHeats ?? false);
            return Enumerable.Range(1, count)
                .Select(rank => rank <= existing.Count && !String.IsNullOrWhiteSpace(existing[rank - 1])
                    ? existing[rank - 1]
                    : RaceSetService.StartNameFor(rank, numbered))
                .ToList();
        }

        // The discard pattern's discards for this many races: "0,0,0,1" gives 1 at 4.
        private static int SeriesDiscards(string pattern, int races)
        {
            var parts = (pattern ?? "").Split(',', StringSplitOptions.TrimEntries);
            if (races < 1 || parts.Length == 0 || String.IsNullOrWhiteSpace(parts[0]))
            {
                return 0;
            }
            var value = parts[Math.Min(races, parts.Length) - 1];
            return Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var discards) ? discards : 0;
        }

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
    }
}
