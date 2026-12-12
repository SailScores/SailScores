using Humanizer;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services;

// The public fleet board (decided 2026-11-21): the current race's heats, refreshed by the page.
public partial class RaceSetPageService
{
    public async Task<FleetBoardViewModel> GetFleetBoardAsync(string clubInitials, Guid seriesId)
    {
        var clubId = await _clubService.GetClubId(clubInitials);
        var series = await _seriesService.GetOneSeriesAsync(seriesId);
        if (series == null || series.ClubId != clubId || !await UsesHeatsAsync(series))
        {
            return null;
        }
        var system = await _scoringService.GetScoringSystemFromCacheAsync(series);
        var registration = system == null ? null : Core.Scoring.ScoringCalculatorRegistry.Find(system.CalculatorType);
        var raceSets = (await _raceSetService.GetRaceSetsAsync(seriesId) ?? []).OrderBy(rs => rs.Number).ToList();
        var model = new FleetBoardViewModel
        {
            ClubInitials = clubInitials,
            SeriesId = series.Id,
            SeriesName = series.Name,
            SeriesPath = await ResultsPathAsync(clubInitials, series),
            RaceSetLabel = registration?.RaceSetLabel ?? DefaultRaceSetLabel,
            RaceLabel = registration?.RaceLabel ?? DefaultRaceLabel
        };

        if (registration?.ShrsHeatDivision ?? false)
        {
            await FillShrsBoardAsync(model, raceSets, clubId, system);
            model.Version = Hash(JsonSerializer.Serialize(model));
            return model;
        }
        var current = raceSets.FirstOrDefault(rs => !IsFinished(rs)) ?? raceSets.LastOrDefault();
        if (current != null)
        {
            await FillBoardAsync(model, current, raceSets, clubId,
                current.Settings?.PromoteCount ?? system?.EffectiveSettings?.PromoteCount ?? 0,
                new Promotions(_seriesService, series, raceSets, system));
        }
        model.Version = Hash(JsonSerializer.Serialize(model));
        return model;
    }

    public async Task<FleetBoardLinkViewModel> GetFleetBoardLinkAsync(string clubInitials, Series series)
    {
        if (series == null || !await UsesHeatsAsync(series))
        {
            return null;
        }
        var raceSets = await _raceSetService.GetRaceSetsAsync(series.Id) ?? [];
        var heats = raceSets.SelectMany(rs => rs.Races ?? []).ToList();
        if (heats.Count == 0)
        {
            return null;
        }
        // Under way: a heat still to sail, or one sailed today.
        bool live = raceSets.Any(rs => !IsFinished(rs))
            || heats.Any(h => h.Date?.Date == DateTime.Today);
        return new FleetBoardLinkViewModel
        {
            Url = $"/{clubInitials}/RaceSet/Board/{series.Id}",
            IsLive = live,
            Text = "Fleet board"
        };
    }

