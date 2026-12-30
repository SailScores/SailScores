using Humanizer;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Core.Services;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;

namespace SailScores.Web.Services;

public class HeatDivisionPageService : IHeatDivisionPageService
{
    // Between a boat's sail number and its name in its label.
    public const string Separator = " · ";

    private readonly Core.Services.IClubService _clubService;
    private readonly Core.Services.ISeriesService _seriesService;
    private readonly IScoringService _scoringService;
    private readonly Core.Services.ICompetitorService _competitorService;
    private readonly IRaceSetService _raceSetService;
    private readonly IHeatDivisionService _divisionService;
    private readonly Core.Services.IRegattaService _regattaService;
    private readonly IShrsDivisionService _shrsDivisionService;

    public HeatDivisionPageService(
        Core.Services.IClubService clubService,
        Core.Services.ISeriesService seriesService,
        IScoringService scoringService,
        Core.Services.ICompetitorService competitorService,
        IRaceSetService raceSetService,
        IHeatDivisionService divisionService,
        Core.Services.IRegattaService regattaService,
        IShrsDivisionService shrsDivisionService)
    {
        _shrsDivisionService = shrsDivisionService;
        _clubService = clubService;
        _seriesService = seriesService;
        _scoringService = scoringService;
        _competitorService = competitorService;
        _raceSetService = raceSetService;
        _divisionService = divisionService;
        _regattaService = regattaService;
    }

    public async Task<HeatDivisionViewModel> GetAsync(string clubInitials, Guid seriesId, HeatDivisionQuery query)
    {
        query ??= new HeatDivisionQuery();
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetOneSeriesAsync(seriesId);
        if (series == null || series.ClubId != clubId)
        {
            return null;
        }
        var registration = await GetRegistrationAsync(series);
        var raceSetLabel = registration?.RaceSetLabel ?? "Race";
        var raceLabel = registration?.RaceLabel ?? "Heat";
        var fleets = (await _clubService.GetAllFleets(clubId) ?? [])
            .Where(f => f.IsActive || f.Id == series.FleetId)
            .OrderBy(f => f.Name)
            .ToList();
        var model = new HeatDivisionViewModel
        {
            ClubInitials = clubInitials,
            SeriesId = series.Id,
            SeriesName = series.Name,
            IndexPath = $"/{clubInitials}/RaceSet/Index?seriesId={series.Id}",
            RaceSetLabel = raceSetLabel,
            RaceLabel = raceLabel,
            Query = query,
            FleetOptions = fleets
        };
        if (registration?.ShrsHeatDivision ?? false)
        {
            return await GetShrsAsync(model, clubId, series, query, fleets);
        }
        if (!(registration?.HmsHeatDivision ?? false))
        {
            model.Problem = "This series' scoring system doesn't divide the fleet into heats.";
            return model;
        }

        return await GetHmsAsync(model, clubId, series, query, fleets);
    }

