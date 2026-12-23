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
        var entries = await _raceSetService.GetEntriesAsync(heats.Select(h => h.Id))
            ?? new Dictionary<Guid, IList<RaceEntry>>();
        var boats = new BoardBoats(await _competitorService.GetCompetitorsAsync(clubId, null, true));
        var board = new HmsBoardHeats(current.Number, heatScoring == HeatScoring.RunOn, promoteCount, promotions,
            entries, boats);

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
            .Select(e => boats.Boat(e.CompetitorId).SailNumber)
            .ToList();

        for (int i = 0; i < heats.Count; i++)
        {
            var heat = heats[i];
            var above = i > 0 ? heats[i - 1] : null;
            var below = i < heats.Count - 1 ? heats[i + 1] : null;
            var item = new FleetBoardHeatViewModel { StartName = heat.StartName, BelowName = below?.StartName };
            if (heat.State == RaceState.Abandoned)
            {
                item.Status = FleetBoardHeatStatus.Abandoned;
            }
            else if ((heat.Scores?.Count ?? 0) > 0)
            {
                await board.FinishedAsync(item, heat, above);
            }
            else
            {
                await board.WaitingAsync(item, heat, below, sailsNext: i == next);
            }
            model.Heats.Add(item);
        }
        // Built top heat first (each needs the heat below); shown in sailing order.
        model.Heats = model.Heats.Reverse().ToList();
        MarkSailsAfter(model, canShowNextRace: true);
    }

    // The heat to sail after the one sailing. With none, the next race shows instead, where it can.
    private static void MarkSailsAfter(FleetBoardViewModel model, bool canShowNextRace)
    {
        int sailing = model.Heats.ToList().FindIndex(h => h.Status == FleetBoardHeatStatus.Sailing);
        if (sailing < 0)
        {
            return;
        }
        var after = model.Heats.Skip(sailing + 1).FirstOrDefault(h => h.Status == FleetBoardHeatStatus.ToSail);
        if (after != null)
        {
            after.SailsAfter = true;
        }
        model.NextRaceAfterSailing = after == null && canShowNextRace;
    }

    // The boats on a board, as the club's competitors.
    private sealed class BoardBoats
    {
        private readonly Dictionary<Guid, Competitor> _competitors;

        public BoardBoats(IEnumerable<Competitor> competitors)
        {
            _competitors = (competitors ?? []).ToDictionary(c => c.Id);
        }

        public FleetBoardBoatViewModel Boat(Guid id) => _competitors.TryGetValue(id, out var c)
            ? new FleetBoardBoatViewModel { SailNumber = c.SailNumber, Name = c.Name }
            : new FleetBoardBoatViewModel { SailNumber = "?" };

        // What SHRS movement sorts and shows a boat by: its sail number, or its name without one.
        public string SailNumberOrNameOf(Guid id) =>
            _competitors.TryGetValue(id, out var c) ? RaceSetPageService.SailNumberOrName(c) : "";

        // A finished heat's boats: placed boats in order, then codes, each with its result.
        public List<FleetBoardBoatViewModel> Finished(IEnumerable<Score> scores,
            Action<FleetBoardBoatViewModel, Score> mark = null) => scores
            .OrderBy(s => s.Place is > 0 && String.IsNullOrWhiteSpace(s.Code) ? 0 : 1)
            .ThenBy(s => s.Place ?? int.MaxValue)
            // Codes in a stable order, so the board's version only changes with its data.
            .ThenBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => _competitors.TryGetValue(s.CompetitorId, out var c) ? c.SailNumber : "", StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.CompetitorId)
            .Select(s =>
            {
                var boat = Boat(s.CompetitorId);
                boat.Place = s.Place;
                boat.Code = s.Code;
                mark?.Invoke(boat, s);
                return boat;
            })
            .ToList();
    }

    // One HMS race's heats on the board, with the boats moving up between them.
    private sealed class HmsBoardHeats(int number, bool runOn, int promoteCount, Promotions promotions,
        IDictionary<Guid, IList<RaceEntry>> entries, BoardBoats boats)
    {
        public async Task FinishedAsync(FleetBoardHeatViewModel item, Race heat, Race above)
        {
            item.Status = FleetBoardHeatStatus.Finished;
            var aboveBoats = (above?.Scores ?? []).Select(s => s.CompetitorId).ToHashSet();
            bool movesUp = runOn && above != null;
            // Before the heat above has results, the boats moving up; after, those in it.
            var promoted = movesUp && aboveBoats.Count == 0
                ? await promotions.ForAsync(number, heat, promoteCount)
                : PromotionResult.None;
            HashSet<Guid> movingUp = [];
            if (movesUp)
            {
                movingUp = aboveBoats.Count > 0 ? aboveBoats : promoted.MovingUp.ToHashSet();
            }
            var tied = promoted.Tied.ToHashSet();
            item.Boats = boats.Finished(heat.Scores, (boat, score) =>
            {
                boat.MovesUp = movingUp.Contains(score.CompetitorId);
                boat.TiedForUp = tied.Contains(score.CompetitorId);
            });
        }

        // A heat still to sail: the boats moving up from the heat below, then its own.
        public async Task WaitingAsync(FleetBoardHeatViewModel item, Race heat, Race below, bool sailsNext)
        {
            item.Status = sailsNext ? FleetBoardHeatStatus.Sailing : FleetBoardHeatStatus.ToSail;
            var heatBoats = new List<FleetBoardBoatViewModel>();
            if (runOn && below != null)
            {
                await AddFromBelowAsync(item, below, heatBoats);
            }
            var scheduled = EntriesIn(entries, heat.Id)
                .Where(e => e.Reason != RaceEntryReason.Withdrawn)
                .ToList();
            heatBoats.AddRange(scheduled.Select(e => boats.Boat(e.CompetitorId)));
            item.Boats = heatBoats;
            item.NotListed = scheduled.Count == 0;
        }

        private async Task AddFromBelowAsync(FleetBoardHeatViewModel item, Race below,
            List<FleetBoardBoatViewModel> heatBoats)
        {
            if ((below.Scores?.Count ?? 0) == 0)
            {
                if (below.State != RaceState.Abandoned)
                {
                    item.PendingFromBelow = promoteCount;
                }
                return;
            }
            var promoted = await promotions.ForAsync(number, below, promoteCount);
            heatBoats.AddRange(promoted.MovingUp.Select(id =>
            {
                var boat = boats.Boat(id);
                boat.FromBelow = true;
                return boat;
            }));
            heatBoats.AddRange(promoted.Tied.Select(id =>
            {
                var boat = boats.Boat(id);
                boat.TiedForUp = true;
                return boat;
            }));
            item.TiedFromBelowPlaces = promoted.TiedPlaces;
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
        var boats = new BoardBoats(await _competitorService.GetCompetitorsAsync(clubId, null, true));
        var previous = stage.LastOrDefault(rs => rs.Number < current.Number)
            ?? (final ? raceSets.LastOrDefault(rs => !ShrsEvent.IsFinal(rs)) : null);
        var fleets = ShrsEvent.Fleets(raceSets.Where(rs => rs.Number <= current.Number));
        var finalsBefore = final ? finals.Where(rs => rs.Number < current.Number).ToList() : null;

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
            if (heat.State == RaceState.Abandoned)
            {
                item.Status = FleetBoardHeatStatus.Abandoned;
            }
            else if ((heat.Scores?.Count ?? 0) > 0)
            {
                item.Status = FleetBoardHeatStatus.Finished;
                item.Boats = boats.Finished(heat.Scores);
            }
            else
            {
                item.Status = i == next ? FleetBoardHeatStatus.Sailing : FleetBoardHeatStatus.ToSail;
                var scheduled = ShrsScheduled(heat, entries, finalsBefore);
                item.Boats = scheduled.Select(boats.Boat).ToList();
                item.NotListed = scheduled.Count == 0;
            }
            model.Heats.Add(item);
        }
        MarkSailsAfter(model, canShowNextRace: !final);
        if (!final)
        {
            await FillShrsNextRaceAsync(model, raceSets, current, heats, system, boats);
        }
    }

    // A heat's boats before it sails: its entries, or for a finals fleet without any, the fleet's
    // boats from its last finals race (4.4). finalsBefore: null for a qualifying race.
    private static List<Guid> ShrsScheduled(Race heat, IDictionary<Guid, IList<RaceEntry>> entries,
        IEnumerable<RaceSet> finalsBefore)
    {
        var scheduled = EntriesIn(entries, heat.Id)
            .Select(e => e.CompetitorId).ToList();
        if (scheduled.Count > 0 || finalsBefore == null)
        {
            return scheduled;
        }
        return finalsBefore
            .OrderByDescending(rs => rs.Number)
            .SelectMany(rs => rs.Races)
            .FirstOrDefault(r => String.Equals(r.StartName, heat.StartName, StringComparison.OrdinalIgnoreCase)
                && (r.Scores?.Count ?? 0) > 0)
            ?.Scores.Select(s => s.CompetitorId).ToList() ?? [];
    }

    // A next race planned ahead shows its heats as set: its boats don't wait for results.
    private async Task FillShrsNextRaceAsync(FleetBoardViewModel model, IList<RaceSet> raceSets, RaceSet current,
        IList<Race> heats, ScoringSystem system, BoardBoats boats)
    {
        var qualifying = raceSets.Where(rs => !ShrsEvent.IsFinal(rs)).OrderBy(rs => rs.Number).ToList();
        var nextRace = qualifying.SkipWhile(rs => rs.Id != current.Id).Skip(1).FirstOrDefault();
        var planned = nextRace != null && nextRace.Settings?.Movement == null
            ? await _raceSetService.GetEntriesAsync(nextRace.Races.Select(r => r.Id))
            : null;
        FillShrsNextRace(model, raceSets, current, heats, system, planned, boats);
    }

    // The next qualifying race's heats from this race's scored heats, by the movement table, or
    // as planned ahead (plannedEntries: the next race's entries, when it was planned). None
    // after the last planned qualifying race.
    private static void FillShrsNextRace(FleetBoardViewModel model, IList<RaceSet> raceSets, RaceSet current,
        IList<Race> heats, ScoringSystem system, IDictionary<Guid, IList<RaceEntry>> plannedEntries,
        BoardBoats boats)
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
                Boats = p.Boats.Select(boats.Boat).ToList()
            }).ToList();
            return;
        }
        var method = ShrsEvent.Movement(raceSets);
        var moves = heats
            .Where(h => h.State != RaceState.Abandoned)
            .SelectMany(h => ShrsEvent.NextHeats(h, heatCount, boats.SailNumberOrNameOf, method).Select(n => (Heat: h, Next: n)))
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
                        var b = boats.Boat(m.Next.CompetitorId);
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
