using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using SailScores.Api.Enumerations;
using SailScores.Core.Model.BackupEntities;
using SailScores.Core.Services;
using SailScores.Database;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Testcontainers.MsSql;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Integration.Services;

// Restoring one club's backup on a real SQL Server, with other clubs in the database:
//   - nothing outside the restored club changes: another club's data (read back as its own
//     backup) and the sitewide tables are the same before and after;
//   - with the app's command timeout, on a database with many other races, no command is slow.
// One database for the class: club A is restored, club B is the bystander, and club C holds the
// bulk races. Needs Docker.
public class BackupRestoreSafetyTests : IClassFixture<BackupRestoreSafetyTests.Database>
{
    // SqlClient's default, which the web app uses.
    private const int AppCommandTimeoutSeconds = 30;

    // Generous for one command on a test container; the weather cleanup that timed out in
    // production took minutes.
    private static readonly TimeSpan SlowCommand = TimeSpan.FromSeconds(5);

    private readonly Database _db;

    public BackupRestoreSafetyTests(Database db)
    {
        _db = db;
    }

    [Fact]
    public async Task Restore_OtherClubsAndSitewideTables_Unchanged()
    {
        var ct = TestContext.Current.CancellationToken;
        var bystanderBefore = await BackupJsonAsync(_db.ClubB, ct);
        var sitewideBefore = await SitewideJsonAsync(ct);
        var backup = await BackupAsync(_db.ClubA, ct);

        await RestoreAsync(_db.ClubA, backup, ct);

        Assert.Equal(sitewideBefore, await SitewideJsonAsync(ct));
        Assert.Equal(bystanderBefore, await BackupJsonAsync(_db.ClubB, ct));
    }

    // Club setup with foreign keys that order restore's deletes (custom field values restrict
    // deleting competitors; the club's default template, and series, point at templates).
    [Fact]
    public async Task Restore_ClubSetup_RestoredAndLinked()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = await BackupAsync(_db.ClubA, ct);

        await RestoreAsync(_db.ClubA, backup, ct);