    // HMS: Race 1 seeded, later races from the race before by the schedule (IHeatDivisionService).
    private async Task<HeatDivisionViewModel> GetHmsAsync(HeatDivisionViewModel model, Guid clubId, Series series,
        HeatDivisionQuery query, IList<Fleet> fleets)
    {
        var fleetId = query.FleetId ?? series.FleetId ?? (fleets.Count == 1 ? fleets[0].Id : null);
        var plan = await _divisionService.ProposeAsync(series.Id, Choices(query, fleetId, plan: null));
        if (plan.Kind == HeatDivisionKind.Seeding && (query.Seeded?.Count ?? 0) > 0)
        {
            plan = await _divisionService.ProposeAsync(series.Id, Choices(query, fleetId, plan));
        }

        // Re-dividing opens on the heats as confirmed, with the choices they were made with;
        // the choices form divides again.
        var saved = IsFirstOpen(query) ? await SavedDivisionAsync(plan.TargetRaceSetId) : null;
        if (saved != null)
        {
            var inHeats = saved.Heats.SelectMany(h => h).ToHashSet();
            query = new HeatDivisionQuery
            {
                FleetId = query.FleetId,
                Heats = saved.Heats.Count,
                Schedule = saved.Settings?.PromoteCount is int promote
                    ? plan.ScheduleOptions.Cast<HmsSchedule?>().FirstOrDefault(s => HmsSchedules.PromoteCount(s.Value) == promote)
                    : null,
                WithdrawChosen = plan.WithdrawalCandidates.Count > 0,
                Withdraw = saved.Withdrawn.Where(plan.WithdrawalCandidates.Contains).ToList(),
                Returning = plan.Withdrawn.Where(inHeats.Contains).ToList()
            };
            model.Query = query;
            model.ShowsSaved = true;
            plan = await _divisionService.ProposeAsync(series.Id, Choices(query, fleetId, plan));
        }

        var boats = new BoatViews(await KnownBoatsAsync(clubId, plan, plan.FleetId ?? fleetId));

        model.TargetNumber = plan.TargetNumber;
        model.ReplacesExisting = plan.TargetRaceSetId != null;
        model.FromNumber = plan.FromNumber;
        model.Kind = plan.Kind;
        model.Problem = plan.Problem;
        model.Schedule = plan.Schedule;
        model.ScheduleOptions = plan.ScheduleOptions.ToList();
        model.HeatCount = plan.Proposal.Heats.Count;
        model.HeatCountOptions = plan.Proposal.HeatCountOptions.ToList();
        model.FleetId = plan.FleetId;
        model.Date = await DefaultDateAsync(series, await LastHeatDateAsync(series.Id));
        var withdrawnNow = plan.Proposal.Withdrawn.ToHashSet();
        model.Candidates = plan.WithdrawalCandidates
            .Select(id => boats.View(id, withdrawnNow.Contains(id)))
            .ToList();
        model.Withdrawn = plan.Withdrawn
            .Select(id => boats.View(id, plan.Returning.Contains(id)))
            .ToList();
        model.WithdrawalRequired = plan.Proposal.WithdrawalRequired;
        model.Notes = plan.Proposal.TiesAcrossHeats.Select(tie =>
            $"{String.Join(" and ", tie.Select(boats.Sail))} are tied "
            + $"across a {model.RaceLabel.ToLowerInvariant()} boundary (HMS 1.5(a)). Decide by a coin toss and move "
            + "boats below if needed.").ToList();
        model.FleetBoats = boats.Sorted();
        model.SeededBoats = (query.Seeded ?? []).Where(boats.Contains).Distinct().Select(id => boats.View(id)).ToList();

        var heats = plan.Proposal.Heats.Select(h => h.ToList()).ToList();
        var withdrawn = plan.Withdrawn.Except(plan.Returning)
            .Concat(plan.Proposal.Withdrawn)
            .Distinct()
            .ToList();
        // A refused confirmation shows the division as the scorer posted it.
        if (Posted(query, heats.Count, boats.Contains, HmsSchedules.MaxHeats) is { } posted)
        {
            heats = posted.Heats;
            withdrawn = posted.Withdrawn;
        }
        else if (saved != null)
        {
            heats = saved.Heats.Select(h => h.Where(boats.Contains).ToList()).ToList();
            withdrawn = saved.Withdrawn.Where(boats.Contains).ToList();
            model.HeatCount = heats.Count;
            if (!model.HeatCountOptions.Contains(heats.Count))
            {
                model.HeatCountOptions = model.HeatCountOptions.Append(heats.Count).Order().ToList();
            }
            // The proposal's ties were decided when the heats were confirmed.
            model.Notes = [];
        }
        model.Heats = heats.Select((heat, i) => new HeatDivisionHeatViewModel
        {
            StartName = RaceSetService.StartNameFor(i + 1),
            Boats = heat.Select(id => boats.View(id)).ToList()
        }).ToList();
        model.WithdrawnBoats = withdrawn.Select(id => boats.View(id)).ToList();
        var placed = heats.SelectMany(h => h).Concat(withdrawn).ToHashSet();
        model.UnplacedBoats = model.FleetBoats.Where(b => !placed.Contains(b.Id)).ToList();
        return model;
    }

