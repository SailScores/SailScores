using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public partial class RaceSetPageService : IRaceSetPageService
{
    private const string DefaultRaceSetLabel = "Race";
    private const string DefaultRaceLabel = "Start";

    private readonly Core.Services.IClubService _clubService;
    private readonly Core.Services.ISeriesService _seriesService;
    private readonly Core.Services.IRaceSetService _raceSetService;
    private readonly IScoringService _scoringService;
    private readonly Core.Services.ICompetitorService _competitorService;
    private readonly Core.Services.IRegattaService _regattaService;

    public RaceSetPageService(
        Core.Services.IClubService clubService,
        Core.Services.ISeriesService seriesService,
        Core.Services.IRaceSetService raceSetService,
        IScoringService scoringService,
        Core.Services.ICompetitorService competitorService,
        Core.Services.IRegattaService regattaService)
    {
        _clubService = clubService;
        _seriesService = seriesService;
        _raceSetService = raceSetService;
        _scoringService = scoringService;
        _competitorService = competitorService;
        _regattaService = regattaService;
    }

    public async Task<RaceSetIndexViewModel> GetIndexAsync(string clubInitials, Guid seriesId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetOneSeriesAsync(seriesId);
        if (series == null || series.ClubId != clubId)
        {
            return null;
        }
        var registration = await GetRegistrationAsync(series);
        var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
        var raceSets = await _raceSetService.GetRaceSetsAsync(seriesId);
        var fleets = await _clubService.GetAllFleets(clubId);
        var lastHeat = raceSets.LastOrDefault()?.Races.FirstOrDefault();
        var defaultFleetId = series.FleetId ?? lastHeat?.Fleet?.Id;
        var raceLabel = registration?.RaceLabel ?? DefaultRaceLabel;
        var raceSetLabel = registration?.RaceSetLabel ?? DefaultRaceSetLabel;
        var boatName = await GetBoatNamesAsync(clubId, raceSets);
        var entries = await _raceSetService.GetEntriesAsync(raceSets.SelectMany(rs => rs.Races).Select(r => r.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var eventBoatIds = BoatIdsInEvent(raceSets, entries);
        var isShrs = registration?.ShrsHeatDivision ?? false;
        var (divideNumber, divideReplaces) = NextDivision(raceSets, isShrs);
        var promotions = isShrs
            ? new Dictionary<Guid, PromotionResult>()
            : await PromotionsByHeatAsync(new Promotions(_seriesService, series, raceSets, system),
                raceSets, system?.EffectiveSettings?.PromoteCount);
        var shrsChecks = isShrs
            ? ShrsVerifier.Verify(raceSets.ToList(), eventBoatIds, raceLabel, boatName, registration?.RaceSetLimits, entries)
            : null;

        var itemContext = new RaceSetItemContext(raceSets, isShrs, raceSetLabel, raceLabel,
            system?.EffectiveSettings?.PromoteCount, eventBoatIds, boatName, registration?.RaceSetLimits, entries,
            promotions);

        var results = await ResultsLinkAsync(clubInitials, series);
        var model = new RaceSetIndexViewModel
        {
            ClubInitials = clubInitials,
            SeriesId = series.Id,
            SeriesName = series.Name,
            SeriesPath = results.Path,
            RegattaName = results.RegattaName,
            RaceSetLabel = raceSetLabel,
            RaceLabel = raceLabel,
            DefaultPromoteCount = system?.EffectiveSettings?.PromoteCount,
            RaceSets = raceSets.Select(rs => ToItem(rs, itemContext, shrsChecks?.GetValueOrDefault(rs.Id))).ToList(),
            // Active fleets, and the series' own fleet even when it's inactive.
            FleetOptions = fleets.Where(f => f.IsActive || f.Id == defaultFleetId).OrderBy(f => f.Name).ToList(),
            DefaultFleetId = defaultFleetId,
            DefaultDate = lastHeat?.Date?.Date ?? DateTime.Today,
            DefaultStartCount = raceSets.LastOrDefault()?.Races.Count is int count and > 0 ? count : 2,
            MaxStarts = Core.Services.RaceSetService.MaxStarts,
            CanDivide = (registration?.HmsHeatDivision ?? false) || (isShrs && !raceSets.Any(ShrsEvent.IsFinal)),
            DivideNumber = divideNumber,
            DivideReplaces = divideReplaces,
            IsShrs = isShrs
        };
        if (isShrs)
        {
            AddShrsOptions(model, raceSets, system, await ShrsEventBoatCountAsync(clubId, series, eventBoatIds));
        }
        else
        {
            AddHeatScoringNotes(model);
        }
        MarkNextHeat(model);
        return model;
    }

    // The event's boats: every boat with a result or a heat division entry in its RaceSets.
    // A race's division entries; none when it has none.
    private static IList<RaceEntry> EntriesIn(IDictionary<Guid, IList<RaceEntry>> entries, Guid raceId) =>
        entries.TryGetValue(raceId, out var list) ? list : [];

    // A boat's sail number, or its name without one.
    private static string SailNumberOrName(Competitor c) =>
        String.IsNullOrWhiteSpace(c.SailNumber) ? c.Name : c.SailNumber;

    private static List<Guid> BoatIdsInEvent(IEnumerable<RaceSet> raceSets, IDictionary<Guid, IList<RaceEntry>> entries) =>
        raceSets
            .SelectMany(rs => rs.Races)
            .SelectMany(r => r.Scores ?? [])
            .Select(s => s.CompetitorId)
            .Concat(entries.Values.SelectMany(list => list).Select(e => e.CompetitorId))
            .Distinct()
            .ToList();

    // Before any results, the event's boats are the series fleet's active boats.
    private async Task<int> ShrsEventBoatCountAsync(Guid clubId, Series series, IList<Guid> eventBoatIds)
    {
        if (eventBoatIds.Count > 0 || series.FleetId == null)
        {
            return eventBoatIds.Count;
        }
        return (await _competitorService.GetCompetitorsAsync(clubId, series.FleetId, false))?.Count ?? 0;
    }

    // SHRS: the next qualifying race's number and heats (as many as the race before, or for Race
    // 1 enough for the event's boats at 20 a heat), and the fleets for the next finals race. For
    // the first finals race that's every fleet name, with as many ticked as heats (4.1), Gold
    // first; later, every fleet, with the ones that have sailed fewest races ticked.
    private static void AddShrsOptions(RaceSetIndexViewModel model, IList<RaceSet> raceSets, ScoringSystem system,
        int eventBoats)
    {
        var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).ToList();
        var finals = raceSets.Where(ShrsEvent.IsFinal).ToList();
        model.LetteredHeats = system?.EffectiveSettings?.LetteredHeats ?? false;
        model.QualifyingRaces = system?.EffectiveSettings?.QualifyingRaces;
        model.NextQualifyingNumber = qualifying.Count + 1;
        model.NextFinalNumber = finals.Count + 1;
        model.DefaultStartCount = ShrsEvent.QualifyingHeatCount(raceSets, eventBoats);
        model.AddFinalFirst = finals.Count > 0
            || (model.QualifyingRaces is int plannedRaces && qualifying.Count >= plannedRaces);

        // While the last qualifying race has heats but no results, the race after it can be
        // planned (3.2), up to the system's qualifying races.
        var last = qualifying.LastOrDefault();
        if (finals.Count == 0 && last != null
            && !(last.Races ?? []).Any(r => (r.Scores?.Count ?? 0) > 0)
            && (last.Races ?? []).Any(r => r.State != Api.Enumerations.RaceState.Abandoned)
            && (model.QualifyingRaces is not int planned || qualifying.Count < planned))
        {
            model.AheadNumber = last.Number + 1;
        }
        var fleets = ShrsEvent.Fleets(raceSets);
        if (fleets.Count == 0)
        {
            model.FinalsFleets = Enumerable.Range(1, ShrsFinals.FleetNames.Count)
                .Select(rank => new RaceSetFleetOptionViewModel
                {
                    Name = ShrsFinals.FleetName(rank),
                    Rank = rank,
                    Selected = rank <= model.DefaultStartCount
                })
                .ToList();
            return;
        }
        var fewest = fleets.Min(f => f.Races);
        model.FinalsFleets = fleets.Select(f => new RaceSetFleetOptionViewModel
        {
            Name = f.Name,
            Rank = f.Rank,
            RacesSailed = f.Races,
            Selected = f.Races == fewest
        }).ToList();
    }

    // The heat to score next: the first RaceSet with a heat still to score (not abandoned), and
    // in it the lowest, since heats sail lowest first (HMS 1.2), as on the fleet board. An SHRS
    // qualifying race's heats sail in number order, heat 1 first; once the finals have results,
    // a qualifying race still to sail won't count, so it isn't next.
    private static void MarkNextHeat(RaceSetIndexViewModel model)
    {
        var finalsStarted = model.RaceSets.Any(rs => rs.IsFinal && rs.HasResults);
        foreach (var raceSet in model.RaceSets.Where(rs => !finalsStarted || rs.IsFinal).OrderBy(rs => rs.Number))
        {
            var waiting = raceSet.Heats
                .Where(h => h.BoatCount == 0 && h.State != Api.Enumerations.RaceState.Abandoned);
            var next = (model.IsShrs && !raceSet.IsFinal
                    ? waiting.OrderBy(h => h.StartRank ?? int.MaxValue)
                    : waiting.OrderByDescending(h => h.StartRank ?? int.MaxValue))
                .FirstOrDefault();
            if (next != null)
            {
                next.IsNext = true;
                model.NextHeat = next;
                model.NextHeatRaceSetNumber = raceSet.Number;
                model.NextHeatRaceSetTitle = raceSet.Title;
                return;
            }
        }
    }

    // The first race is seeded (heats scored separately) and later ones are promotion races, so
    // anything else is worth a look. The scorer may mean it (Race 1 resailed, say).
    private static void AddHeatScoringNotes(RaceSetIndexViewModel model)
    {
        var raceSetWord = model.RaceSetLabel.ToLowerInvariant();
        var heatWord = model.RaceLabel.ToLowerInvariant();
        for (int i = 0; i < model.RaceSets.Count; i++)
        {
            var item = model.RaceSets[i];
            if (i > 0 && item.HeatScoring == HeatScoring.Separately)
            {
                item.Checks.Add(new RaceSetCheckViewModel
                {
                    Message = $"This {raceSetWord}'s {heatWord}s are scored separately, as a seeded first {raceSetWord}. "
                        + $"Later {raceSetWord}s are usually promotion {raceSetWord}s (Settings)."
                });
            }
            else if (i == 0 && item.HeatScoring == HeatScoring.RunOn && item.Heats.Count > 1)
            {
                item.Checks.Add(new RaceSetCheckViewModel
                {
                    Message = $"The first {raceSetWord} is usually seeded, with its {heatWord}s scored separately (Settings)."
                });
            }
        }
    }

    public async Task<bool> UsesHeatsAsync(Series series)
    {
        if (series == null || series.Type == SeriesType.Summary)
        {
            return false;
        }
        return (await GetRegistrationAsync(series))?.RaceStructure == RaceStructure.Heats;
    }

    public async Task CreateAsync(string clubInitials, Guid seriesId, int startCount, Guid fleetId,
        DateTime date, string updatedBy)
    {
        var series = await GetClubSeriesAsync(clubInitials, seriesId);
        var registration = await GetRegistrationAsync(series);
        var raceSetLabel = registration?.RaceSetLabel ?? DefaultRaceSetLabel;
        var raceLabel = registration?.RaceLabel ?? DefaultRaceLabel;
        if (registration?.ShrsHeatDivision ?? false)
        {
            if (startCount < 1 || startCount > Core.Services.RaceSetService.MaxStarts)
            {
                throw new RaceSetRuleException($"A race needs 1 to {Core.Services.RaceSetService.MaxStarts} {raceLabel.ToLowerInvariant()}s.");
            }
            var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
            var numbered = !(system?.EffectiveSettings?.LetteredHeats ?? false);
            var starts = Enumerable.Range(1, startCount)
                .Select(rank => new RaceSetStart(Core.Services.RaceSetService.StartNameFor(rank, numbered), rank))
                .ToList();
            await _raceSetService.CreateWithStartsAsync(seriesId, starts, fleetId, date.Date,
                new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Qualifying },
                raceSetLabel, raceLabel, updatedBy);
        }
        else
        {
            await _raceSetService.CreateWithStartsAsync(seriesId, startCount, fleetId, date.Date,
                raceSetLabel, raceLabel, updatedBy);
        }
        await _seriesService.UpdateSeriesResults(seriesId, updatedBy);
    }

    public async Task CreateFinalAsync(string clubInitials, Guid seriesId, IList<string> fleets, Guid fleetId,
        DateTime date, string updatedBy)
    {
        var series = await GetClubSeriesAsync(clubInitials, seriesId);
        var registration = await GetRegistrationAsync(series);
        if (!(registration?.ShrsHeatDivision ?? false))
        {
            throw new RaceSetRuleException("Only an SHRS series has finals races.");
        }
        var chosen = (fleets ?? []).Where(f => !String.IsNullOrWhiteSpace(f)).Select(f => f.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (chosen.Count == 0)
        {
            throw new RaceSetRuleException("Tick the fleets that sail this finals race.");
        }
        var raceSets = await _raceSetService.GetRaceSetsAsync(seriesId) ?? [];
        if (fleetId == Guid.Empty)
        {
            // No class posted: the series' class, else the class the event has sailed in.
            fleetId = series.FleetId
                ?? raceSets.SelectMany(rs => rs.Races).Select(r => r.Fleet?.Id ?? Guid.Empty).LastOrDefault(id => id != Guid.Empty);
        }
        var known = ShrsEvent.Fleets(raceSets);
        var starts = new List<RaceSetStart>();
        foreach (var name in chosen)
        {
            var existing = known.FirstOrDefault(f => String.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            var rank = existing?.Rank
                ?? (known.Count == 0 ? ShrsFinals.FleetNames.ToList().FindIndex(n => String.Equals(n, name, StringComparison.OrdinalIgnoreCase)) + 1 : 0);
            if (rank < 1)
            {
                throw new RaceSetRuleException($"The finals have no fleet named {name}.");
            }
            starts.Add(new RaceSetStart(existing?.Name ?? ShrsFinals.FleetName(rank), rank));
        }
        var raceSetId = await _raceSetService.CreateWithStartsAsync(seriesId, starts, fleetId, date.Date,
            new RaceSetSettings { HeatScoring = HeatScoring.Separately, Stage = RaceSetStage.Final },
            registration.RaceSetLabel ?? DefaultRaceSetLabel, registration.RaceLabel ?? DefaultRaceLabel, updatedBy);
        await CopyFleetEntriesAsync(raceSets, raceSetId);
        await _seriesService.UpdateSeriesResults(seriesId, updatedBy);
    }

    // A fleet keeps its boats (4.4): each heat of a new finals RaceSet is scheduled with its
    // fleet's boats in the fleet's last finals race, from its results, else its entries.
    private async Task CopyFleetEntriesAsync(IList<RaceSet> raceSetsBefore, Guid raceSetId)
    {
        var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId);
        var earlier = raceSetsBefore.Where(ShrsEvent.IsFinal).OrderByDescending(rs => rs.Number).ToList();
        if (raceSet == null || earlier.Count == 0)
        {
            return;
        }
        var entriesBefore = await _raceSetService.GetEntriesAsync(earlier.SelectMany(rs => rs.Races).Select(r => r.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var entries = new List<RaceEntry>();
        foreach (var heat in raceSet.Races)
        {
            var last = earlier.SelectMany(rs => rs.Races)
                .FirstOrDefault(r => String.Equals(r.StartName, heat.StartName, StringComparison.OrdinalIgnoreCase)
                    && r.State != Api.Enumerations.RaceState.Abandoned);
            if (last == null)
            {
                continue;
            }
            var boats = last.Scores?.Count > 0
                ? last.Scores.Select(s => s.CompetitorId)
                : EntriesIn(entriesBefore, last.Id).Select(e => e.CompetitorId);
            entries.AddRange(boats.Distinct().Select((boat, i) => new RaceEntry
            {
                RaceId = heat.Id,
                CompetitorId = boat,
                Order = i + 1,
                Reason = Api.Enumerations.RaceEntryReason.Divided
            }));
        }
        if (entries.Count > 0)
        {
            await _raceSetService.SetEntriesAsync(raceSetId, entries);
        }
    }

    public async Task<Guid> AddHeatAsync(string clubInitials, Guid raceSetId, string updatedBy)
    {
        var (raceSet, series) = await GetClubRaceSetAsync(clubInitials, raceSetId);
        var registration = await GetRegistrationAsync(series);
        await _raceSetService.AddStartAsync(raceSetId,
            registration?.RaceSetLabel ?? DefaultRaceSetLabel, registration?.RaceLabel ?? DefaultRaceLabel,
            updatedBy);
        await _seriesService.UpdateSeriesResults(raceSet.SeriesId, updatedBy);
        return raceSet.SeriesId;
    }

    public async Task<Guid> DeleteAsync(string clubInitials, Guid raceSetId, string updatedBy)
    {
        var (raceSet, series) = await GetClubRaceSetAsync(clubInitials, raceSetId);
        if (raceSet.Races.Any(r => r.Scores?.Count > 0))
        {
            var registration = await GetRegistrationAsync(series);
            throw new RaceSetRuleException(
                $"{registration?.RaceSetLabel ?? DefaultRaceSetLabel} {raceSet.Number} has results. "
                + $"Delete its {(registration?.RaceLabel ?? DefaultRaceLabel).ToLowerInvariant()}s' results first.");
        }
        await _raceSetService.DeleteWithStartsAsync(raceSetId);
        await _seriesService.UpdateSeriesResults(raceSet.SeriesId, updatedBy);
        return raceSet.SeriesId;
    }

    public async Task<Guid> UpdateSettingsAsync(string clubInitials, Guid raceSetId, HeatScoring heatScoring,
        int? promoteCount, string updatedBy)
    {
        if (promoteCount is < 1)
        {
            throw new RaceSetRuleException("Boats promoted must be 1 or more.");
        }
        var (raceSet, _) = await GetClubRaceSetAsync(clubInitials, raceSetId);
        raceSet.Settings ??= new RaceSetSettings();
        raceSet.Settings.HeatScoring = heatScoring;
        raceSet.Settings.PromoteCount = promoteCount;
        raceSet.UpdatedBy = updatedBy;
        await _raceSetService.SaveAsync(raceSet);
        await _seriesService.UpdateSeriesResults(raceSet.SeriesId, updatedBy);
        return raceSet.SeriesId;
    }

    // Verify needs the whole series (the event's boats, promotions from earlier races), so this
    // takes the scorer's page and keeps the one RaceSet.
    public async Task<IList<RaceSetCheckViewModel>> GetChecksAsync(string clubInitials, Guid seriesId,
        Guid raceSetId)
    {
        var index = await GetIndexAsync(clubInitials, seriesId);
        return index?.RaceSets.FirstOrDefault(rs => rs.Id == raceSetId)?.Checks ?? [];
    }

    public async Task<RaceSetChecksSummaryViewModel> GetSeriesChecksAsync(string clubInitials, Guid seriesId)
    {
        var index = await GetIndexAsync(clubInitials, seriesId);
        var races = (index?.RaceSets ?? [])
            .Where(rs => rs.Checks.Count > 0)
            .Select(rs => new RaceSetChecksItem { Number = rs.Number, Title = rs.Title, Checks = rs.Checks })
            .ToList();
        return races.Count == 0 ? null : new RaceSetChecksSummaryViewModel { SeriesId = seriesId, Races = races };
    }

    public async Task<Guid> MakeFinalAsync(string clubInitials, Guid raceSetId, string updatedBy)
    {
        var (raceSet, _) = await GetClubRaceSetAsync(clubInitials, raceSetId);
        if (await _raceSetService.MakeFinalAsync(raceSet.Id, updatedBy) > 0)
        {
            await _seriesService.UpdateSeriesResults(raceSet.SeriesId, updatedBy);
        }
        return raceSet.SeriesId;
    }

    public async Task<IList<string>> MakeAllFinalAsync(string clubInitials, Guid seriesId, bool? finals,
        string updatedBy)
    {
        var index = await GetIndexAsync(clubInitials, seriesId) ?? throw new UnauthorizedAccessException();
        var ready = index.RaceSets
            .Where(rs => rs.CanMakeFinal && (finals == null || rs.IsFinal == finals))
            .ToList();
        int changed = 0;
        foreach (var raceSet in ready)
        {
            changed += await _raceSetService.MakeFinalAsync(raceSet.Id, updatedBy);
        }
        if (changed > 0)
        {
            await _seriesService.UpdateSeriesResults(seriesId, updatedBy);
        }
        return ready.Select(rs => rs.Title).ToList();
    }

    public async Task<RaceSetDetailsViewModel> GetDetailsAsync(string clubInitials, Guid raceSetId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId);
        if (raceSet == null || raceSet.ClubId != clubId)
        {
            return null;
        }
        var series = await _seriesService.GetOneSeriesAsync(raceSet.SeriesId);
        if (series == null || series.ClubId != clubId)
        {
            return null;
        }
        var registration = await GetRegistrationAsync(series);

        // The race result: each boat's points and the heat it was scored in, from the saved results.
        var detailed = await _seriesService.GetSeriesDetailsAsync(clubInitials, series.Season?.UrlName, series.UrlName);
        var scored = (detailed?.FlatResults?.CalculatedScores ?? [])
            .Select(cs => (cs.CompetitorId, Score: cs.Scores?.FirstOrDefault(s => s.RaceId == raceSet.Id)))
            .Where(x => x.Score != null)
            .GroupBy(x => x.CompetitorId)
            .ToDictionary(g => g.Key, g => g.First().Score);

        var competitors = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id);
        var heats = raceSet.Races.OrderBy(r => r.StartRank).ToList();
        // SHRS: no boat sails two heats of a race, so none moved up; "Final 2" for a finals race.
        var isShrs = registration?.ShrsHeatDivision ?? false;
        string displayTitle = null;
        if (registration is { ShrsHeatDivision: true })
        {
            displayTitle = ShrsEvent.Title(await _raceSetService.GetRaceSetsAsync(series.Id), raceSet,
                registration.RaceSetLabel ?? DefaultRaceSetLabel);
        }
        var (lowestHeat, unrecorded) = UnrecordedBoats(heats, scored, competitors);
        return new RaceSetDetailsViewModel
        {
            DisplayTitle = displayTitle,
            ClubInitials = clubInitials,
            Id = raceSet.Id,
            SeriesId = series.Id,
            SeriesName = series.Name,
            SeriesPath = await ResultsPathAsync(clubInitials, series),
            RaceSetLabel = registration?.RaceSetLabel ?? DefaultRaceSetLabel,
            RaceLabel = registration?.RaceLabel ?? DefaultRaceLabel,
            Number = raceSet.Number,
            HeatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number),
            Date = heats.Select(h => h.Date).Where(d => d.HasValue).DefaultIfEmpty().Min(),
            CanMakeFinal = CanMakeFinal(heats),
            Heats = heats.Select((heat, index) =>
            {
                var inHigherHeats = isShrs ? [] : heats.Take(index)
                    .SelectMany(h => h.Scores ?? [])
                    .Select(s => s.CompetitorId)
                    .ToHashSet();
                return new RaceSetDetailsHeatViewModel
                {
                    Id = heat.Id,
                    StartName = heat.StartName,
                    State = heat.State,
                    Results = (heat.Scores ?? [])
                        .OrderBy(s => s.Place is > 0 && String.IsNullOrWhiteSpace(s.Code) ? 0 : 1)
                        .ThenBy(s => s.Place ?? int.MaxValue)
                        .Select(s => ToResult(s, heat.StartName, inHigherHeats.Contains(s.CompetitorId),
                            competitors, scored))
                        .Concat(heat == lowestHeat ? unrecorded : [])
                        .ToList()
                };
            }).ToList()
        };
    }

    // Once every heat that isn't abandoned has results, and some are still Preliminary.
    private static bool CanMakeFinal(List<Race> heats) =>
        heats.Any(h => h.State == Api.Enumerations.RaceState.Preliminary)
        && heats.All(h => h.State == Api.Enumerations.RaceState.Abandoned || h.Scores?.Count > 0);

    // A boat with no result in any heat is scored DNC in the lowest heat (HMS 3.4, SHRS):
    // shown there, once a heat has results. No heat and no boats before that.
    private static (Race LowestHeat, List<RaceSetDetailsResultViewModel> Boats) UnrecordedBoats(List<Race> heats,
        Dictionary<Guid, Core.FlatModel.FlatCalculatedScore> scored, Dictionary<Guid, Competitor> competitors)
    {
        var lowestHeat = heats.Any(h => h.Scores?.Count > 0)
            ? heats.LastOrDefault(h => h.State != Api.Enumerations.RaceState.Abandoned)
            : null;
        if (lowestHeat == null)
        {
            return (null, []);
        }
        var recorded = heats.SelectMany(h => h.Scores ?? []).Select(s => s.CompetitorId).ToHashSet();
        var boats = scored.Where(kv => !recorded.Contains(kv.Key))
            .Select(kv => Unrecorded(kv.Key, kv.Value, competitors))
            .OrderBy(r => r.SailNumber, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (lowestHeat, boats);
    }

    // A boat with no result in the race, as scored: DNC (or the system's default code).
    private static RaceSetDetailsResultViewModel Unrecorded(Guid competitorId,
        Core.FlatModel.FlatCalculatedScore result, IDictionary<Guid, Competitor> competitors)
    {
        competitors.TryGetValue(competitorId, out var competitor);
        return new RaceSetDetailsResultViewModel
        {
            CompetitorId = competitorId,
            SailNumber = competitor?.SailNumber,
            Name = competitor?.Name,
            CompetitorUrlName = competitor?.UrlName,
            Code = String.IsNullOrWhiteSpace(result.Code) ? "DNC" : result.Code,
            NotRecorded = true,
            Points = result.ScoreValue
        };
    }

    private static RaceSetDetailsResultViewModel ToResult(Score score, string startName, bool movedUp,
        IDictionary<Guid, Competitor> competitors, IDictionary<Guid, Core.FlatModel.FlatCalculatedScore> scored)
    {
        competitors.TryGetValue(score.CompetitorId, out var competitor);
        scored.TryGetValue(score.CompetitorId, out var result);
        return new RaceSetDetailsResultViewModel
        {
            CompetitorId = score.CompetitorId,
            SailNumber = competitor?.SailNumber,
            Name = competitor?.Name,
            CompetitorUrlName = competitor?.UrlName,
            Place = score.Place,
            Code = score.Code,
            MovedUp = movedUp,
            // The points go with the heat the boat was scored in.
            Points = !movedUp && result != null && (result.StartName == null || result.StartName == startName)
                ? result.ScoreValue
                : null
        };
    }

    public async Task<HeatEntryViewModel> GetHeatEntryAsync(string clubInitials, Guid raceSetId, Guid raceId)
    {
        var (raceSet, series) = await GetClubRaceSetAsync(clubInitials, raceSetId);
        var heats = raceSet.Races.OrderBy(r => r.StartRank).ToList();
        var index = heats.FindIndex(r => r.Id == raceId);
        if (index < 0)
        {
            return null;
        }
        var heat = heats[index];
        var above = index > 0 ? heats[index - 1] : null;
        var below = index < heats.Count - 1 ? heats[index + 1] : null;
        var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
        var registration = system == null ? null : ScoringCalculatorRegistry.Find(system.CalculatorType);
        var raceSetLabel = registration?.RaceSetLabel ?? DefaultRaceSetLabel;
        var raceLabel = registration?.RaceLabel ?? DefaultRaceLabel;
        var promoteCount = raceSet.Settings?.PromoteCount ?? system?.EffectiveSettings?.PromoteCount ?? 0;
        var heatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number);
        var runOn = heatScoring == HeatScoring.RunOn;
        var raceSets = await _raceSetService.GetRaceSetsAsync(series.Id);
        var promotions = new Promotions(_seriesService, series, raceSets, system);
        var promotedFromBelow = runOn && below != null
            ? await promotions.ForAsync(raceSet.Number, below, promoteCount)
            : PromotionResult.None;
        var promotedFromHere = runOn && above != null
            ? await promotions.ForAsync(raceSet.Number, heat, promoteCount)
            : PromotionResult.None;
        var tieBreakRanks = runOn && above != null && promoteCount > 0
            ? await TieBreakRanksAsync(promotions, raceSet.Number)
            : new Dictionary<Guid, int>();

        // The heat's division, when one was confirmed: its scheduled boats, and the withdrawn.
        var entries = await _raceSetService.GetEntriesAsync(heats.Select(h => h.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var heatEntries = EntriesIn(entries, heat.Id);
        var scheduled = heatEntries
            .Where(e => e.Reason != Api.Enumerations.RaceEntryReason.Withdrawn)
            .Select(e => e.CompetitorId)
            .ToList();
        var withdrawnSailNumbers = await WithdrawnSailNumbersAsync(series.ClubId, heatEntries
            .Where(e => e.Reason == Api.Enumerations.RaceEntryReason.Withdrawn)
            .Select(e => e.CompetitorId)
            .ToList());

        var isShrs = registration?.ShrsHeatDivision ?? false;
        var labels = (RaceSet: raceSetLabel, Race: raceLabel);
        var (expected, expectedFrom) = isShrs
            ? await ShrsExpectedAsync(series, raceSets, raceSet, heats.Count, heat, labels.RaceSet)
            : await HmsExpectedAsync(series, raceSet, heat, heatScoring, labels);

        // An SHRS finals race's heats are its fleets: "Final 2 · Gold".
        var heatTitle = isShrs && ShrsEvent.IsFinal(raceSet) ? heat.StartName : $"{raceLabel} {heat.StartName}";
        var title = isShrs
            ? $"{ShrsEvent.Title(raceSets, raceSet, raceSetLabel)} · {heatTitle}"
            : $"{raceSetLabel} {raceSet.Number} · {heatTitle}";
        var (nextRaceTitle, nextHeats, nextRacePlanned) = isShrs
            ? await ShrsNextHeatsAsync(series, system, raceSets, raceSet, heat, raceSetLabel)
            : (null, new List<HeatEntryNextHeatViewModel>(), false);

        return new HeatEntryViewModel
        {
            Title = title,
            NextRaceTitle = nextRaceTitle,
            NextHeats = nextHeats,
            NextRacePlanned = nextRacePlanned,
            RaceSetLabel = raceSetLabel,
            RaceLabel = raceLabel,
            RaceSetNumber = raceSet.Number,
            StartName = heat.StartName,
            HeatScoring = heatScoring,
            PromoteCount = promoteCount,
            RaceSetPagePath = $"/{clubInitials}/RaceSet/Index?seriesId={series.Id}#raceset-{raceSet.Number}",
            Heats = heats.Select(h => new RaceSetHeatViewModel
            {
                Id = h.Id,
                Name = h.Name,
                StartName = h.StartName,
                StartRank = h.StartRank,
                State = h.State,
                Date = h.Date,
                BoatCount = h.Scores?.Count ?? 0
            }).ToList(),
            ExpectedBoatIds = scheduled.Count > 0 ? scheduled : expected,
            ExpectedAreScheduled = scheduled.Count > 0,
            ExpectedFrom = scheduled.Count > 0 ? null : expectedFrom,
            ExpectedHint = scheduled.Count > 0 || isShrs || expected.Count == 0
                ? null
                : $"No result in {raceSetLabel} {raceSet.Number} yet",
            WithdrawnSailNumbers = withdrawnSailNumbers,
            HeatBelowName = runOn ? below?.StartName : null,
            MovingUpIds = promotedFromBelow.MovingUp.ToList(),
            MovingUpTiedIds = promotedFromBelow.Tied.ToList(),
            MovingUpTiedPlaces = promotedFromBelow.TiedPlaces,
            HeatAboveName = runOn ? above?.StartName : null,
            HeatAboveHasResults = runOn && above?.Scores?.Count > 0,
            HeatAboveBoatIds = runOn && above != null
                ? (above.Scores ?? []).Select(s => s.CompetitorId).ToList()
                : [],
            SavedMovingUpIds = promotedFromHere.MovingUp.ToList(),
            TieBreakRanks = tieBreakRanks,
            TieCodes = TieCodes(system)
        };
    }

    private static async Task<Dictionary<Guid, int>> TieBreakRanksAsync(Promotions promotions, int raceSetNumber)
    {
        var records = await promotions.RecordsAsync(raceSetNumber);
        return records.Values.Any(r => r.Count > 0)
            ? HmsPromotion.Ranks(records.Keys, HmsDivision.EventTieBreak(records))
            : new Dictionary<Guid, int>();
    }

    private async Task<List<string>> WithdrawnSailNumbersAsync(Guid clubId, List<Guid> withdrawnIds)
    {
        if (withdrawnIds.Count == 0)
        {
            return [];
        }
        var clubCompetitors = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id);
        return withdrawnIds
            .Select(id => clubCompetitors.TryGetValue(id, out var c) ? SailNumberOrName(c) : "A boat")
            .ToList();
    }

    // HMS, without a division. Heats scored separately (Race 1): the fleet's boats with no result
    // yet in any of this RaceSet's heats, so the last heats show who's still to place. Heats run
    // on: none. They're re-formed from each race's results, so the heat of the same name in the
    // race before is a poor guess; the boats moving up from the heat below are marked instead.
    private async Task<(List<Guid> Expected, string From)> HmsExpectedAsync(Series series, RaceSet raceSet,
        Race heat, HeatScoring heatScoring, (string RaceSet, string Race) labels)
    {
        if (heatScoring != HeatScoring.Separately)
        {
            return ([], null);
        }
        var placed = raceSet.Races
            .Where(r => r.Id != heat.Id)
            .SelectMany(r => r.Scores ?? [])
            .Select(s => s.CompetitorId)
            .ToHashSet();
        var fleetId = heat.Fleet?.Id ?? series.FleetId;
        var boats = await _competitorService.GetCompetitorsAsync(series.ClubId, fleetId, false) ?? [];
        var expected = boats.Select(c => c.Id).Where(id => !placed.Contains(id)).ToList();
        return (expected, $"no result in {labels.RaceSet} {raceSet.Number} yet");
    }

    // SHRS, without a division: a qualifying heat's boats by the movement table from the race
    // before; a finals fleet's boats in its finals race before.
    private async Task<(List<Guid> Expected, string From)> ShrsExpectedAsync(Series series, IList<RaceSet> raceSets,
        RaceSet raceSet, int heatCount, Race heat, string raceSetLabel)
    {
        bool final = ShrsEvent.IsFinal(raceSet);
        var previous = raceSets
            .Where(rs => rs.Number < raceSet.Number && ShrsEvent.IsFinal(rs) == final)
            .Where(rs => rs.Races.Any(r => r.StartName == heat.StartName || !final))
            .OrderByDescending(rs => rs.Number)
            .FirstOrDefault();
        if (previous == null)
        {
            return ([], null);
        }
        if (!final)
        {
            var sailNumbers = await SailNumbersAsync(series.ClubId);
            var method = ShrsEvent.Movement(raceSets.Where(rs => rs.Number <= raceSet.Number));
            var moved = previous.Races
                .Where(r => r.State != Api.Enumerations.RaceState.Abandoned)
                .SelectMany(r => ShrsEvent.NextHeats(r, heatCount, sailNumbers, method))
                .Where(n => n.Heat == heat.StartRank)
                .Select(n => n.CompetitorId)
                .Distinct()
                .ToList();
            return (moved, moved.Count > 0 ? $"the movement table from {ShrsEvent.Title(raceSets, previous, raceSetLabel)}" : null);
        }
        var previousHeat = previous.Races.FirstOrDefault(r => r.StartName == heat.StartName);
        if (previousHeat == null)
        {
            return ([], null);
        }
        return ((previousHeat.Scores ?? []).Select(s => s.CompetitorId).Distinct().ToList(),
            $"{heat.StartName} in {ShrsEvent.Title(raceSets, previous, raceSetLabel)}");
    }

    // SHRS, a qualifying heat with results: each boat's heat in the next qualifying race, by
    // the movement table for that race's heats (the next race's if it exists, else this one's),
    // or as set when the next race was planned ahead (3.2). None after the last qualifying race
    // (the system's QualifyingRaces) or once finals exist.
    private async Task<(string Title, List<HeatEntryNextHeatViewModel> Heats, bool Planned)> ShrsNextHeatsAsync(
        Series series, ScoringSystem system, IList<RaceSet> raceSets, RaceSet raceSet, Race heat, string raceSetLabel)
    {
        var none = (default(string), new List<HeatEntryNextHeatViewModel>(), false);
        if (ShrsEvent.IsFinal(raceSet) || !(heat.Scores?.Count > 0) || raceSets.Any(ShrsEvent.IsFinal))
        {
            return none;
        }
        var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).OrderBy(rs => rs.Number).ToList();
        var index = qualifying.FindIndex(rs => rs.Id == raceSet.Id);
        if (system?.EffectiveSettings?.QualifyingRaces is int races && index + 1 >= races)
        {
            return none;
        }
        var next = index + 1 < qualifying.Count ? qualifying[index + 1] : null;
        var nextHeats = next?.Races.OrderBy(r => r.StartRank).ToList();
        var heatCount = nextHeats?.Count > 0 ? nextHeats.Count : raceSet.Races.Count;
        var numbered = !(system?.EffectiveSettings?.LetteredHeats ?? false);
        string HeatName(int number) =>
            nextHeats?.FirstOrDefault(r => r.StartRank == number)?.StartName
            ?? Core.Services.RaceSetService.StartNameFor(number, numbered);
        var plannedHeat = next != null && next.Settings?.Movement == null && nextHeats.Count > 0
            ? await PlannedHeatsAsync(nextHeats)
            : null;
        var sailNumbers = await SailNumbersAsync(series.ClubId);
        var nextList = ShrsEvent.NextHeats(heat, heatCount, sailNumbers, ShrsEvent.Movement(raceSets))
            .Select(n => new HeatEntryNextHeatViewModel
            {
                Position = n.Position,
                SailNumber = n.SailNumber,
                Result = n.Place,
                NextHeat = plannedHeat == null ? HeatName(n.Heat) : plannedHeat.GetValueOrDefault(n.CompetitorId, "–")
            })
            .ToList();
        return ($"{raceSetLabel} {index + 2}", nextList, plannedHeat != null);
    }

    // A next race planned ahead: each boat's heat as set; null unless every heat has boats.
    private async Task<Dictionary<Guid, string>> PlannedHeatsAsync(List<Race> nextHeats)
    {
        var entries = await _raceSetService.GetEntriesAsync(nextHeats.Select(r => r.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        if (!nextHeats.All(r => entries.TryGetValue(r.Id, out var list) && list.Count > 0))
        {
            return null;
        }
        return nextHeats
            .SelectMany(r => entries[r.Id].Select(e => (e.CompetitorId, r.StartName)))
            .GroupBy(x => x.CompetitorId)
            .ToDictionary(g => g.Key, g => g.First().StartName);
    }

    // Sail number, else name, by competitor.
    private async Task<Func<Guid, string>> SailNumbersAsync(Guid clubId)
    {
        var names = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id, c => String.IsNullOrWhiteSpace(c.SailNumber) ? c.Name : c.SailNumber);
        return id => names.TryGetValue(id, out var name) ? name : "";
    }

    // The system's codes that tie a boat with the boat ahead; TIE when it has none.
    private static List<string> TieCodes(ScoringSystem system)
    {
        var codes = (system?.ScoreCodes ?? [])
            .Concat(system?.InheritedScoreCodes ?? [])
            .Where(c => !String.IsNullOrWhiteSpace(c.Name) && Core.Scoring.Formulas.TieFormula.IsTie(c))
            .Select(c => c.Name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return codes.Count > 0 ? codes : [HmsPromotion.TieCode];
    }

    // Sail number, else name, for Verify's messages.
    private async Task<Func<Guid, string>> GetBoatNamesAsync(Guid clubId, IEnumerable<RaceSet> raceSets)
    {
        if (!raceSets.Any(rs => rs.Races.Any(r => r.Scores?.Count > 0)))
        {
            return _ => "";
        }
        var names = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id, c => String.IsNullOrWhiteSpace(c.SailNumber) ? c.Name : c.SailNumber);
        return id => names.TryGetValue(id, out var name) ? name : "A boat";
    }

    // What every RaceSet on the Races and heats page is shown with.
    private sealed record RaceSetItemContext(
        IList<RaceSet> RaceSets,
        bool IsShrs,
        string RaceSetLabel,
        string RaceLabel,
        int? SystemPromoteCount,
        IEnumerable<Guid> EventBoatIds,
        Func<Guid, string> BoatName,
        RaceSetLimits Limits,
        IDictionary<Guid, IList<RaceEntry>> Entries,
        IReadOnlyDictionary<Guid, PromotionResult> Promotions);

    // checks: SHRS's, worked out for the whole event; otherwise RaceSetVerifier's for this RaceSet.
    private static RaceSetItemViewModel ToItem(RaceSet raceSet, RaceSetItemContext context,
        IReadOnlyList<RaceSetCheck> checks = null) => new()
    {
        Id = raceSet.Id,
        Number = raceSet.Number,
        Title = context.IsShrs
            ? ShrsEvent.Title(context.RaceSets, raceSet, context.RaceSetLabel)
            : $"{context.RaceSetLabel} {raceSet.Number}",
        IsFinal = context.IsShrs && ShrsEvent.IsFinal(raceSet),
        HeatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number),
        PromoteCount = raceSet.Settings?.PromoteCount,
        EffectivePromoteCount = raceSet.Settings?.PromoteCount ?? context.SystemPromoteCount,
        Checks = (checks ?? RaceSetVerifier
            .Verify(raceSet, context.EventBoatIds, raceSet.Settings?.PromoteCount ?? context.SystemPromoteCount ?? 0,
                context.RaceLabel, context.BoatName, new RaceSetVerifyOptions(context.Limits, context.Entries,
                    heat => context.Promotions.TryGetValue(heat.Id, out var promoted) ? promoted : PromotionResult.None)))
            .Select(c => new RaceSetCheckViewModel { IsProblem = c.IsProblem, Message = c.Message })
            .ToList(),
        Heats = raceSet.Races.OrderBy(r => r.StartRank ?? int.MaxValue).Select(r => new RaceSetHeatViewModel
        {
            Id = r.Id,
            Name = r.Name,
            StartName = r.StartName,
            StartRank = r.StartRank,
            State = r.State,
            Date = r.Date,
            BoatCount = r.Scores?.Count ?? 0,
            ScheduledCount = context.Entries.TryGetValue(r.Id, out var heatEntries)
                ? heatEntries.Count(e => e.Reason != Api.Enumerations.RaceEntryReason.Withdrawn)
                : 0
        }).ToList()
    };

    private async Task<ScoringCalculatorRegistration> GetRegistrationAsync(Series series)
    {
        var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
        return system == null ? null : ScoringCalculatorRegistry.Find(system.CalculatorType);
    }

    private async Task<Series> GetClubSeriesAsync(string clubInitials, Guid seriesId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetOneSeriesAsync(seriesId);
        if (series == null || series.ClubId != clubId)
        {
            throw new UnauthorizedAccessException("The series isn't the club's.");
        }
        return series;
    }

    private async Task<(RaceSet RaceSet, Series Series)> GetClubRaceSetAsync(string clubInitials, Guid raceSetId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId);
        if (raceSet == null || raceSet.ClubId != clubId)
        {
            throw new UnauthorizedAccessException("The RaceSet isn't the club's.");
        }
        return (raceSet, await GetClubSeriesAsync(clubInitials, raceSet.SeriesId));
    }
}