    private async Task FillBoardAsync(FleetBoardViewModel model, RaceSet current, IList<RaceSet> raceSets,
        Guid clubId, int promoteCount, Promotions promotions)
    {
        var heats = current.Races.OrderBy(r => r.StartRank).ToList();
        var heatScoring = current.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(current.Number);
        bool runOn = heatScoring == HeatScoring.RunOn;
        var entries = await _raceSetService.GetEntriesAsync(heats.Select(h => h.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var competitors = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id);
        FleetBoardBoatViewModel Boat(Guid id) => competitors.TryGetValue(id, out var c)
            ? new FleetBoardBoatViewModel { SailNumber = c.SailNumber, Name = c.Name }
            : new FleetBoardBoatViewModel { SailNumber = "?" };

        // Heats sail lowest first (HMS 1.2): the lowest without results sails next.
        int next = heats.FindLastIndex(h => h.State != RaceState.Abandoned && (h.Scores?.Count ?? 0) == 0);
        var previous = raceSets.LastOrDefault(rs => rs.Number < current.Number);

        model.Number = current.Number;
        model.Title = $"{model.RaceSetLabel} {current.Number}";
        model.PreviousTitle = previous == null ? null : $"{model.RaceSetLabel} {previous.Number}";
        model.RaceSetId = current.Id;
        model.HeatScoring = heatScoring;
        model.Finished = IsFinished(current);
        model.PreviousNumber = previous?.Number;
        model.PreviousRaceSetId = previous?.Id;
        model.Withdrawn = entries.Values.SelectMany(list => list)
            .Where(e => e.Reason == RaceEntryReason.Withdrawn)
            .Select(e => Boat(e.CompetitorId).SailNumber)
            .ToList();

        for (int i = 0; i < heats.Count; i++)
        {
            var heat = heats[i];
            var above = i > 0 ? heats[i - 1] : null;
            var below = i < heats.Count - 1 ? heats[i + 1] : null;
            var item = new FleetBoardHeatViewModel { StartName = heat.StartName, BelowName = below?.StartName };
            var scores = heat.Scores ?? [];
            if (heat.State == RaceState.Abandoned)
            {
                item.Status = FleetBoardHeatStatus.Abandoned;
            }
            else if (scores.Count > 0)
            {
                item.Status = FleetBoardHeatStatus.Finished;
                var aboveBoats = (above?.Scores ?? []).Select(s => s.CompetitorId).ToHashSet();
                // Before the heat above has results, the boats moving up; after, those in it.
                var promoted = runOn && above != null && aboveBoats.Count == 0
                    ? await promotions.ForAsync(current.Number, heat, promoteCount)
                    : PromotionResult.None;
                var movingUp = runOn && above != null
                    ? (aboveBoats.Count > 0 ? aboveBoats : promoted.MovingUp.ToHashSet())
                    : [];
                var tied = promoted.Tied.ToHashSet();
                item.Boats = scores
                    .OrderBy(s => s.Place is > 0 && String.IsNullOrWhiteSpace(s.Code) ? 0 : 1)
                    .ThenBy(s => s.Place ?? int.MaxValue)
                    // Codes in a stable order, so the board's version only changes with its data.
                    .ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(s => competitors.TryGetValue(s.CompetitorId, out var c) ? c.SailNumber : "", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(s => s.CompetitorId)
                    .Select(s =>
                    {
                        var boat = Boat(s.CompetitorId);
                        boat.Place = s.Place;
                        boat.Code = s.Code;
                        boat.MovesUp = movingUp.Contains(s.CompetitorId);
                        boat.TiedForUp = tied.Contains(s.CompetitorId);
                        return boat;
                    })
                    .ToList();
            }
            else
            {
                item.Status = i == next ? FleetBoardHeatStatus.Sailing : FleetBoardHeatStatus.ToSail;
                var boats = new List<FleetBoardBoatViewModel>();
                if (runOn && below != null)
                {
                    if ((below.Scores?.Count ?? 0) > 0)
                    {
                        var promoted = await promotions.ForAsync(current.Number, below, promoteCount);
                        boats.AddRange(promoted.MovingUp.Select(id =>
                        {
                            var boat = Boat(id);
                            boat.FromBelow = true;
                            return boat;
                        }));
                        boats.AddRange(promoted.Tied.Select(id =>
                        {
                            var boat = Boat(id);
                            boat.TiedForUp = true;
                            return boat;
                        }));
                        item.TiedFromBelowPlaces = promoted.TiedPlaces;
                    }
                    else if (below.State != RaceState.Abandoned)
                    {
                        item.PendingFromBelow = promoteCount;
                    }
                }
                var scheduled = (entries.TryGetValue(heat.Id, out var list) ? list : [])
                    .Where(e => e.Reason != RaceEntryReason.Withdrawn)
                    .ToList();
                boats.AddRange(scheduled.Select(e => Boat(e.CompetitorId)));
                item.Boats = boats;
                item.NotListed = scheduled.Count == 0;
            }
            model.Heats.Add(item);
        }
        // Built top heat first (each needs the heat below); shown in sailing order.
        model.Heats = model.Heats.Reverse().ToList();

        int sailing = model.Heats.ToList().FindIndex(h => h.Status == FleetBoardHeatStatus.Sailing);
        if (sailing >= 0)
        {
            var after = model.Heats.Skip(sailing + 1).FirstOrDefault(h => h.Status == FleetBoardHeatStatus.ToSail);
            if (after != null)
            {
                after.SailsAfter = true;
            }
            model.NextRaceAfterSailing = after == null;
        }
    }

    // SHRS: the race on the board is the first qualifying race still to sail, or once a finals
    // race exists, the first finals race still to sail (an unfinished qualifying race no longer
    // counts), else the last. No promotion: a heat's boats are the division's.
    private async Task FillShrsBoardAsync(FleetBoardViewModel model, IList<RaceSet> raceSets, Guid clubId,
        ScoringSystem system)
    {
        model.IsShrs = true;
        var finals = raceSets.Where(ShrsEvent.IsFinal).ToList();
        var stage = finals.Count > 0 ? finals : raceSets.ToList();
        var current = stage.FirstOrDefault(rs => !IsFinished(rs)) ?? stage.LastOrDefault();
        if (current == null)
        {
            return;
        }
        bool final = ShrsEvent.IsFinal(current);
        // Qualifying heats sail from heat 1; finals fleets usually lowest first.
        var heats = final
            ? current.Races.OrderByDescending(r => r.StartRank).ToList()
            : current.Races.OrderBy(r => r.StartRank).ToList();
        var entries = await _raceSetService.GetEntriesAsync(heats.Select(h => h.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var competitors = (await _competitorService.GetCompetitorsAsync(clubId, null, true) ?? [])
            .ToDictionary(c => c.Id);
        FleetBoardBoatViewModel Boat(Guid id) => competitors.TryGetValue(id, out var c)
            ? new FleetBoardBoatViewModel { SailNumber = c.SailNumber, Name = c.Name }
            : new FleetBoardBoatViewModel { SailNumber = "?" };
        var previous = stage.LastOrDefault(rs => rs.Number < current.Number)
            ?? (final ? raceSets.LastOrDefault(rs => !ShrsEvent.IsFinal(rs)) : null);
        var fleets = ShrsEvent.Fleets(raceSets.Where(rs => rs.Number <= current.Number));

        model.Number = current.Number;
        model.Title = ShrsEvent.Title(raceSets, current, model.RaceSetLabel);
        model.PreviousTitle = previous == null ? null : ShrsEvent.Title(raceSets, previous, model.RaceSetLabel);
        model.RaceSetId = current.Id;
        model.HeatScoring = HeatScoring.Separately;
        model.IsFinal = final;
        model.Finished = IsFinished(current);
        model.PreviousNumber = previous?.Number;
        model.PreviousRaceSetId = previous?.Id;

        int next = heats.FindIndex(h => h.State != RaceState.Abandoned && (h.Scores?.Count ?? 0) == 0);
        for (int i = 0; i < heats.Count; i++)
        {
            var heat = heats[i];
            var item = new FleetBoardHeatViewModel
            {
                StartName = heat.StartName,
                Title = final ? heat.StartName : $"{model.RaceLabel} {heat.StartName}",
                RacesSailed = final
                    ? fleets.FirstOrDefault(f => String.Equals(f.Name, heat.StartName?.Trim(), StringComparison.OrdinalIgnoreCase))?.Races
                    : null
            };
            var scores = heat.Scores ?? [];
            if (heat.State == RaceState.Abandoned)
            {
                item.Status = FleetBoardHeatStatus.Abandoned;
            }
            else if (scores.Count > 0)
            {
                item.Status = FleetBoardHeatStatus.Finished;
                item.Boats = scores
                    .OrderBy(s => s.Place is > 0 && String.IsNullOrWhiteSpace(s.Code) ? 0 : 1)
                    .ThenBy(s => s.Place ?? int.MaxValue)
                    .ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(s => competitors.TryGetValue(s.CompetitorId, out var c) ? c.SailNumber : "", StringComparer.OrdinalIgnoreCase)
                    .ThenBy(s => s.CompetitorId)
                    .Select(s =>
                    {
                        var boat = Boat(s.CompetitorId);
                        boat.Place = s.Place;
                        boat.Code = s.Code;
                        return boat;
                    })
                    .ToList();
            }
            else
            {
                item.Status = i == next ? FleetBoardHeatStatus.Sailing : FleetBoardHeatStatus.ToSail;
                var scheduled = (entries.TryGetValue(heat.Id, out var list) ? list : [])
                    .Select(e => e.CompetitorId).ToList();
                if (scheduled.Count == 0 && final)
                {
                    // Not scheduled: the fleet keeps its boats from its last finals race (4.4).
                    scheduled = finals.Where(rs => rs.Number < current.Number)
                        .OrderByDescending(rs => rs.Number)
                        .SelectMany(rs => rs.Races)
                        .FirstOrDefault(r => String.Equals(r.StartName, heat.StartName, StringComparison.OrdinalIgnoreCase)
                            && (r.Scores?.Count ?? 0) > 0)
                        ?.Scores.Select(s => s.CompetitorId).ToList() ?? [];
                }
                item.Boats = scheduled.Select(Boat).ToList();
                item.NotListed = scheduled.Count == 0;
            }
            model.Heats.Add(item);
        }
        int sailing = model.Heats.ToList().FindIndex(h => h.Status == FleetBoardHeatStatus.Sailing);
        if (sailing >= 0)
        {
            var after = model.Heats.Skip(sailing + 1).FirstOrDefault(h => h.Status == FleetBoardHeatStatus.ToSail);
            if (after != null)
            {
                after.SailsAfter = true;
            }
            model.NextRaceAfterSailing = after == null && !final;
        }
        if (!final)
        {
            // A next race planned ahead shows its heats as set: its boats don't wait for results.
            var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).OrderBy(rs => rs.Number).ToList();
            var nextRace = qualifying.SkipWhile(rs => rs.Id != current.Id).Skip(1).FirstOrDefault();
            var planned = nextRace != null && nextRace.Settings?.Movement == null
                ? await _raceSetService.GetEntriesAsync(nextRace.Races.Select(r => r.Id))
                : null;
            FillShrsNextRace(model, raceSets, current, heats, system, planned,
                id => competitors.TryGetValue(id, out var c) && !String.IsNullOrWhiteSpace(c.SailNumber) ? c.SailNumber
                    : competitors.TryGetValue(id, out var n) ? n.Name : "",
                Boat);
        }
    }

    // The next qualifying race's heats from this race's scored heats, by the movement table, or
    // as planned ahead (plannedEntries: the next race's entries, when it was planned). None
    // after the last planned qualifying race.
    private static void FillShrsNextRace(FleetBoardViewModel model, IList<RaceSet> raceSets, RaceSet current,
        IList<Race> heats, ScoringSystem system, IDictionary<Guid, IList<RaceEntry>> plannedEntries,
        Func<Guid, string> sailNumber, Func<Guid, FleetBoardBoatViewModel> boat)
    {
        var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).OrderBy(rs => rs.Number).ToList();
        var index = qualifying.FindIndex(rs => rs.Id == current.Id);
        if (index < 0 || (system?.EffectiveSettings?.QualifyingRaces is int races && index + 1 >= races))
        {
            return;
        }
        var nextHeats = index + 1 < qualifying.Count ? qualifying[index + 1].Races.OrderBy(r => r.StartRank).ToList() : null;
        var heatCount = nextHeats?.Count > 0 ? nextHeats.Count : heats.Count;
        var numbered = !(system?.EffectiveSettings?.LetteredHeats ?? false);
        string HeatName(int number) =>
            nextHeats?.FirstOrDefault(r => r.StartRank == number)?.StartName
            ?? Core.Services.RaceSetService.StartNameFor(number, numbered);
        var planned = (nextHeats ?? [])
            .Where(r => r.State != RaceState.Abandoned)
            .Select(r => (Heat: r, Boats: (plannedEntries != null && plannedEntries.TryGetValue(r.Id, out var list) ? list : [])
                .OrderBy(e => e.Order)
                .Select(e => e.CompetitorId)
                .ToList()))
            .ToList();
        if (planned.Count > 0 && planned.All(p => p.Boats.Count > 0))
        {
            model.NextRaceTitle = $"{model.RaceSetLabel} {index + 2}";
            model.NextRacePlanned = true;
            model.NextHeats = planned.Select(p => new FleetBoardNextHeatViewModel
            {
                Title = $"{model.RaceLabel} {p.Heat.StartName}",
                Boats = p.Boats.Select(boat).ToList()
            }).ToList();
            return;
        }
        var method = ShrsEvent.Movement(raceSets);
        var moves = heats
            .Where(h => h.State != RaceState.Abandoned)
            .SelectMany(h => ShrsEvent.NextHeats(h, heatCount, sailNumber, method).Select(n => (Heat: h, Next: n)))
            .ToList();
        model.NextRaceTitle = $"{model.RaceSetLabel} {index + 2}";
        model.NextHeats = Enumerable.Range(1, heatCount)
            .Select(number => new FleetBoardNextHeatViewModel
            {
                Title = $"{model.RaceLabel} {HeatName(number)}",
                Boats = moves.Where(m => m.Next.Heat == number)
                    .OrderBy(m => m.Heat.StartRank)
                    .ThenBy(m => m.Next.Position)
                    .Select(m =>
                    {
                        var b = boat(m.Next.CompetitorId);
                        b.From = $"{(Int32.TryParse(m.Next.Place, out var p) ? p.Ordinalize() : m.Next.Place)}, {model.RaceLabel.ToLowerInvariant()} {m.Heat.StartName}";
                        return b;
                    })
                    .ToList()
            })
            .ToList();
        model.NextHeatsWaitingFor = heats
            .Where(h => h.State != RaceState.Abandoned && (h.Scores?.Count ?? 0) == 0)
            .Select(h => $"{model.RaceLabel} {h.StartName}")
            .ToList();
    }

    private static bool IsFinished(RaceSet raceSet) =>
        (raceSet.Races ?? []).Count > 0
        && (raceSet.Races ?? []).All(r => r.State == RaceState.Abandoned || (r.Scores?.Count ?? 0) > 0);

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();
}