    public async Task<int> ConfirmAsync(string clubInitials, Guid seriesId, HeatDivisionForm form, string updatedBy)
    {
        ArgumentNullException.ThrowIfNull(form);
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetOneSeriesAsync(seriesId);
        if (series == null || series.ClubId != clubId)
        {
            throw new UnauthorizedAccessException("The series isn't the club's.");
        }
        var registration = await GetRegistrationAsync(series);
        if (registration?.ShrsHeatDivision ?? false)
        {
            return await ConfirmShrsAsync(clubId, series, form, registration, updatedBy);
        }
        if (!(registration?.HmsHeatDivision ?? false))
        {
            throw new RaceSetRuleException("This series' scoring system doesn't divide the fleet into heats.");
        }

        var plan = await _divisionService.ProposeAsync(series.Id, Choices(form, form.FleetId ?? series.FleetId, plan: null));
        bool unfinishedRaceBefore = plan.FromRaceSetId != null && plan.Proposal.Heats.Count == 0 && plan.Problem != null;
        if (unfinishedRaceBefore)
        {
            throw new RaceSetRuleException(plan.Problem);
        }

        var fleetId = plan.FleetId ?? form.FleetId;
        var known = (await KnownBoatsAsync(clubId, plan, fleetId)).Select(b => b.Id).ToHashSet();
        var problems = new List<string>();
        var (heats, withdrawn) = ParsePlacements(form.Placement, known.Contains, problems, HmsSchedules.MaxHeats);
        if (problems.Count > 0)
        {
            throw new RaceSetRuleException(String.Join(" ", problems.Distinct()));
        }

        var inHeats = heats.SelectMany(h => h).ToHashSet();
        await _divisionService.ConfirmAsync(series.Id, new HeatDivisionConfirmation
        {
            Schedule = plan.Kind == HeatDivisionKind.Seeding ? null : form.Schedule ?? plan.Schedule,
            Heats = heats,
            Withdrawn = withdrawn,
            Returned = plan.Withdrawn.Where(inHeats.Contains).ToList(),
            FleetId = fleetId,
            Date = (form.Date ?? DateTime.Today).Date,
            RaceSetLabel = registration.RaceSetLabel ?? "Race",
            StartLabel = registration.RaceLabel ?? "Heat"
        }, updatedBy);
        await _seriesService.UpdateSeriesResults(series.Id, updatedBy);
        return plan.TargetNumber;
    }

