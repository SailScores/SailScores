using AutoMapper;
using Microsoft.EntityFrameworkCore;
using SailScores.Core.Model;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services
{
    public class RaceSetService : IRaceSetService
    {
        private const string RaceSetNotFound = "The RaceSet wasn't found.";
        public const int MaxStartNameLength = 20;

        private readonly ISailScoresContext _dbContext;
        // Only for the existing Db.Race to Model.Race map; RaceSets are converted here.
        private readonly IMapper _mapper;

        public RaceSetService(ISailScoresContext dbContext, IMapper mapper)
        {
            _dbContext = dbContext;
            _mapper = mapper;
        }

        public async Task<IList<RaceSet>> GetRaceSetsAsync(Guid seriesId)
        {
            var dbRaceSets = await _dbContext.RaceSets
                .Where(rs => rs.SeriesId == seriesId)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Fleet)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Scores)
                .OrderBy(rs => rs.Number)
                .AsNoTracking()
                .AsSplitQuery()
                .ToListAsync()
                .ConfigureAwait(false);
            return dbRaceSets.Select(ToModel).ToList();
        }

        public async Task<RaceSet> GetRaceSetAsync(Guid raceSetId)
        {
            var dbRaceSet = await _dbContext.RaceSets
                .Where(rs => rs.Id == raceSetId)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Fleet)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Scores)
                .AsNoTracking()
                .AsSplitQuery()
                .SingleOrDefaultAsync()
                .ConfigureAwait(false);
            return dbRaceSet == null ? null : ToModel(dbRaceSet);
        }

        public async Task<Guid> SaveAsync(RaceSet raceSet)
        {
            ArgumentNullException.ThrowIfNull(raceSet);

            Db.RaceSet dbRaceSet;
            var settings = CopySettings(raceSet.Settings);
            if (raceSet.Id == Guid.Empty)
            {
                var series = await _dbContext.Series
                    .AsNoTracking()
                    .SingleOrDefaultAsync(s => s.Id == raceSet.SeriesId)
                    .ConfigureAwait(false)
                    ?? throw new InvalidOperationException("The series for this RaceSet wasn't found.");
                var lastNumber = await _dbContext.RaceSets
                    .Where(rs => rs.SeriesId == series.Id)
                    .MaxAsync(rs => (int?)rs.Number)
                    .ConfigureAwait(false) ?? 0;
                dbRaceSet = new Db.RaceSet
                {
                    Id = Guid.NewGuid(),
                    ClubId = series.ClubId,
                    SeriesId = series.Id,
                    Number = lastNumber + 1
                };
                // The format's default (HMS: the first RaceSet seeded, later ones promotion).
                settings.HeatScoring ??= RaceSetSettings.DefaultHeatScoring(dbRaceSet.Number);
                _dbContext.RaceSets.Add(dbRaceSet);
            }
            else
            {
                dbRaceSet = await _dbContext.RaceSets
                    .SingleOrDefaultAsync(rs => rs.Id == raceSet.Id)
                    .ConfigureAwait(false)
                    ?? throw new InvalidOperationException(RaceSetNotFound);
                // Heat scoring and stage are only changed by setting them.
                var stored = RaceSetSettings.FromJson(dbRaceSet.Settings);
                settings.HeatScoring ??= stored.HeatScoring;
                settings.Stage ??= stored.Stage;
                settings.Movement ??= stored.Movement;
            }

            dbRaceSet.Name = String.IsNullOrWhiteSpace(raceSet.Name) ? null : raceSet.Name.Trim();
            dbRaceSet.Settings = RaceSetSettings.ToJson(settings);
            dbRaceSet.UpdatedDate = DateTime.UtcNow;
            dbRaceSet.UpdatedBy = raceSet.UpdatedBy;

            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            return dbRaceSet.Id;
        }

        public async Task DeleteAsync(Guid raceSetId)
        {
            var dbRaceSet = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                .SingleOrDefaultAsync(rs => rs.Id == raceSetId)
                .ConfigureAwait(false);
            if (dbRaceSet == null)
            {
                return;
            }

            foreach (var race in dbRaceSet.Races ?? Enumerable.Empty<Db.Race>())
            {
                ClearStart(race);
            }

            var later = await _dbContext.RaceSets
                .Where(rs => rs.SeriesId == dbRaceSet.SeriesId && rs.Number > dbRaceSet.Number)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var raceSet in later)
            {
                raceSet.Number--;
            }

            _dbContext.RaceSets.Remove(dbRaceSet);
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        public async Task SetRaceStartAsync(Guid raceId, Guid? raceSetId, string startName, int? startRank)
        {
            var race = await _dbContext.Races
                .Include(r => r.SeriesRaces)
                .SingleOrDefaultAsync(r => r.Id == raceId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("The race wasn't found.");

            if (raceSetId == null)
            {
                ClearStart(race);
                await _dbContext.SaveChangesAsync().ConfigureAwait(false);
                return;
            }

            var raceSet = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                .SingleOrDefaultAsync(rs => rs.Id == raceSetId.Value)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException(RaceSetNotFound);

            if (raceSet.ClubId != race.ClubId
                || !(race.SeriesRaces ?? new List<Db.SeriesRace>()).Any(sr => sr.SeriesId == raceSet.SeriesId))
            {
                throw new InvalidOperationException("The race isn't in the RaceSet's series.");
            }

            var name = startName?.Trim();
            if (String.IsNullOrEmpty(name) || name.Length > MaxStartNameLength)
            {
                throw new InvalidOperationException(
                    $"A start needs a name of 1 to {MaxStartNameLength} characters.");
            }
            if (startRank == null || startRank < 1)
            {
                throw new InvalidOperationException("A start needs a rank of 1 or more.");
            }

            var others = (raceSet.Races ?? new List<Db.Race>()).Where(r => r.Id != race.Id).ToList();
            if (others.Any(r => String.Equals(r.StartName, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException($"The RaceSet already has a start named {name}.");
            }
            if (others.Any(r => r.StartRank == startRank))
            {
                throw new InvalidOperationException($"The RaceSet already has a start ranked {startRank}.");
            }

            race.RaceSetId = raceSet.Id;
            race.StartName = name;
            race.StartRank = startRank;
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        public Task<Guid> CreateWithStartsAsync(Guid seriesId, int startCount, Guid fleetId,
            DateTime date, string raceSetLabel, string startLabel, string updatedBy)
        {
            if (startCount < 1 || startCount > MaxStarts)
            {
                throw new RaceSetRuleException($"A RaceSet needs 1 to {MaxStarts} starts.");
            }
            var starts = Enumerable.Range(1, startCount).Select(rank => new RaceSetStart(StartNameFor(rank), rank)).ToList();
            return CreateWithStartsAsync(seriesId, starts, fleetId, date, null, raceSetLabel, startLabel, updatedBy);
        }

        public async Task<Guid> CreateWithStartsAsync(Guid seriesId, IReadOnlyList<RaceSetStart> starts,
            Guid fleetId, DateTime date, RaceSetSettings settings, string raceSetLabel, string startLabel,
            string updatedBy)
        {
            if (starts == null || starts.Count < 1 || starts.Count > MaxStarts)
            {
                throw new RaceSetRuleException($"A RaceSet needs 1 to {MaxStarts} starts.");
            }
            if (starts.Any(s => String.IsNullOrWhiteSpace(s.Name) || s.Name.Trim().Length > MaxStartNameLength || s.Rank < 1)
                || starts.GroupBy(s => s.Name.Trim(), StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)
                || starts.GroupBy(s => s.Rank).Any(g => g.Count() > 1))
            {
                throw new RaceSetRuleException(
                    $"Each start needs its own name of 1 to {MaxStartNameLength} characters and its own rank.");
            }
            var series = await _dbContext.Series
                .AsNoTracking()
                .SingleOrDefaultAsync(s => s.Id == seriesId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("The series wasn't found.");
            var fleet = await _dbContext.Fleets
                .SingleOrDefaultAsync(f => f.Id == fleetId && f.ClubId == series.ClubId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException("The fleet wasn't found.");

            var raceSetId = await SaveAsync(new RaceSet { SeriesId = seriesId, Settings = settings, UpdatedBy = updatedBy })
                .ConfigureAwait(false);
            var raceSet = await _dbContext.RaceSets
                .SingleAsync(rs => rs.Id == raceSetId)
                .ConfigureAwait(false);
            var namePrefix = await NamePrefixAsync(raceSet, settings, raceSetLabel, startLabel).ConfigureAwait(false);

            var order = await NextOrderAsync(series.ClubId, fleet.Id, date).ConfigureAwait(false);
            var placing = new StartPlacing(fleet, date, namePrefix, updatedBy);
            // The lowest start first: it sails first when heats run on.
            foreach (var start in starts.OrderByDescending(s => s.Rank))
            {
                AddStart(raceSet, start.Rank, start.Name.Trim(), order++, placing);
            }
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            return raceSetId;
        }

        public async Task<Guid> AddStartAsync(Guid raceSetId, string raceSetLabel, string startLabel,
            string updatedBy)
        {
            var raceSet = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Fleet)
                .SingleOrDefaultAsync(rs => rs.Id == raceSetId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException(RaceSetNotFound);
            var starts = raceSet.Races ?? new List<Db.Race>();
            var last = starts.OrderByDescending(r => r.StartRank).FirstOrDefault()
                ?? throw new RaceSetRuleException("Add a RaceSet with its starts first.");
            var settings = RaceSetSettings.FromJson(raceSet.Settings);
            if (settings.IsFinal)
            {
                throw new RaceSetRuleException("A finals race has a start for each fleet that sails it.");
            }
            var rank = (last.StartRank ?? starts.Count) + 1;
            if (rank > MaxStarts)
            {
                throw new RaceSetRuleException($"A RaceSet can have at most {MaxStarts} starts.");
            }
            var date = last.Date ?? DateTime.Today;
            var order = await NextOrderAsync(raceSet.ClubId, last.Fleet.Id, date).ConfigureAwait(false);
            var namePrefix = await NamePrefixAsync(raceSet, settings, raceSetLabel, startLabel).ConfigureAwait(false);
            var race = AddStart(raceSet, rank, StartNameFor(rank, IsNumbered(starts)), order,
                new StartPlacing(last.Fleet, date, namePrefix, updatedBy));
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            return race.Id;
        }

        public async Task DeleteWithStartsAsync(Guid raceSetId)
        {
            var dbRaceSet = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Scores)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.SeriesRaces)
                .AsSplitQuery()
                .SingleOrDefaultAsync(rs => rs.Id == raceSetId)
                .ConfigureAwait(false);
            if (dbRaceSet == null)
            {
                return;
            }
            var races = dbRaceSet.Races?.ToList() ?? new List<Db.Race>();
            if (races.Any(r => r.Scores?.Count > 0))
            {
                throw new RaceSetRuleException(
                    "A start of this RaceSet has results. Delete its results first.");
            }
            var raceIds = races.Select(r => r.Id).ToList();
            var entries = await _dbContext.RaceEntries
                .Where(e => raceIds.Contains(e.RaceId))
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.RaceEntries.RemoveRange(entries);
            _dbContext.Races.RemoveRange(races);
            dbRaceSet.Races?.Clear();
            await DeleteAsync(raceSetId).ConfigureAwait(false);
        }

        public async Task ResizeStartsAsync(Guid raceSetId, int startCount, string raceSetLabel,
            string startLabel, string updatedBy)
        {
            if (startCount < 1 || startCount > MaxStarts)
            {
                throw new RaceSetRuleException($"A RaceSet needs 1 to {MaxStarts} starts.");
            }
            var raceSet = await _dbContext.RaceSets
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Scores)
                .Include(rs => rs.Races)
                    .ThenInclude(r => r.Fleet)
                .AsSplitQuery()
                .SingleOrDefaultAsync(rs => rs.Id == raceSetId)
                .ConfigureAwait(false)
                ?? throw new InvalidOperationException(RaceSetNotFound);
            var starts = (raceSet.Races ?? new List<Db.Race>()).OrderBy(r => r.StartRank).ToList();
            if (starts.Any(r => r.Scores?.Count > 0))
            {
                throw new RaceSetRuleException(
                    "A start of this RaceSet has results, so its starts can't change.");
            }
            if (starts.Count == 0)
            {
                throw new RaceSetRuleException("Add a RaceSet with its starts first.");
            }

            var extra = starts.Skip(startCount).ToList();
            if (extra.Count > 0)
            {
                var extraIds = extra.Select(r => r.Id).ToList();
                var entries = await _dbContext.RaceEntries
                    .Where(e => extraIds.Contains(e.RaceId))
                    .ToListAsync()
                    .ConfigureAwait(false);
                _dbContext.RaceEntries.RemoveRange(entries);
                var seriesRaces = await _dbContext.SeriesRaces
                    .Where(sr => extraIds.Contains(sr.RaceId))
                    .ToListAsync()
                    .ConfigureAwait(false);
                _dbContext.SeriesRaces.RemoveRange(seriesRaces);
                _dbContext.Races.RemoveRange(extra);
            }

            var last = starts[0];
            var date = last.Date ?? DateTime.Today;
            var order = await NextOrderAsync(raceSet.ClubId, last.Fleet.Id, date).ConfigureAwait(false);
            var numbered = IsNumbered(starts);
            var namePrefix = await NamePrefixAsync(raceSet, RaceSetSettings.FromJson(raceSet.Settings),
                raceSetLabel, startLabel).ConfigureAwait(false);
            var placing = new StartPlacing(last.Fleet, date, namePrefix, updatedBy);
            // The lowest start first, as in CreateWithStartsAsync.
            for (int rank = startCount; rank > starts.Count; rank--)
            {
                AddStart(raceSet, rank, StartNameFor(rank, numbered), order++, placing);
            }
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        public async Task<IDictionary<Guid, IList<RaceEntry>>> GetEntriesAsync(IEnumerable<Guid> raceIds)
        {
            var ids = (raceIds ?? Enumerable.Empty<Guid>()).Distinct().ToList();
            var entries = await _dbContext.RaceEntries
                .Where(e => ids.Contains(e.RaceId))
                .AsNoTracking()
                .ToListAsync()
                .ConfigureAwait(false);
            return entries
                .GroupBy(e => e.RaceId)
                .ToDictionary(
                    g => g.Key,
                    g => (IList<RaceEntry>)g.OrderBy(e => e.Order)
                        .Select(e => new RaceEntry
                        {
                            RaceId = e.RaceId,
                            CompetitorId = e.CompetitorId,
                            Order = e.Order,
                            Reason = e.Reason
                        })
                        .ToList());
        }

        public async Task SetEntriesAsync(Guid raceSetId, IEnumerable<RaceEntry> entries)
        {
            var raceIds = await _dbContext.Races
                .Where(r => r.RaceSetId == raceSetId)
                .Select(r => r.Id)
                .ToListAsync()
                .ConfigureAwait(false);
            var list = (entries ?? Enumerable.Empty<RaceEntry>()).ToList();
            if (list.Any(e => !raceIds.Contains(e.RaceId)))
            {
                throw new InvalidOperationException("An entry isn't for a start of the RaceSet.");
            }
            if (list.GroupBy(e => (e.RaceId, e.CompetitorId)).Any(g => g.Count() > 1))
            {
                throw new RaceSetRuleException("A boat is entered twice in the same start.");
            }

            var old = await _dbContext.RaceEntries
                .Where(e => raceIds.Contains(e.RaceId))
                .ToListAsync()
                .ConfigureAwait(false);
            _dbContext.RaceEntries.RemoveRange(old);
            _dbContext.RaceEntries.AddRange(list.Select(e => new Db.RaceEntry
            {
                Id = Guid.NewGuid(),
                RaceId = e.RaceId,
                CompetitorId = e.CompetitorId,
                Order = e.Order,
                Reason = e.Reason
            }));
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        // HMS allows 5 heats (1.1(a)); the letters allow more for other formats.
        public const int MaxStarts = 26;

        // A, B, ... Z.
        public static string StartNameFor(int rank) => ((char)('A' + rank - 1)).ToString();

        // 1, 2, 3 (SHRS by default), or A, B, C.
        public static string StartNameFor(int rank, bool numbered) =>
            numbered ? rank.ToString(System.Globalization.CultureInfo.InvariantCulture) : StartNameFor(rank);

        // Starts named 1, 2, 3 rather than A, B, C.
        private static bool IsNumbered(IEnumerable<Db.Race> starts) =>
            starts.Any(r => Int32.TryParse(r.StartName, out _));

        // "Race 3 Heat" for "Race 3 Heat B"; "Final 2" for a finals race's "Final 2 Gold": the
        // series' second finals RaceSet.
        private async Task<string> NamePrefixAsync(Db.RaceSet raceSet, RaceSetSettings settings,
            string raceSetLabel, string startLabel)
        {
            if (settings?.IsFinal ?? false)
            {
                var finalsBefore = (await _dbContext.RaceSets
                    .Where(rs => rs.SeriesId == raceSet.SeriesId && rs.Number < raceSet.Number)
                    .Select(rs => rs.Settings)
                    .ToListAsync()
                    .ConfigureAwait(false))
                    .Count(json => RaceSetSettings.FromJson(json).IsFinal);
                return $"Final {finalsBefore + 1}";
            }
            return $"{raceSetLabel} {raceSet.Number} {startLabel}".Trim();
        }

        // What a RaceSet's new starts share: the fleet, the date, the name before the start's own
        // ("Race 3 Heat") and who added them.
        private sealed record StartPlacing(Db.Fleet Fleet, DateTime Date, string NamePrefix, string UpdatedBy);

        private Db.Race AddStart(Db.RaceSet raceSet, int rank, string startName, int order, StartPlacing placing)
        {
            var race = new Db.Race
            {
                Id = Guid.NewGuid(),
                ClubId = raceSet.ClubId,
                Name = $"{placing.NamePrefix} {startName}".Trim(),
                Date = placing.Date,
                State = Api.Enumerations.RaceState.Scheduled,
                Order = order,
                Fleet = placing.Fleet,
                RaceSetId = raceSet.Id,
                StartName = startName,
                StartRank = rank,
                UpdatedDate = DateTime.UtcNow,
                UpdatedBy = placing.UpdatedBy,
                SeriesRaces = new List<Db.SeriesRace> { new() { SeriesId = raceSet.SeriesId } }
            };
            _dbContext.Races.Add(race);
            return race;
        }

        // After the fleet's races that day, as a new race is numbered.
        public async Task<int> MakeFinalAsync(Guid raceSetId, string updatedBy)
        {
            var preliminary = await _dbContext.Races
                .Where(r => r.RaceSetId == raceSetId && r.State == Api.Enumerations.RaceState.Preliminary)
                .ToListAsync()
                .ConfigureAwait(false);
            foreach (var race in preliminary)
            {
                race.State = Api.Enumerations.RaceState.Raced;
                race.UpdatedDate = DateTime.UtcNow;
                race.UpdatedBy = updatedBy;
            }
            await _dbContext.SaveChangesAsync().ConfigureAwait(false);
            return preliminary.Count;
        }

        private async Task<int> NextOrderAsync(Guid clubId, Guid fleetId, DateTime date)
        {
            var last = await _dbContext.Races
                .Where(r => r.ClubId == clubId && r.Fleet.Id == fleetId && r.Date == date.Date)
                .MaxAsync(r => (int?)r.Order)
                .ConfigureAwait(false);
            return (last ?? 0) + 1;
        }

        private static RaceSetSettings CopySettings(RaceSetSettings settings) => new()
        {
            PromoteCount = settings?.PromoteCount,
            HeatScoring = settings?.HeatScoring,
            Stage = settings?.Stage,
            Movement = settings?.Movement
        };

        internal static void ClearStart(Db.Race race)
        {
            race.RaceSetId = null;
            race.RaceSet = null;
            race.StartName = null;
            race.StartRank = null;
        }

        private RaceSet ToModel(Db.RaceSet dbRaceSet)
        {
            var raceSet = ToModelWithoutRaces(dbRaceSet);
            raceSet.Races = (dbRaceSet.Races ?? new List<Db.Race>())
                .OrderBy(r => r.StartRank)
                .ThenBy(r => r.StartName)
                .Select(r => _mapper.Map<Model.Race>(r))
                .ToList();
            return raceSet;
        }

        // The RaceSet without its races (scoring has them in the series' races).
        internal static RaceSet ToModelWithoutRaces(Db.RaceSet dbRaceSet) => new()
        {
            Id = dbRaceSet.Id,
            ClubId = dbRaceSet.ClubId,
            SeriesId = dbRaceSet.SeriesId,
            Number = dbRaceSet.Number,
            Name = dbRaceSet.Name,
            Settings = RaceSetSettings.FromJson(dbRaceSet.Settings),
            UpdatedDate = dbRaceSet.UpdatedDate,
            UpdatedBy = dbRaceSet.UpdatedBy
        };
    }
}