        var restored = await BackupAsync(_db.ClubA, ct);
        Assert.Equal(backup.ClassHandicaps.Count, restored.ClassHandicaps.Count);
        Assert.Equal(backup.CompetitorFieldDefinitions.Count, restored.CompetitorFieldDefinitions.Count);
        Assert.Equal(backup.CompetitorFieldValues.Select(v => v.Value).OrderBy(v => v),
            restored.CompetitorFieldValues.Select(v => v.Value).OrderBy(v => v));
        var template = Assert.Single(restored.SeriesResultsTemplates);
        Assert.Equal(restored.CompetitorFieldDefinitions[0].Id, Assert.Single(template.CustomFields).FieldDefinitionId);
        Assert.Single(template.ScoreCodes);
        Assert.Equal(template.Id, restored.DefaultSeriesResultsTemplateId);
        Assert.All(restored.Series, s => Assert.Equal(template.Id, s.SeriesResultsTemplateId));
    }

    // HMS heats: the RaceSet, its heat, the heat's entries (which restrict deleting
    // competitors) and the boats' RaceSet places.
    [Fact]
    public async Task Restore_Heats_RestoredAndLinked()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = await BackupAsync(_db.ClubA, ct);

        await RestoreAsync(_db.ClubA, backup, ct);

        var restored = await BackupAsync(_db.ClubA, ct);
        var raceSet = Assert.Single(restored.RaceSets);
        Assert.Equal(("Race 1", 1, "{\"PromoteCount\":4}"), (raceSet.Name, raceSet.Number, raceSet.Settings));
        Assert.Equal(Assert.Single(restored.Series).Id, raceSet.SeriesId);
        var heat = Assert.Single(restored.Races, r => r.RaceSetId == raceSet.Id);
        Assert.Equal(("A", 1), (heat.StartName, heat.StartRank));
        var competitorIds = restored.Competitors.Select(c => c.Id).ToHashSet();
        Assert.Equal([1, 2, 3], heat.Entries.Select(e => e.Order).OrderBy(o => o));
        Assert.All(heat.Entries, e => Assert.Contains(e.CompetitorId, competitorIds));
        Assert.Equal([1, 2], heat.Scores.Where(s => s.RaceSetPlace.HasValue).Select(s => s.RaceSetPlace.Value).OrderBy(p => p));
    }

    // Team racing: the regatta's teams with their boats, and the race's sides.
    [Fact]
    public async Task Restore_Teams_RestoredAndLinked()
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = await BackupAsync(_db.ClubA, ct);

        await RestoreAsync(_db.ClubA, backup, ct);

        var restored = await BackupAsync(_db.ClubA, ct);
        var regattaId = Assert.Single(restored.Regattas).Id;
        Assert.Equal(["RESTA Team 1", "RESTA Team 2"], restored.Teams.Select(t => t.Name).OrderBy(n => n));
        Assert.All(restored.Teams, t => Assert.Equal(regattaId, t.RegattaId));
        var competitorIds = restored.Competitors.Select(c => c.Id).ToHashSet();
        Assert.Equal(3, restored.Teams.Sum(t => t.MemberCompetitorIds.Count));
        Assert.All(restored.Teams.SelectMany(t => t.MemberCompetitorIds), id => Assert.Contains(id, competitorIds));
        var teamIds = restored.Teams.Select(t => t.Id).ToHashSet();
        var sides = Assert.Single(restored.Races, r => r.Teams?.Count > 0).Teams;
        Assert.Equal([TeamSide.Port, TeamSide.Starboard], sides.Select(s => s.Side).OrderBy(s => s));
        Assert.All(sides, s => Assert.Contains(s.TeamId, teamIds));
    }

    [Fact]
    public async Task Restore_ManyRacesInOtherClubs_NoSlowCommand()
    {
        var ct = TestContext.Current.CancellationToken;
        await _db.EnsureBulkRacesAsync(ct);
        var backup = await BackupAsync(_db.ClubA, ct);
        var timing = new CommandTiming();

        await RestoreAsync(_db.ClubA, backup, ct, timing);

        var slow = timing.Slowest(3);
        Assert.True(slow.All(c => c.Duration < SlowCommand),
            "Slow restore commands:\n" + String.Join("\n", slow.Select(c => $"{c.Duration.TotalSeconds:0.0}s: {c.Sql}")));
    }

    private async Task<ClubBackupData> BackupAsync(Guid clubId, CancellationToken ct)
    {
        await using var context = _db.NewContext();
        return await new BackupService(context, NullLogger<BackupService>.Instance)
            .CreateBackupAsync(clubId, "test", ct);
    }

    private async Task RestoreAsync(Guid clubId, ClubBackupData backup, CancellationToken ct,
        CommandTiming timing = null)
    {
        await using var context = _db.NewContext(timing);
        await new BackupService(context, NullLogger<BackupService>.Instance)
            .RestoreBackupAsync(clubId, backup, cancellationToken: ct);
    }

    // A club's backup as normalized JSON: no metadata, arrays sorted, so two backups of the same
    // data compare equal.
    private async Task<string> BackupJsonAsync(Guid clubId, CancellationToken ct)
    {
        var backup = await BackupAsync(clubId, ct);
        backup.Metadata = null;
        return Normalize(JsonSerializer.SerializeToNode(backup, JsonOptions));
    }

    // The rows that belong to no club, and the other clubs' own rows.
    private async Task<string> SitewideJsonAsync(CancellationToken ct)
    {
        await using var c = _db.NewContext();
        var sharedSystems = c.ScoringSystems.AsNoTracking().Where(s => s.ClubId == null);
        var snapshot = new Dictionary<string, object>
        {
            ["ChangeTypes"] = await c.ChangeTypes.AsNoTracking().ToListAsync(ct),
            ["SharedScoringSystems"] = await sharedSystems.ToListAsync(ct),
            ["SharedScoreCodes"] = await c.ScoreCodes.AsNoTracking()
                .Where(sc => sharedSystems.Any(s => s.Id == sc.ScoringSystemId)).ToListAsync(ct),
            ["SharedHandicapSystems"] = await c.HandicapSystems.AsNoTracking().Where(h => h.ClubId == null).ToListAsync(ct),
            ["ScoringSystemClubAccess"] = await c.ScoringSystemClubAccess.AsNoTracking().ToListAsync(ct),
            ["UserPermissions"] = await c.UserPermissions.AsNoTracking().ToListAsync(ct),
            ["Supporters"] = await c.Supporters.AsNoTracking().ToListAsync(ct),
            ["SystemAlerts"] = await c.SystemAlerts.AsNoTracking().ToListAsync(ct),
            ["ClubRequests"] = await c.ClubRequests.AsNoTracking().ToListAsync(ct),
            ["OtherClubs"] = await c.Clubs.AsNoTracking().Where(cl => cl.Id != _db.ClubA).ToListAsync(ct),
            ["OtherClubsRaceCount"] = await c.Races.CountAsync(r => r.ClubId != _db.ClubA, ct),
            ["OtherClubsWeatherCount"] = await c.Races.CountAsync(r => r.ClubId != _db.ClubA && r.Weather != null, ct),
        };
        return Normalize(JsonSerializer.SerializeToNode(snapshot, JsonOptions));
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles
    };

    private static string Normalize(JsonNode node) => Sorted(node)?.ToJsonString() ?? "null";

    private static JsonNode Sorted(JsonNode node) => node switch
    {
        JsonObject obj => new JsonObject(obj
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
        JsonArray array => new JsonArray(array
            .Select(Sorted)
            .OrderBy(n => n?.ToJsonString() ?? "", StringComparer.Ordinal)
            .ToArray()),
        null => null,
        _ => node.DeepClone()
    };

    // Records how long each command took.
    public sealed class CommandTiming : DbCommandInterceptor
    {
        private readonly ConcurrentBag<(TimeSpan Duration, string Sql)> _commands = [];

        public IReadOnlyList<(TimeSpan Duration, string Sql)> Slowest(int count) =>
            _commands.OrderByDescending(c => c.Duration).Take(count).ToList();

        private void Record(CommandExecutedEventData data) =>
            _commands.Add((data.Duration, data.Command.CommandText.Length > 400
                ? data.Command.CommandText[..400]
                : data.Command.CommandText));

        public override ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            Record(eventData);
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<int> NonQueryExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Record(eventData);
            return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object> ScalarExecutedAsync(DbCommand command,
            CommandExecutedEventData eventData, object result, CancellationToken cancellationToken = default)
        {
            Record(eventData);
            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }
    }

    public sealed class Database : IAsyncLifetime
    {
        private const int BulkRaces = 15_000;

        private MsSqlContainer _container;
        private bool _bulkSeeded;

        public Guid ClubA { get; } = Guid.NewGuid();
        public Guid ClubB { get; } = Guid.NewGuid();
        public Guid ClubC { get; } = Guid.NewGuid();

        public SailScoresContext NewContext(DbCommandInterceptor interceptor = null)
        {
            var builder = new DbContextOptionsBuilder<SailScoresContext>()
                .UseSqlServer(_container.GetConnectionString(),
                    sql => sql.CommandTimeout(AppCommandTimeoutSeconds));
            if (interceptor != null)
            {
                builder.AddInterceptors(interceptor);
            }
            return new SailScoresContext(builder.Options);
        }

        public async ValueTask InitializeAsync()
        {
            _container = new MsSqlBuilder()
                .WithImage("mcr.microsoft.com/mssql/server:2022-latest")
                .WithPassword("IntegrationTest123!@#")
                .Build();
            await _container.StartAsync();

            await using (var migrate = NewContext())
            {
                migrate.Database.SetCommandTimeout(600);
                await migrate.Database.MigrateAsync();
            }

            await using var context = NewContext();
            context.ScoringSystems.Add(new Db.ScoringSystem
            {
                Id = Guid.NewGuid(),
                Name = "Shared Appendix A",
                DiscardPattern = "0,1",
                CalculatorType = ScoringCalculatorType.AppendixA
            });
            SeedClub(context, ClubA, "Restored Club", "RESTA", races: 3);
            SeedClub(context, ClubB, "Bystander Club", "BYSTB", races: 3);
            SeedClub(context, ClubC, "Bulk Club", "BULKC", races: 1);
            await context.SaveChangesAsync();
            // Each club's template as its default (a separate update: the club and its templates
            // point at each other).
            await context.Database.ExecuteSqlRawAsync(
                "UPDATE Clubs SET DefaultSeriesResultsTemplateId = (SELECT TOP 1 t.Id FROM SeriesResultsTemplates t WHERE t.ClubId = Clubs.Id)");
        }

        public async ValueTask DisposeAsync()
        {
            if (_container != null)
            {
                await _container.DisposeAsync();
            }
        }

        // Many races with weather in club C: restore's cleanups must not scale with the whole
        // database.
        public async Task EnsureBulkRacesAsync(CancellationToken ct)
        {
            if (_bulkSeeded)
            {
                return;
            }
            await using var context = NewContext();
            context.Database.SetCommandTimeout(600);
            var fleetId = await context.Fleets.Where(f => f.ClubId == ClubC).Select(f => f.Id).SingleAsync(ct);
            await context.Database.ExecuteSqlRawAsync($$"""
                WITH n AS (
                    SELECT TOP ({{BulkRaces}}) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i
                    FROM sys.all_objects a CROSS JOIN sys.all_objects b)
                SELECT i, NEWID() AS RaceId, NEWID() AS WeatherId INTO #bulk FROM n;
                INSERT INTO Weather (Id, Description, CreatedDateUtc)
                    SELECT WeatherId, 'Bulk', SYSUTCDATETIME() FROM #bulk;
                INSERT INTO Races (Id, ClubId, FleetId, Name, [Date], [Order], State, TrackTimes, WeatherId)
                    SELECT RaceId, {0}, {1}, CONCAT('Bulk ', i), DATEADD(day, i % 365, '2020-01-01'),
                        i, {{(int)RaceState.Raced}}, 0, WeatherId
                    FROM #bulk;
                DROP TABLE #bulk;
                """, [ClubC, fleetId], ct);
            _bulkSeeded = true;
        }

        private static void SeedClub(SailScoresContext context, Guid clubId, string name, string initials, int races)
        {
            var club = new Db.Club { Id = clubId, Name = name, Initials = initials, Locale = "en-US", EnableCustomCompetitorFields = true };
            context.Clubs.Add(club);
            var boatClass = new Db.BoatClass { Id = Guid.NewGuid(), ClubId = clubId, Name = "Laser" };
            var season = new Db.Season
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = "2026", UrlName = "2026",
                Start = new DateTime(2026, 1, 1), End = new DateTime(2026, 12, 31)
            };
            var system = new Db.ScoringSystem
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"{initials} Appendix A", DiscardPattern = "0,1"
            };
            var fleet = new Db.Fleet
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = "Fleet", ShortName = "F", IsActive = true,
                FleetType = FleetType.SelectedBoats
            };
            context.AddRange(boatClass, season, system, fleet);
            context.ScoreCodes.Add(new Db.ScoreCode
            {
                Id = Guid.NewGuid(), ScoringSystemId = system.Id, Name = "DNF", Formula = "FIN+", FormulaValueDecimal = 1m
            });
            context.FleetBoatClasses.Add(new Db.FleetBoatClass { FleetId = fleet.Id, BoatClassId = boatClass.Id });

            // Handicaps, custom competitor fields and a results template: club setup that restore
            // replaces, with foreign keys that order its deletes.
            var handicapSystem = new Db.HandicapSystem { Id = Guid.NewGuid(), ClubId = clubId, Name = $"{initials} PY" };
            context.HandicapSystems.Add(handicapSystem);
            context.ClassHandicaps.Add(new Db.ClassHandicap
            {
                Id = Guid.NewGuid(), BoatClassId = boatClass.Id, HandicapSystemId = handicapSystem.Id, Value = 1100m
            });
            var hullField = new Db.CompetitorFieldDefinition
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = "Hull", DataType = Db.CustomFieldDataType.Text, DisplayOrder = 1
            };
            context.CompetitorFieldDefinitions.Add(hullField);
            var template = new Db.SeriesResultsTemplate { Id = Guid.NewGuid(), ClubId = clubId, Name = $"{initials} results" };
            template.CustomFields.Add(new Db.SeriesResultsTemplateCustomField
            {
                Id = Guid.NewGuid(), SeriesResultsTemplateId = template.Id, FieldDefinitionId = hullField.Id, DisplayOrder = 1
            });
            template.ScoreCodes.Add(new Db.SeriesResultsTemplateScoreCode
            {
                Id = Guid.NewGuid(), SeriesResultsTemplateId = template.Id, Code = "DNC", Faded = true
            });
            context.SeriesResultsTemplates.Add(template);

            var competitors = Enumerable.Range(1, 3).Select(i => new Db.Competitor
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"{initials} Sailor {i}", SailNumber = $"{i}",
                BoatClassId = boatClass.Id, IsActive = true, Created = new DateTime(2026, 1, 1)
            }).ToList();
            context.Competitors.AddRange(competitors);
            foreach (var competitor in competitors)
            {
                context.CompetitorFleets.Add(new Db.CompetitorFleet { CompetitorId = competitor.Id, FleetId = fleet.Id });
                context.CompetitorFieldValues.Add(new Db.CompetitorFieldValue
                {
                    Id = Guid.NewGuid(), CompetitorId = competitor.Id, FieldDefinitionId = hullField.Id, Value = $"Hull {competitor.SailNumber}"
                });
                context.CompetitorChanges.Add(new Db.CompetitorChange
                {
                    Id = Guid.NewGuid(), CompetitorId = competitor.Id, ChangeTypeId = Db.ChangeType.CreatedId,
                    ChangedBy = "test", ChangeTimeStamp = new DateTime(2026, 1, 1), Summary = "Created"
                });
            }

            var series = new Db.Series
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = "Summer", UrlName = "summer", Season = season,
                ScoringSystemId = system.Id, FleetId = fleet.Id, Type = Db.SeriesType.Standard,
                SeriesResultsTemplateId = template.Id
            };
            context.Series.Add(series);

            // HMS heats: race 1 is heat A of a RaceSet, with the boats its division scheduled.
            // Heat entries restrict deleting competitors, like custom field values.
            var raceSet = new Db.RaceSet
            {
                Id = Guid.NewGuid(), ClubId = clubId, SeriesId = series.Id, Number = 1, Name = "Race 1",
                Settings = "{\"PromoteCount\":4}"
            };
            context.RaceSets.Add(raceSet);
            for (int r = 1; r <= races; r++)
            {
                var race = new Db.Race
                {
                    Id = Guid.NewGuid(), ClubId = clubId, Name = $"Race {r}", Date = new DateTime(2026, 6, r),
                    Fleet = fleet, State = RaceState.Raced, Order = r,
                    Weather = new Db.Weather { Id = Guid.NewGuid(), Description = "Breezy", WindSpeedMeterPerSecond = 5m }
                };
                if (r == 1)
                {
                    race.RaceSetId = raceSet.Id;
                    race.StartName = "A";
                    race.StartRank = 1;
                }
                context.Races.Add(race);
                context.SeriesRaces.Add(new Db.SeriesRace { SeriesId = series.Id, RaceId = race.Id });
                for (int p = 0; p < competitors.Count; p++)
                {
                    context.Scores.Add(new Db.Score
                    {
                        Id = Guid.NewGuid(), RaceId = race.Id, CompetitorId = competitors[p].Id,
                        Place = p == 2 ? null : p + 1, Code = p == 2 ? "DNF" : null,
                        RaceSetPlace = r == 1 && p < 2 ? p + 1 : null
                    });
                    if (r == 1)
                    {
                        context.RaceEntries.Add(new Db.RaceEntry
                        {
                            Id = Guid.NewGuid(), RaceId = race.Id, CompetitorId = competitors[p].Id,
                            Order = p + 1, Reason = RaceEntryReason.Seeded
                        });
                    }
                }
            }

            var regatta = new Db.Regatta
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = "Champs", UrlName = "champs", Season = season,
                StartDate = new DateTime(2026, 8, 1), EndDate = new DateTime(2026, 8, 2), ScoringSystemId = system.Id
            };
            context.Regattas.Add(regatta);
            context.RegattaSeries.Add(new Db.RegattaSeries { RegattaId = regatta.Id, SeriesId = series.Id });
            context.RegattaFleets.Add(new Db.RegattaFleet { RegattaId = regatta.Id, FleetId = fleet.Id });

            // Team racing: two teams in the regatta, and race 1 sailed between them. Team members
            // restrict deleting competitors, and race sides restrict deleting teams.
            var teams = Enumerable.Range(1, 2).Select(i => new Db.Team
            {
                Id = Guid.NewGuid(), ClubId = clubId, RegattaId = regatta.Id, Name = $"{initials} Team {i}", Order = i
            }).ToList();
            context.Teams.AddRange(teams);
            for (int p = 0; p < competitors.Count; p++)
            {
                context.TeamMembers.Add(new Db.TeamMember { Id = Guid.NewGuid(), TeamId = teams[p % 2].Id, CompetitorId = competitors[p].Id });
            }
            var firstRace = context.ChangeTracker.Entries<Db.Race>().Select(e => e.Entity).First(r => r.ClubId == clubId && r.Order == 1);
            context.RaceTeams.Add(new Db.RaceTeam { Id = Guid.NewGuid(), RaceId = firstRace.Id, TeamId = teams[0].Id, Side = TeamSide.Port });
            context.RaceTeams.Add(new Db.RaceTeam { Id = Guid.NewGuid(), RaceId = firstRace.Id, TeamId = teams[1].Id, Side = TeamSide.Starboard });
            context.Announcements.Add(new Db.Announcement
            {
                Id = Guid.NewGuid(), ClubId = clubId, Content = $"Welcome to {name}",
                CreatedDate = new DateTime(2026, 1, 1), CreatedLocalDate = new DateTime(2026, 1, 1), CreatedBy = "test"
            });
        }
    }
}