    // SHRS: Race 1 seeded, later races by the movement table, or the finals fleets from the
    // qualifying ranking (IShrsDivisionService). The same heat lists to edit as HMS, without a
    // withdrawn list: a withdrawn boat stays in its heat and is scored DNC (or RET).
    private async Task<HeatDivisionViewModel> GetShrsAsync(HeatDivisionViewModel model, Guid clubId, Series series,
        HeatDivisionQuery query, IList<Fleet> fleets)
    {
        model.IsShrs = true;
        var fleetId = query.FleetId ?? series.FleetId ?? (fleets.Count == 1 ? fleets[0].Id : null);
        var plan = await _shrsDivisionService.ProposeAsync(series.Id, ShrsChoices(query, fleetId));
        // Re-dividing a qualifying race opens on its heats as confirmed.
        var saved = IsFirstOpen(query) && plan.Kind is ShrsDivisionKind.Seeding or ShrsDivisionKind.Movement
            ? await SavedDivisionAsync(plan.TargetRaceSetId)
            : null;
        if (saved != null)
        {
            query = new HeatDivisionQuery
            {
                FleetId = query.FleetId,
                Heats = saved.Heats.Count,
                Method = saved.Settings?.Movement
            };
            model.Query = query;
            model.ShowsSaved = true;
            plan = await _shrsDivisionService.ProposeAsync(series.Id, ShrsChoices(query, fleetId));
        }
        var finals = plan.Kind == ShrsDivisionKind.Finals;
        var known = await KnownBoatsAsync(clubId, plan.Boats, finals ? null : plan.FleetId ?? fleetId);
        var raceWord = model.RaceLabel.ToLowerInvariant();
        var boats = new BoatViews(known, id => ShrsDetail(plan, id, raceWord));

        model.ShrsKind = plan.Kind;
        model.Kind = plan.Kind == ShrsDivisionKind.Seeding ? HeatDivisionKind.Seeding : HeatDivisionKind.AfterSeeded;
        model.TargetTitle = plan.TargetTitle;
        model.FromTitle = plan.FromTitle;
        model.ReplacesExisting = plan.TargetRaceSetId != null;
        model.Problem = plan.Problem;
        model.HeatCount = plan.Heats.Count;
        model.HeatCountOptions = plan.HeatCountOptions.ToList();
        model.FleetId = plan.FleetId;
        model.Date = await DefaultDateAsync(series, await LastHeatDateAsync(series.Id));
        model.Method = plan.Method;
        model.MethodOptions = plan.MethodOptions.ToList();
        model.CanDivideIntoFinals = plan.CanDivideIntoFinals;
        model.QualifyingComplete = plan.QualifyingComplete;
        model.IncompleteQualifying = plan.IncompleteQualifying.ToList();
        var withdrawnNow = plan.Withdrawn.ToHashSet();
        model.Candidates = plan.WithdrawalCandidates.Select(id => boats.View(id, withdrawnNow.Contains(id))).ToList();
        model.FleetBoats = boats.Sorted();
        model.SeededBoats = (query.Seeded ?? []).Where(boats.Contains).Distinct().Select(id => boats.View(id)).ToList();
        model.Notes = ShrsNotes(plan, raceWord, boats.Sail, saved != null);

        var heats = plan.Heats.Select(h => h.ToList()).ToList();
        if (Posted(query, heats.Count, boats.Contains, RaceSetService.MaxStarts) is { } posted)
        {
            heats = posted.Heats;
        }
        else if (saved != null)
        {
            heats = saved.Heats.Select(h => h.Where(boats.Contains).ToList()).ToList();
        }
        string HeatName(int i) => ShrsHeatName(plan, i, finals);
        model.Heats = heats.Select((heat, i) => new HeatDivisionHeatViewModel
        {
            StartName = HeatName(i),
            Title = finals ? HeatName(i) : $"{model.RaceLabel} {HeatName(i)}",
            Boats = heat.Select(id => boats.View(id)).ToList()
        }).ToList();
        var placed = heats.SelectMany(h => h).ToHashSet();
        model.UnplacedBoats = model.FleetBoats.Where(b => !placed.Contains(b.Id)).ToList();

        if (finals && plan.Ranking != null)
        {
            model.RankingRaces = plan.RankingRaces.ToList();
            model.RankingDiscards = plan.RankingDiscards;
            model.TemporaryDiscard = plan.TemporaryDiscard;
            model.Ranking = ShrsRanking(plan, heats, boats, HeatName, withdrawnNow);
        }
        return model;
    }

    // The detail shown with a boat: its result in the race before, or that it didn't sail it.
    private static string ShrsDetail(ShrsDivisionPlan plan, Guid id, string raceWord)
    {
        if (plan.Before.TryGetValue(id, out var before))
        {
            var heat = $"{raceWord} {before.Heat}";
            return Int32.TryParse(before.Result, out var place)
                ? $"{place.Ordinalize()} in {heat}"
                : $"{before.Result} in {heat}, {before.Position.Ordinalize()} for movement";
        }
        return plan.Kind is ShrsDivisionKind.Movement or ShrsDivisionKind.Planned && plan.NewBoats.Contains(id)
            ? $"not in {plan.FromTitle}"
            : null;
    }

    // showsSaved: the heats are as confirmed, so where movement puts new boats doesn't apply.
    private static List<string> ShrsNotes(ShrsDivisionPlan plan, string raceWord, Func<Guid, string> sail,
        bool showsSaved)
    {
        var finals = plan.Kind == ShrsDivisionKind.Finals;
        var notes = plan.TiesAcrossFleets.Select(tie =>
            $"{String.Join(" and ", tie.Select(sail))} are tied in the qualifying ranking across a fleet boundary, "
            + "and the tie-break doesn't separate them. Decide which sails in the higher fleet, and move boats if needed.")
            .ToList();
        var newBoats = showsSaved ? null : NewBoatsNote(plan, raceWord, sail);
        if (newBoats != null)
        {
            notes.Add(newBoats);
        }
        if (!finals && plan.LaterPlanned.Count > 0)
        {
            notes.Add($"{String.Join(", ", plan.LaterPlanned)} "
                + (plan.LaterPlanned.Count == 1 ? "is planned and keeps its heats." : "are planned and keep their heats."));
        }
        if (finals && plan.IncompleteQualifying.Count > 0)
        {
            notes.Add($"{String.Join(", ", plan.IncompleteQualifying)} {(plan.IncompleteQualifying.Count == 1 ? "isn't" : "aren't")} "
                + "complete, so the ranking leaves it out, and it won't count once the finals have results.");
        }
        return notes;
    }

    // Boats that didn't sail the race moved from: where movement or the plan puts them.
    private static string NewBoatsNote(ShrsDivisionPlan plan, string raceWord, Func<Guid, string> sail)
    {
        if (plan.NewBoats.Count == 0)
        {
            return null;
        }
        var one = plan.NewBoats.Count == 1;
        var placed = plan.Kind switch
        {
            ShrsDivisionKind.Movement => $"{(one ? "it joins" : "they join")} the smallest {raceWord}",
            ShrsDivisionKind.Planned => $"{(one ? "it fills" : "they fill")} the smallest {raceWord}s",
            _ => null
        };
        return placed == null
            ? null
            : $"{String.Join(", ", plan.NewBoats.Select(sail))} didn't sail {plan.FromTitle}: {placed}.";
    }

    // A heat's name: the plan's, or the next finals fleet or heat name past those.
    private static string ShrsHeatName(ShrsDivisionPlan plan, int index, bool finals)
    {
        if (index < plan.HeatNames.Count)
        {
            return plan.HeatNames[index];
        }
        return finals ? ShrsFinals.FleetName(index + 1) : RaceSetService.StartNameFor(index + 1, true);
    }

    // The qualifying ranking the finals fleets come from, with each boat's fleet as divided.
    private static List<HeatDivisionRankingRowViewModel> ShrsRanking(ShrsDivisionPlan plan, List<List<Guid>> heats,
        BoatViews boats, Func<int, string> heatName, HashSet<Guid> withdrawnNow)
    {
        var fleetOf = heats.SelectMany((h, i) => h.Select(id => (id, i))).GroupBy(x => x.id)
            .ToDictionary(g => g.Key, g => g.First().i);
        return plan.Ranking.Boats.Select((id, i) => new HeatDivisionRankingRowViewModel
        {
            Rank = i + 1,
            Label = boats.LabelOf(id),
            Total = plan.Ranking.Totals.GetValueOrDefault(id),
            Excluded = (plan.Ranking.Excluded.GetValueOrDefault(id) ?? new HashSet<int>())
                .Where(r => r >= 1 && r <= plan.RankingRaces.Count)
                .OrderBy(r => r)
                .Select(r => plan.RankingRaces[r - 1])
                .ToList(),
            Fleet = fleetOf.TryGetValue(id, out var f) ? heatName(f) : null,
            Withdrawn = withdrawnNow.Contains(id)
        }).ToList();
    }

    private async Task<int> ConfirmShrsAsync(Guid clubId, Series series, HeatDivisionForm form,
        ScoringCalculatorRegistration registration, string updatedBy)
    {
        var plan = await _shrsDivisionService.ProposeAsync(series.Id, ShrsChoices(form, form.FleetId ?? series.FleetId));
        if (plan.Heats.Count == 0 && plan.Problem != null)
        {
            throw new RaceSetRuleException(plan.Problem);
        }
        var fleetId = plan.FleetId ?? form.FleetId;
        var known = (await KnownBoatsAsync(clubId, plan.Boats,
            plan.Kind == ShrsDivisionKind.Finals ? null : fleetId)).Select(b => b.Id).ToHashSet();
        var problems = new List<string>();
        var (heats, _) = ParsePlacements(form.Placement, known.Contains, problems, RaceSetService.MaxStarts);
        if (problems.Count > 0)
        {
            throw new RaceSetRuleException(String.Join(" ", problems.Distinct()));
        }
        var raceSetId = await _shrsDivisionService.ConfirmAsync(series.Id, new ShrsDivisionConfirmation
        {
            Kind = plan.Kind,
            Heats = heats,
            Method = plan.Method,
            FleetId = fleetId,
            Date = (form.Date ?? DateTime.Today).Date,
            RaceSetLabel = registration.RaceSetLabel ?? "Race",
            StartLabel = registration.RaceLabel ?? "Heat"
        }, updatedBy);
        await _seriesService.UpdateSeriesResults(series.Id, updatedBy);
        return (await _raceSetService.GetRaceSetAsync(raceSetId))?.Number ?? 0;
    }

    private static ShrsDivisionChoices ShrsChoices(HeatDivisionQuery query, Guid? fleetId) => new()
    {
        Heats = query.Heats,
        FleetId = fleetId,
        Seeded = (query.Seeded ?? []).Distinct().ToList(),
        Method = query.Method,
        Finals = query.Finals,
        Withdraw = (query.Withdraw ?? []).ToList(),
        Ahead = query.Ahead
    };

    // The heats' date: the last heat's, or else today if the regatta (or the series' date
    // restriction or season) includes it, or else the nearest day of it.
    private async Task<DateTime> DefaultDateAsync(Series series, DateTime? lastHeatDate)
    {
        var (start, end) = await DateRangeAsync(series);
        var date = (lastHeatDate ?? DateTime.Today).Date;
        if (start.HasValue && date < start.Value.Date)
        {
            return start.Value.Date;
        }
        if (end.HasValue && date > end.Value.Date)
        {
            return end.Value.Date;
        }
        return date;
    }

    private async Task<(DateTime? Start, DateTime? End)> DateRangeAsync(Series series)
    {
        var regatta = await _regattaService.GetRegattaForSeriesAsync(series.Id);
        if (regatta?.StartDate != null || regatta?.EndDate != null)
        {
            return (regatta.StartDate, regatta.EndDate ?? regatta.StartDate);
        }
        if (series.DateRestricted == true && (series.EnforcedStartDate != null || series.EnforcedEndDate != null))
        {
            return (series.EnforcedStartDate?.ToDateTime(TimeOnly.MinValue),
                series.EnforcedEndDate?.ToDateTime(TimeOnly.MinValue));
        }
        var season = series.Season ?? regatta?.Season;
        return season == null ? (null, null) : (season.Start, season.End);
    }

    // The seeded boats are passed once the plan's boats are known, so that a boat no longer in
    // the fleet is dropped.
    private static HeatDivisionChoices Choices(HeatDivisionQuery query, Guid? fleetId, HeatDivisionPlan plan) => new()
    {
        Schedule = query.Schedule,
        Heats = query.Heats,
        FleetId = fleetId,
        Seeded = plan == null
            ? []
            : (query.Seeded ?? []).Where(id => plan.Boats.Any(b => b.Id == id)).Distinct().ToList(),
        Withdraw = query.WithdrawChosen ? (query.Withdraw ?? []).ToList() : null,
        Returning = (query.Returning ?? []).ToList()
    };

    // Every boat the scorer can place: the event's, and the fleet's active boats for a late entry.
    private Task<List<HeatDivisionBoat>> KnownBoatsAsync(Guid clubId, HeatDivisionPlan plan, Guid? fleetId) =>
        KnownBoatsAsync(clubId, plan.Boats, fleetId);

    private async Task<List<HeatDivisionBoat>> KnownBoatsAsync(Guid clubId, IEnumerable<HeatDivisionBoat> eventBoats,
        Guid? fleetId)
    {
        var known = eventBoats.ToList();
        if (fleetId != null)
        {
            var fleetBoats = await _competitorService.GetCompetitorsAsync(clubId, fleetId, false) ?? [];
            known.AddRange(fleetBoats
                .Where(c => known.All(b => b.Id != c.Id))
                .Select(c => new HeatDivisionBoat
                {
                    Id = c.Id, SailNumber = c.SailNumber, AlternativeSailNumber = c.AlternativeSailNumber, Name = c.Name
                }));
        }
        return known;
    }

    public static string Label(HeatDivisionBoat boat) =>
        String.IsNullOrWhiteSpace(boat.Name) || boat.Name == boat.SailNumber
            ? boat.SailNumber ?? ""
            : $"{boat.SailNumber}{Separator}{boat.Name}";

    private async Task<DateTime?> LastHeatDateAsync(Guid seriesId) =>
        (await _raceSetService.GetRaceSetsAsync(seriesId) ?? [])
            .SelectMany(rs => rs.Races)
            .Select(r => r.Date)
            .Where(d => d.HasValue)
            .DefaultIfEmpty()
            .Max();

    // The page as opened from the races page: no choices made and nothing posted.
    private static bool IsFirstOpen(HeatDivisionQuery query) =>
        query is not HeatDivisionForm
        && query.Schedule == null
        && query.Heats == null
        && (query.Seeded?.Count ?? 0) == 0
        && !query.WithdrawChosen
        && (query.Withdraw?.Count ?? 0) == 0
        && (query.Returning?.Count ?? 0) == 0
        && query.Method == null
        && query.Finals == null
        && !query.Ahead;

    private sealed record SavedDivision(List<List<Guid>> Heats, List<Guid> Withdrawn, RaceSetSettings Settings);

    // A divided RaceSet's heats as confirmed, top first, and its withdrawn boats; null when it has
    // no entries (its heats were added by hand).
    private async Task<SavedDivision> SavedDivisionAsync(Guid? raceSetId)
    {
        if (raceSetId == null)
        {
            return null;
        }
        var raceSet = await _raceSetService.GetRaceSetAsync(raceSetId.Value);
        if (raceSet == null)
        {
            return null;
        }
        var starts = (raceSet.Races ?? []).OrderBy(r => r.StartRank ?? int.MaxValue).ToList();
        if (starts.Count == 0)
        {
            return null;
        }
        var entries = await _raceSetService.GetEntriesAsync(starts.Select(r => r.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        List<RaceEntry> EntriesOf(Race start) =>
            entries.TryGetValue(start.Id, out var list) ? list.OrderBy(e => e.Order).ToList() : [];
        var heats = starts.Select(s => EntriesOf(s)
                .Where(e => e.Reason != Api.Enumerations.RaceEntryReason.Withdrawn)
                .Select(e => e.CompetitorId)
                .ToList())
            .ToList();
        if (heats.All(h => h.Count == 0))
        {
            return null;
        }
        var withdrawn = starts.SelectMany(EntriesOf)
            .Where(e => e.Reason == Api.Enumerations.RaceEntryReason.Withdrawn)
            .Select(e => e.CompetitorId)
            .Distinct()
            .ToList();
        return new SavedDivision(heats, withdrawn, raceSet.Settings);
    }

    // A refused confirmation's division as the scorer posted it, with at least the proposed
    // number of heats; null when nothing was posted.
    private static (List<List<Guid>> Heats, List<Guid> Withdrawn)? Posted(HeatDivisionQuery query, int proposedHeats,
        Func<Guid, bool> isKnown, int maxHeats)
    {
        if (query is not HeatDivisionForm form || (form.Placement?.Count ?? 0) == 0)
        {
            return null;
        }
        var posted = ParsePlacements(form.Placement, isKnown, [], maxHeats);
        var heats = Enumerable.Range(0, Math.Max(proposedHeats, posted.Heats.Count))
            .Select(i => i < posted.Heats.Count ? posted.Heats[i] : new List<Guid>())
            .ToList();
        return (heats, posted.Withdrawn);
    }

    // The posted boats by heat, in order, and the withdrawn ones. A boat posted twice keeps its
    // first place; an empty value is a boat left out.
    private static (List<List<Guid>> Heats, List<Guid> Withdrawn) ParsePlacements(
        IEnumerable<string> placements, Func<Guid, bool> isKnown, List<string> problems, int maxHeats)
    {
        var heats = new List<List<Guid>>();
        var withdrawn = new List<Guid>();
        var seen = new HashSet<Guid>();
        foreach (var placement in placements ?? [])
        {
            if (String.IsNullOrWhiteSpace(placement))
            {
                continue;
            }
            var parts = placement.Split(':', 2);
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id) || !isKnown(id))
            {
                problems.Add("A boat in the list isn't in the fleet. Reload the page and try again.");
            }
            else if (seen.Add(id))
            {
                Place(parts[0], id, heats, withdrawn, problems, maxHeats);
            }
        }
        while (heats.Count > 0 && heats[^1].Count == 0)
        {
            heats.RemoveAt(heats.Count - 1);
        }
        return (heats, withdrawn);
    }

    // One posted boat: withdrawn, or into the heat its key names.
    private static void Place(string key, Guid id, List<List<Guid>> heats, List<Guid> withdrawn,
        List<string> problems, int maxHeats)
    {
        if (key == HeatDivisionForm.WithdrawnKey)
        {
            withdrawn.Add(id);
            return;
        }
        if (!int.TryParse(key, out var index) || index < 0 || index >= maxHeats)
        {
            problems.Add("A boat's heat isn't one of the race's. Reload the page and try again.");
            return;
        }
        while (heats.Count <= index)
        {
            heats.Add([]);
        }
        heats[index].Add(id);
    }

    // The boats a division page can show, by Id, and how each is shown.
    private sealed class BoatViews
    {
        private readonly Dictionary<Guid, HeatDivisionBoat> _boats;
        private readonly Func<Guid, string> _detail;

        public BoatViews(IEnumerable<HeatDivisionBoat> known, Func<Guid, string> detail = null)
        {
            _boats = known.GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.First());
            _detail = detail;
        }

        public bool Contains(Guid id) => _boats.ContainsKey(id);

        public string Sail(Guid id) => _boats.TryGetValue(id, out var b) ? b.SailNumber : "?";

        public string LabelOf(Guid id) => _boats.TryGetValue(id, out var b) ? Label(b) : "?";

        public HeatDivisionBoatViewModel View(Guid id, bool selected = false)
        {
            var known = _boats.TryGetValue(id, out var b);
            return new()
            {
                Id = id,
                Label = known ? Label(b) : "?",
                Key = known ? Key(b) : "",
                AlternativeKey = known ? b.AlternativeSailNumber : null,
                Selected = selected,
                Detail = _detail?.Invoke(id)
            };
        }

        // Every boat, in sail number order.
        public List<HeatDivisionBoatViewModel> Sorted() => _boats.Values
            .OrderBy(b => Key(b), StringComparer.OrdinalIgnoreCase)
            .Select(b => View(b.Id))
            .ToList();

        // What a pasted sail number is matched on: the sail number, or the name for a boat without one.
        private static string Key(HeatDivisionBoat boat) =>
            (String.IsNullOrWhiteSpace(boat.SailNumber) ? boat.Name : boat.SailNumber)?.Trim() ?? "";
    }

    private async Task<ScoringCalculatorRegistration> GetRegistrationAsync(Series series)
    {
        var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
        return system == null ? null : ScoringCalculatorRegistry.Find(system.CalculatorType);
    }
}
