using Xunit;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SailScores.Core.Model.BackupEntities;
using Db = SailScores.Database.Entities;
using System.Collections.Generic;
using System.Reflection;

namespace SailScores.Test.Unit.Core.Services;

public class BackupServiceTests
{
    private readonly BackupService _service;
    private readonly ISailScoresContext _context;
    private readonly Guid _clubId;

    public BackupServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _clubId = _context.Clubs.FirstAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult().Id;
        _service = new BackupService(_context, NullLogger<BackupService>.Instance);
    }

    #region Basic Backup Tests

    [Fact]
    public async Task CreateBackupAsync_WithValidClub_ReturnsBackupData()
    {
        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Assert
        Assert.NotNull(backup);
        Assert.NotNull(backup.Metadata);
        Assert.Equal(_clubId, backup.Metadata.SourceClubId);
        Assert.Equal("testuser", backup.Metadata.CreatedBy);
        Assert.Equal(ClubBackupMetadata.CurrentVersion, backup.Metadata.Version);
    }

    [Fact]
    public async Task CreateBackupAsync_WithInvalidClubId_ThrowsException()
    {
        // Arrange
        var invalidClubId = Guid.NewGuid();

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.CreateBackupAsync(invalidClubId, "testuser", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task CreateBackupAsync_WithClubData_BacksUpAllEntities()
    {
        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Assert - Verify all collections are populated or at least initialized
        Assert.NotNull(backup.BoatClasses);
        Assert.NotNull(backup.Seasons);
        Assert.NotNull(backup.Fleets);
        Assert.NotNull(backup.Competitors);
        Assert.NotNull(backup.ScoringSystems);
        Assert.NotNull(backup.HandicapSystems);
        Assert.NotNull(backup.CompetitorHandicaps);
        Assert.NotNull(backup.Series);
        Assert.NotNull(backup.Races);
        Assert.NotNull(backup.Regattas);
        Assert.NotNull(backup.Announcements);
        Assert.NotNull(backup.Documents);
        Assert.NotNull(backup.ClubSequences);
        Assert.NotNull(backup.CompetitorForwarders);
        Assert.NotNull(backup.RegattaForwarders);
        Assert.NotNull(backup.SeriesForwarders);
    }

    [Fact]
    public async Task CreateBackupAsync_WithScoringSystemHierarchy_PreservesParentSystemId()
    {
        // Arrange - Create a scoring system with a parent
        var parentSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Parent System",
            DiscardPattern = "0"
        };
        _context.ScoringSystems.Add(parentSystem);

        var childSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Child System",
            DiscardPattern = "0",
            ParentSystemId = parentSystem.Id
        };
        _context.ScoringSystems.Add(childSystem);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Assert
        var backedUpChild = backup.ScoringSystems.FirstOrDefault(s => s.Name == "Child System");
        Assert.NotNull(backedUpChild);
        Assert.Equal(parentSystem.Id, backedUpChild.ParentSystemId);
    }

    [Fact]
    public async Task CreateBackupAsync_IncludesHandicapSystemsAndCompetitorHandicaps()
    {
        // Arrange
        var clubSystem = new Db.HandicapSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Club Handicap",
            SystemType = Db.HandicapSystemType.PhrfToT,
            Description = "Club handicap system"
        };
        _context.HandicapSystems.Add(clubSystem);

        var competitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        _context.CompetitorHandicaps.Add(new Db.CompetitorHandicap
        {
            Id = Guid.NewGuid(),
            CompetitorId = competitor.Id,
            HandicapSystemId = clubSystem.Id,
            Value = 105.5m,
            EffectiveFrom = DateTime.UtcNow.Date,
            Notes = "Test handicap"
        });

        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(backup.HandicapSystems, hs => hs.Name == "Club Handicap");
        Assert.Contains(backup.CompetitorHandicaps, ch => ch.Value == 105.5m);
    }

    #endregion

    #region Validation Tests

    [Fact]
    public void ValidateBackup_WithNullBackup_ReturnsInvalid()
    {
        // Act
        var result = _service.ValidateBackup(null);

        // Assert
        Assert.False(result.IsValid);
        Assert.Contains("null", result.ErrorMessage);
    }

    [Fact]
    public void ValidateBackup_WithNullMetadata_ReturnsInvalid()
    {
        // Arrange
        var backup = new ClubBackupData { Metadata = null };

        // Act
        var result = _service.ValidateBackup(backup);

        // Assert
        Assert.False(result.IsValid);
        Assert.Contains("metadata", result.ErrorMessage.ToLower());
    }

    [Fact]
    public void ValidateBackup_WithNewerVersion_ReturnsInvalid()
    {
        // Arrange
        var backup = new ClubBackupData
        {
            Metadata = new ClubBackupMetadata
            {
                Version = ClubBackupMetadata.CurrentVersion + 1,
                SourceClubName = "Test Club",
                CreatedDateUtc = DateTime.UtcNow
            }
        };

        // Act
        var result = _service.ValidateBackup(backup);

        // Assert
        Assert.False(result.IsValid);
        Assert.Contains("newer", result.ErrorMessage);
    }

    [Fact]
    public void ValidateBackup_WithValidBackup_ReturnsValid()
    {
        // Arrange
        var backup = new ClubBackupData
        {
            Metadata = new ClubBackupMetadata
            {
                Version = ClubBackupMetadata.CurrentVersion,
                SourceClubName = "Test Club",
                CreatedDateUtc = DateTime.UtcNow
            }
        };

        // Act
        var result = _service.ValidateBackup(backup);

        // Assert
        Assert.True(result.IsValid);
        Assert.Equal(backup.Metadata.SourceClubName, result.SourceClubName);
    }

    #endregion

    #region Restore Tests

    [Fact]
    public async Task RestoreBackupAsync_WithValidBackup_RestoresData()
    {
        // Arrange
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Act
        var result = await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task RestoreBackupAsync_HiddenFleetAndCourseDistance_Restored()
    {
        var ct = TestContext.Current.CancellationToken;
        var fleet = await _context.Fleets.FirstAsync(f => f.ClubId == _clubId, ct);
        fleet.IsHidden = true;
        var race = await _context.Races.FirstAsync(r => r.ClubId == _clubId, ct);
        race.CourseDistance = 2.5m;
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        Assert.True((await _context.Fleets.SingleAsync(f => f.ClubId == _clubId && f.Name == fleet.Name, ct)).IsHidden);
        Assert.Equal(2.5m, (await _context.Races.SingleAsync(r => r.ClubId == _clubId && r.Name == race.Name, ct)).CourseDistance);
    }

    [Fact]
    public async Task RestoreBackupAsync_PhrfTotFactors_Restored()
    {
        var ct = TestContext.Current.CancellationToken;
        _context.HandicapSystems.Add(new Db.HandicapSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Club ToT factors",
            SystemType = Db.HandicapSystemType.PhrfToT,
            PhrfTotA = 650m,
            PhrfTotB = 550m
        });
        var race = await _context.Races.FirstAsync(r => r.ClubId == _clubId, ct);
        race.PhrfTotB = 480m;
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        var system = await _context.HandicapSystems.SingleAsync(h => h.ClubId == _clubId && h.Name == "Club ToT factors", ct);
        Assert.Equal(650m, system.PhrfTotA);
        Assert.Equal(550m, system.PhrfTotB);
        Assert.Equal(480m, (await _context.Races.SingleAsync(r => r.ClubId == _clubId && r.Name == race.Name, ct)).PhrfTotB);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public async Task RestoreBackupAsync_ClubVisibility_HiddenClubStaysHidden(
        bool targetHidden, bool backupHidden, bool expectedHidden)
    {
        var ct = TestContext.Current.CancellationToken;
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);
        backup.IsHidden = backupHidden;
        var club = await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct);
        club.IsHidden = targetHidden;
        await _context.SaveChangesAsync(ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        Assert.Equal(expectedHidden, (await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct)).IsHidden);
    }

    [Fact]
    public async Task RestoreBackupAsync_ClassHandicaps_RestoredWithTheirBoatClass()
    {
        var ct = TestContext.Current.CancellationToken;
        var boatClass = await _context.BoatClasses.FirstAsync(bc => bc.ClubId == _clubId, ct);
        var shared = new Db.HandicapSystem { Id = Guid.NewGuid(), Name = "Shared PY" };
        _context.HandicapSystems.Add(shared);
        _context.ClassHandicaps.Add(new Db.ClassHandicap
        {
            Id = Guid.NewGuid(), BoatClassId = boatClass.Id, HandicapSystemId = shared.Id, Value = 1100m, Notes = "2026"
        });
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        var restoredClass = await _context.BoatClasses.SingleAsync(bc => bc.ClubId == _clubId && bc.Name == boatClass.Name, ct);
        var handicap = await _context.ClassHandicaps.SingleAsync(ct);
        Assert.Equal((restoredClass.Id, shared.Id, 1100m, "2026"),
            (handicap.BoatClassId, handicap.HandicapSystemId, handicap.Value, handicap.Notes));
    }

    [Fact]
    public async Task RestoreBackupAsync_CustomFieldsAndTemplates_RestoredAndLinked()
    {
        var ct = TestContext.Current.CancellationToken;
        var club = await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct);
        var competitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, ct);
        var series = await _context.Series.FirstAsync(s => s.ClubId == _clubId, ct);
        var field = new Db.CompetitorFieldDefinition
        {
            Id = Guid.NewGuid(), ClubId = _clubId, Name = "Hull", DataType = Db.CustomFieldDataType.Text, DisplayOrder = 1
        };
        var template = new Db.SeriesResultsTemplate { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Club results" };
        template.CustomFields.Add(new Db.SeriesResultsTemplateCustomField
        {
            Id = Guid.NewGuid(), SeriesResultsTemplateId = template.Id, FieldDefinitionId = field.Id, DisplayOrder = 2
        });
        template.ScoreCodes.Add(new Db.SeriesResultsTemplateScoreCode
        {
            Id = Guid.NewGuid(), SeriesResultsTemplateId = template.Id, Code = "DNC", Faded = true
        });
        _context.CompetitorFieldDefinitions.Add(field);
        _context.CompetitorFieldValues.Add(new Db.CompetitorFieldValue
        {
            Id = Guid.NewGuid(), CompetitorId = competitor.Id, FieldDefinitionId = field.Id, Value = "Blue"
        });
        _context.SeriesResultsTemplates.Add(template);
        club.DefaultSeriesResultsTemplateId = template.Id;
        series.SeriesResultsTemplateId = template.Id;
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        var restoredField = await _context.CompetitorFieldDefinitions.SingleAsync(d => d.ClubId == _clubId, ct);
        Assert.NotEqual(field.Id, restoredField.Id);
        var restoredCompetitor = await _context.Competitors.SingleAsync(c => c.ClubId == _clubId && c.Name == competitor.Name, ct);
        var value = await _context.CompetitorFieldValues.SingleAsync(ct);
        Assert.Equal((restoredCompetitor.Id, restoredField.Id, "Blue"), (value.CompetitorId, value.FieldDefinitionId, value.Value));
        var restoredTemplate = await _context.SeriesResultsTemplates
            .Include(t => t.CustomFields).Include(t => t.ScoreCodes)
            .SingleAsync(t => t.ClubId == _clubId, ct);
        Assert.NotEqual(template.Id, restoredTemplate.Id);
        Assert.Equal(restoredField.Id, Assert.Single(restoredTemplate.CustomFields).FieldDefinitionId);
        Assert.True(Assert.Single(restoredTemplate.ScoreCodes).Faded);
        var restoredClub = await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct);
        Assert.Equal(restoredTemplate.Id, restoredClub.DefaultSeriesResultsTemplateId);
        var restoredSeries = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.Name == series.Name, ct);
        Assert.Equal(restoredTemplate.Id, restoredSeries.SeriesResultsTemplateId);
    }

    // A backup made before templates and custom fields were backed up leaves the club's.
    [Fact]
    public async Task RestoreBackupAsync_OlderBackupWithoutTemplates_KeepsTheClubsTemplates()
    {
        var ct = TestContext.Current.CancellationToken;
        var club = await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct);
        var template = new Db.SeriesResultsTemplate { Id = Guid.NewGuid(), ClubId = _clubId, Name = "Club results" };
        _context.SeriesResultsTemplates.Add(template);
        club.DefaultSeriesResultsTemplateId = template.Id;
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);
        backup.SeriesResultsTemplates = null;
        backup.CompetitorFieldDefinitions = null;
        backup.CompetitorFieldValues = null;
        backup.ClassHandicaps = null;

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        Assert.Equal(template.Id, (await _context.SeriesResultsTemplates.SingleAsync(ct)).Id);
        Assert.Equal(template.Id, (await _context.Clubs.SingleAsync(c => c.Id == _clubId, ct)).DefaultSeriesResultsTemplateId);
    }

    // Change types are sitewide with fixed ids, and other clubs' competitor changes depend on
    // them: a restore keeps both.
    [Fact]
    public async Task RestoreBackupAsync_ChangeTypes_KeptWithTheirIdsAndOtherClubsChangesKept()
    {
        var ct = TestContext.Current.CancellationToken;
        _context.ChangeTypes.Add(new Db.ChangeType { Id = Db.ChangeType.CreatedId, Name = "Created" });
        var mine = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, ct);
        var otherClub = new Db.Club { Id = Guid.NewGuid(), Name = "Other Club", Initials = "OTHER" };
        var theirs = new Db.Competitor { Id = Guid.NewGuid(), ClubId = otherClub.Id, Name = "Theirs", SailNumber = "9" };
        _context.Clubs.Add(otherClub);
        _context.Competitors.Add(theirs);
        _context.CompetitorChanges.Add(new Db.CompetitorChange
        {
            Id = Guid.NewGuid(), CompetitorId = mine.Id, ChangeTypeId = Db.ChangeType.CreatedId,
            ChangeTimeStamp = DateTime.UtcNow, Summary = "Mine"
        });
        _context.CompetitorChanges.Add(new Db.CompetitorChange
        {
            Id = Guid.NewGuid(), CompetitorId = theirs.Id, ChangeTypeId = Db.ChangeType.CreatedId,
            ChangeTimeStamp = DateTime.UtcNow, Summary = "Theirs"
        });
        await _context.SaveChangesAsync(ct);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", ct);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: ct);

        var type = Assert.Single(await _context.ChangeTypes.ToListAsync(ct));
        Assert.Equal(Db.ChangeType.CreatedId, type.Id);
        var changes = await _context.CompetitorChanges.ToListAsync(ct);
        Assert.Contains(changes, c => c.CompetitorId == theirs.Id && c.Summary == "Theirs");
        var restored = Assert.Single(changes, c => c.Summary == "Mine");
        Assert.Equal(Db.ChangeType.CreatedId, restored.ChangeTypeId);
        Assert.NotEqual(mine.Id, restored.CompetitorId);
    }

    [Fact]
    public async Task RestoreBackupAsync_RaceSetWithStart_RestoresRaceSetAndStart()
    {
        // Arrange
        var series = await _context.Series.SingleAsync(s => s.UrlName == "SeriesOne", TestContext.Current.CancellationToken);
        var race = await _context.Races.SingleAsync(r => r.SeriesRaces.Any(sr => sr.SeriesId == series.Id), TestContext.Current.CancellationToken);
        var raceSet = new Db.RaceSet
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            SeriesId = series.Id,
            Number = 1,
            Name = "Race 1",
            Settings = "{\"PromoteCount\":4}"
        };
        _context.RaceSets.Add(raceSet);
        race.RaceSetId = raceSet.Id;
        race.StartName = "A";
        race.StartRank = 1;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredSet = await _context.RaceSets.SingleAsync(rs => rs.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.NotEqual(raceSet.Id, restoredSet.Id);
        Assert.Equal("Race 1", restoredSet.Name);
        Assert.Equal(1, restoredSet.Number);
        Assert.Equal("{\"PromoteCount\":4}", restoredSet.Settings);
        var restoredSeries = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.UrlName == "SeriesOne", TestContext.Current.CancellationToken);
        Assert.Equal(restoredSeries.Id, restoredSet.SeriesId);
        var restoredRace = await _context.Races.SingleAsync(r => r.RaceSetId == restoredSet.Id, TestContext.Current.CancellationToken);
        Assert.Equal("A", restoredRace.StartName);
        Assert.Equal(1, restoredRace.StartRank);
    }

    // Team racing: a regatta's teams with their boats, and a race's sides and flight.
    [Fact]
    public async Task RestoreBackupAsync_Teams_RestoresTeamsMembersAndRaceSides()
    {
        // Arrange
        var regatta = await _context.Regattas.FirstAsync(r => r.ClubId == _clubId, TestContext.Current.CancellationToken);
        var race = await _context.Races.FirstAsync(r => r.ClubId == _clubId, TestContext.Current.CancellationToken);
        var competitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        var team = new Db.Team { Id = Guid.NewGuid(), ClubId = _clubId, RegattaId = regatta.Id, Name = "Red", ShortName = "R", Order = 2 };
        _context.Teams.Add(team);
        _context.TeamMembers.Add(new Db.TeamMember { Id = Guid.NewGuid(), TeamId = team.Id, CompetitorId = competitor.Id });
        _context.RaceTeams.Add(new Db.RaceTeam { Id = Guid.NewGuid(), RaceId = race.Id, TeamId = team.Id, Side = SailScores.Api.Enumerations.TeamSide.Starboard });
        race.Flight = 3;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredTeam = await _context.Teams.SingleAsync(t => t.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.NotEqual(team.Id, restoredTeam.Id);
        Assert.Equal("Red", restoredTeam.Name);
        Assert.Equal("R", restoredTeam.ShortName);
        Assert.Equal(2, restoredTeam.Order);
        var restoredRegatta = await _context.Regattas.SingleAsync(r => r.ClubId == _clubId && r.UrlName == regatta.UrlName, TestContext.Current.CancellationToken);
        Assert.Equal(restoredRegatta.Id, restoredTeam.RegattaId);
        var member = await _context.TeamMembers.SingleAsync(m => m.TeamId == restoredTeam.Id, TestContext.Current.CancellationToken);
        Assert.True(await _context.Competitors.AnyAsync(c => c.Id == member.CompetitorId && c.ClubId == _clubId, TestContext.Current.CancellationToken));
        var side = await _context.RaceTeams.SingleAsync(rt => rt.TeamId == restoredTeam.Id, TestContext.Current.CancellationToken);
        Assert.Equal(SailScores.Api.Enumerations.TeamSide.Starboard, side.Side);
        var restoredRace = await _context.Races.SingleAsync(r => r.Id == side.RaceId, TestContext.Current.CancellationToken);
        Assert.Equal(3, restoredRace.Flight);
    }

    // Team racing: a stage's settings, and race wins deducted from a team in it.
    [Fact]
    public async Task RestoreBackupAsync_TeamStagesAndPenalties_Restored()
    {
        // Arrange
        var regatta = await _context.Regattas.FirstAsync(r => r.ClubId == _clubId, TestContext.Current.CancellationToken);
        var series = await _context.Series.Where(s => s.ClubId == _clubId).Take(2).ToListAsync(TestContext.Current.CancellationToken);
        var team = new Db.Team { Id = Guid.NewGuid(), ClubId = _clubId, RegattaId = regatta.Id, Name = "Red", Order = 1 };
        _context.Teams.Add(team);
        _context.TeamStages.Add(new Db.TeamStage { SeriesId = series[0].Id, IsCompleted = true, CarryForwardFromSeriesId = series[1].Id, DisplayOrder = 2 });
        _context.TeamPenalties.Add(new Db.TeamPenalty { Id = Guid.NewGuid(), SeriesId = series[0].Id, TeamId = team.Id, WinsDeducted = 0.5m, Reason = "Race 1.2: rule 2" });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredFirst = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.UrlName == series[0].UrlName, TestContext.Current.CancellationToken);
        var restoredSecond = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.UrlName == series[1].UrlName, TestContext.Current.CancellationToken);
        var stage = await _context.TeamStages.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(restoredFirst.Id, stage.SeriesId);
        Assert.True(stage.IsCompleted);
        Assert.Equal(restoredSecond.Id, stage.CarryForwardFromSeriesId);
        Assert.Equal(2, stage.DisplayOrder);
        var penalty = await _context.TeamPenalties.SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(restoredFirst.Id, penalty.SeriesId);
        Assert.Equal(0.5m, penalty.WinsDeducted);
        Assert.Equal("Race 1.2: rule 2", penalty.Reason);
        Assert.True(await _context.Teams.AnyAsync(t => t.Id == penalty.TeamId && t.ClubId == _clubId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RestoreBackupAsync_StartWithoutItsRaceSet_RestoresOrdinaryRace()
    {
        // Arrange
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        var race = backup.Races.First();
        race.RaceSetId = Guid.NewGuid();
        race.StartName = "A";
        race.StartRank = 1;

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.False(await _context.Races.AnyAsync(r => r.ClubId == _clubId && (r.RaceSetId != null || r.StartName != null), TestContext.Current.CancellationToken));
        Assert.Equal(backup.Races.Count, await _context.Races.CountAsync(r => r.ClubId == _clubId, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RestoreBackupAsync_WithInvalidBackup_ThrowsException()
    {
        // Arrange
        var invalidBackup = new ClubBackupData { Metadata = null };

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _service.RestoreBackupAsync(_clubId, invalidBackup, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RestoreBackupAsync_PreserveClubName_KeepsClubName()
    {
        // Arrange
        var club = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        var originalName = club.Name;
        var originalInitials = club.Initials;
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        backup.Name = "Different Name";
        backup.Url = "http://different.url";

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal(originalName, restoredClub.Name); // Name is preserved
        Assert.Equal("http://different.url", restoredClub.Url); // URL is always updated
        Assert.Equal(originalInitials, restoredClub.Initials); // Initials are always preserved
    }

    [Fact]
    public async Task RestoreBackupAsync_LinkPreviewSettingOff_KeepsItOff()
    {
        var club = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        club.ShowResultsInLinkPreviews = false;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        club.ShowResultsInLinkPreviews = true;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        var restoredClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        Assert.False(backup.ShowResultsInLinkPreviews);
        Assert.False(restoredClub.ShowResultsInLinkPreviews);
    }

    [Fact]
    public async Task RestoreBackupAsync_BackupWithoutLinkPreviewSetting_TurnsItOn()
    {
        var club = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        backup.ShowResultsInLinkPreviews = null;
        club.ShowResultsInLinkPreviews = false;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        var restoredClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        Assert.True(restoredClub.ShowResultsInLinkPreviews);
    }

    [Fact]
    public async Task RestoreBackupAsync_DontPreserveClubName_UpdatesClubNameButNotUrl()
    {
        // Arrange
        var club = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        var originalInitials = club.Initials;
        var originalUrl = club.Url;
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        backup.Name = "Different Name";
        backup.Url = "http://different.url";

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: false, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal("Different Name", restoredClub.Name); // Name is updated
        Assert.Equal("http://different.url", restoredClub.Url); // URL is always updated
        Assert.Equal(originalInitials, restoredClub.Initials); // Initials are always preserved
    }

    [Fact]
    public async Task RestoreBackupAsync_ClearsExistingData_BeforeRestore()
    {
        // Arrange
        var initialCompetitorCount = await _context.Competitors.CountAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Add a new competitor
        _context.Competitors.Add(new Db.Competitor
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Extra Competitor",
            SailNumber = "999",
            BoatClassId = (await _context.BoatClasses.FirstAsync(bc => bc.ClubId == _clubId, TestContext.Current.CancellationToken)).Id
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var beforeRestoreCount = await _context.Competitors.CountAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal(initialCompetitorCount + 1, beforeRestoreCount);

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert - Should be back to original count (new GUIDs but same data)
        var afterRestoreCount = await _context.Competitors.CountAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal(initialCompetitorCount, afterRestoreCount);
    }

    #endregion

    #region Round-Trip Tests

    [Fact]
    public async Task BackupAndRestore_RoundTrip_PreservesCompetitorData()
    {
        // Arrange
        var originalCompetitors = await _context.Competitors
            .Where(c => c.ClubId == _clubId)
            .AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);

        // Act - Backup
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Act - Restore
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredCompetitors = await _context.Competitors
            .Where(c => c.ClubId == _clubId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(originalCompetitors.Count, restoredCompetitors.Count);

        // Verify field-by-field (GUIDs will be different)
        foreach (var original in originalCompetitors)
        {
            var restored = restoredCompetitors.FirstOrDefault(c => 
                c.SailNumber == original.SailNumber && 
                c.Name == original.Name);
            Assert.NotNull(restored);
            Assert.Equal(original.BoatName, restored.BoatName);
            Assert.Equal(original.AlternativeSailNumber, restored.AlternativeSailNumber);
            Assert.Equal(original.HomeClubName, restored.HomeClubName);
            Assert.Equal(original.Notes, restored.Notes);
            Assert.Equal(original.IsActive, restored.IsActive);
        }
    }

    [Fact]
    public async Task BackupAndRestore_RoundTrip_PreservesBoatClasses()
    {
        // Arrange
        var originalBoatClasses = await _context.BoatClasses
            .Where(bc => bc.ClubId == _clubId)
            .AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);
        
        // Assert
        var restoredBoatClasses = await _context.BoatClasses
            .Where(bc => bc.ClubId == _clubId)
            .ToListAsync(TestContext.Current.CancellationToken);
        
        Assert.Equal(originalBoatClasses.Count, restoredBoatClasses.Count);
        
        foreach (var original in originalBoatClasses)
        {
            var restored = restoredBoatClasses.FirstOrDefault(bc => bc.Name == original.Name);
            Assert.NotNull(restored);
            Assert.Equal(original.Description, restored.Description);
        }
    }

    [Fact]
    public async Task BackupAndRestore_RoundTrip_PreservesSummaryRollupMode()
    {
        // Arrange
        var series = await _context.Series.FirstAsync(s => s.ClubId == _clubId, TestContext.Current.CancellationToken);
        series.SummaryRollupMode = SailScores.Api.Enumerations.SummaryRollupMode.ChildScoreAsRace;
        series.IncludeUnrankedChildScores = true;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var name = series.Name;

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restored = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.Name == name, TestContext.Current.CancellationToken);
        Assert.Equal(SailScores.Api.Enumerations.SummaryRollupMode.ChildScoreAsRace, restored.SummaryRollupMode);
        Assert.True(restored.IncludeUnrankedChildScores);
    }

    [Fact]
    public async Task RestoreBackupAsync_OlderBackupWithSingleRaceFlag_UsesChildRankAsRace()
    {
        // Arrange: a backup from before SummaryRollupMode existed.
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        var seriesBackup = backup.Series.First();
        seriesBackup.SummaryRollupMode = null;
        seriesBackup.ChildrenSeriesAsSingleRace = true;

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restored = await _context.Series.SingleAsync(s => s.ClubId == _clubId && s.Name == seriesBackup.Name, TestContext.Current.CancellationToken);
        Assert.Equal(SailScores.Api.Enumerations.SummaryRollupMode.ChildRankAsRace, restored.SummaryRollupMode);
    }

    [Fact]
    public async Task BackupAndRestore_RoundTrip_PreservesSeasons()
    {
        // Arrange
        var originalSeasons = await _context.Seasons
            .Where(s => s.ClubId == _clubId)
            .AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredSeasons = await _context.Seasons
            .Where(s => s.ClubId == _clubId)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(originalSeasons.Count, restoredSeasons.Count);

        foreach (var original in originalSeasons)
        {
            var restored = restoredSeasons.FirstOrDefault(s => s.Name == original.Name);
            Assert.NotNull(restored);
            Assert.Equal(original.UrlName, restored.UrlName);
            Assert.Equal(original.Start, restored.Start);
            Assert.Equal(original.End, restored.End);
        }
    }

    [Fact]
    public async Task BackupAndRestore_WithScoringSystemHierarchy_PreservesParentReferences()
    {
        // Arrange - Create a scoring system with a parent
        var parentSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Test Parent System",
            DiscardPattern = "0"
        };
        _context.ScoringSystems.Add(parentSystem);

        var childSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Test Child System",
            DiscardPattern = "0",
            ParentSystemId = parentSystem.Id
        };
        _context.ScoringSystems.Add(childSystem);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredParent = await _context.ScoringSystems
            .FirstOrDefaultAsync(s => s.ClubId == _clubId && s.Name == "Test Parent System", TestContext.Current.CancellationToken);
        var restoredChild = await _context.ScoringSystems
            .FirstOrDefaultAsync(s => s.ClubId == _clubId && s.Name == "Test Child System", TestContext.Current.CancellationToken);

        Assert.NotNull(restoredParent);
        Assert.NotNull(restoredChild);
        Assert.Equal(restoredParent.Id, restoredChild.ParentSystemId);
    }

    [Fact]
    public async Task BackupAndRestore_WithScoreCodeGroups_PreservesGroups()
    {
        // Arrange
        var system = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "System With Groups",
            DiscardPattern = "0"
        };
        _context.ScoringSystems.Add(system);
        var group = new Db.ScoreCodeGroup(Guid.NewGuid(), system.Id, "Breakdowns", 1, 25m, true, "DNC", 1);
        group.Codes.Add(new Db.ScoreCodeGroupCode { ScoreCodeGroupId = group.Id, CodeName = "BKD" });
        group.Codes.Add(new Db.ScoreCodeGroupCode { ScoreCodeGroupId = group.Id, CodeName = "RDG" });
        _context.ScoreCodeGroups.Add(group);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredSystem = await _context.ScoringSystems
            .SingleAsync(s => s.ClubId == _clubId && s.Name == "System With Groups", TestContext.Current.CancellationToken);
        var restoredGroups = await _context.ScoreCodeGroups
            .Include(g => g.Codes)
            .Where(g => g.ScoringSystemId == restoredSystem.Id)
            .ToListAsync(TestContext.Current.CancellationToken);
        var restoredGroup = Assert.Single(restoredGroups);
        Assert.Equal("Breakdowns", restoredGroup.Name);
        Assert.Equal(1, restoredGroup.LimitationType);
        Assert.Equal(25m, restoredGroup.LimitationValue);
        Assert.True(restoredGroup.UseNonDiscardedRaces);
        Assert.Equal("DNC", restoredGroup.OverageCodeName);
        Assert.Equal(1, restoredGroup.OverageSelectionMethod);
        Assert.Equal(new[] { "BKD", "RDG" }, restoredGroup.Codes.Select(c => c.CodeName).OrderBy(c => c));

        // The group from before the restore is gone, not left alongside the restored one.
        Assert.Equal(1, await _context.ScoreCodeGroups.CountAsync(g => g.Name == "Breakdowns", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task BackupAndRestore_WithSeasonDefaultClubSystem_RemapsDefault()
    {
        // Arrange
        var system = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Season Default System",
            DiscardPattern = "0"
        };
        _context.ScoringSystems.Add(system);
        var season = await _context.Seasons.FirstAsync(s => s.ClubId == _clubId, TestContext.Current.CancellationToken);
        season.DefaultScoringSystemId = system.Id;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var seasonName = season.Name;

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(system.Id, backup.Seasons.Single(s => s.Name == seasonName).DefaultScoringSystemId);
        var restoredSystem = await _context.ScoringSystems
            .SingleAsync(s => s.ClubId == _clubId && s.Name == "Season Default System", TestContext.Current.CancellationToken);
        var restoredSeason = await _context.Seasons
            .SingleAsync(s => s.ClubId == _clubId && s.Name == seasonName, TestContext.Current.CancellationToken);
        Assert.Equal(restoredSystem.Id, restoredSeason.DefaultScoringSystemId);
    }

    [Fact]
    public async Task BackupAndRestore_WithSeasonDefaultSiteWideSystem_KeepsDefault()
    {
        // Arrange
        var siteWideSystem = new Db.ScoringSystem
        {
            Id = Guid.NewGuid(),
            ClubId = null,
            Name = "Site-wide Season Default",
            DiscardPattern = "0"
        };
        _context.ScoringSystems.Add(siteWideSystem);
        var season = await _context.Seasons.FirstAsync(s => s.ClubId == _clubId, TestContext.Current.CancellationToken);
        season.DefaultScoringSystemId = siteWideSystem.Id;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var seasonName = season.Name;

        // Act
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredSeason = await _context.Seasons
            .SingleAsync(s => s.ClubId == _clubId && s.Name == seasonName, TestContext.Current.CancellationToken);
        Assert.Equal(siteWideSystem.Id, restoredSeason.DefaultScoringSystemId);
    }

    [Fact]
    public async Task RestoreBackupAsync_SeasonDefaultNotFound_LeavesDefaultEmpty()
    {
        // Arrange
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        var seasonName = backup.Seasons[0].Name;
        backup.Seasons[0].DefaultScoringSystemId = Guid.NewGuid();

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredSeason = await _context.Seasons
            .SingleAsync(s => s.ClubId == _clubId && s.Name == seasonName, TestContext.Current.CancellationToken);
        Assert.Null(restoredSeason.DefaultScoringSystemId);
    }

    [Fact]
    public async Task RestoreBackupAsync_RestoresHandicapSystemsAndReferences()
    {
        // Arrange
        var sourceClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        sourceClub.EnableHandicapScoring = true;

        var siteWideParent = await _context.HandicapSystems
            .FirstOrDefaultAsync(h => h.ClubId == null && h.SystemType == Db.HandicapSystemType.PhrfToT, TestContext.Current.CancellationToken);

        if (siteWideParent == null)
        {
            siteWideParent = new Db.HandicapSystem
            {
                Id = Guid.NewGuid(),
                ClubId = null,
                Name = "Site PHRF ToT",
                SystemType = Db.HandicapSystemType.PhrfToT,
                Description = "Site-wide fallback"
            };
            _context.HandicapSystems.Add(siteWideParent);
        }

        var clubHandicapParent = new Db.HandicapSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Club Parent",
            SystemType = Db.HandicapSystemType.PhrfToT,
            ParentSystemId = siteWideParent.Id
        };
        _context.HandicapSystems.Add(clubHandicapParent);

        var clubHandicapChild = new Db.HandicapSystem
        {
            Id = Guid.NewGuid(),
            ClubId = _clubId,
            Name = "Club Child",
            SystemType = Db.HandicapSystemType.PhrfToT,
            ParentSystemId = clubHandicapParent.Id
        };
        _context.HandicapSystems.Add(clubHandicapChild);

        sourceClub.DefaultHandicapSystemId = clubHandicapChild.Id;

        var fleet = await _context.Fleets.FirstAsync(f => f.ClubId == _clubId, TestContext.Current.CancellationToken);
        fleet.DefaultHandicapSystemId = clubHandicapChild.Id;

        var series = await _context.Series.FirstAsync(s => s.ClubId == _clubId, TestContext.Current.CancellationToken);
        series.HandicapSystemId = clubHandicapChild.Id;

        var competitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        _context.CompetitorHandicaps.Add(new Db.CompetitorHandicap
        {
            Id = Guid.NewGuid(),
            CompetitorId = competitor.Id,
            HandicapSystemId = clubHandicapChild.Id,
            Value = 123.45m,
            Notes = "Round-trip"
        });

        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);

        // Force fallback path for child's parent resolution by removing restored parent from payload.
        backup.HandicapSystems = backup.HandicapSystems
            .Where(h => h.Name != "Club Parent")
            .ToList();

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var restoredClub = await _context.Clubs.FirstAsync(c => c.Id == _clubId, TestContext.Current.CancellationToken);
        Assert.True(restoredClub.EnableHandicapScoring);
        Assert.True(restoredClub.DefaultHandicapSystemId.HasValue);

        var restoredChild = await _context.HandicapSystems
            .FirstAsync(h => h.ClubId == _clubId && h.Name == "Club Child", TestContext.Current.CancellationToken);
        Assert.True(restoredChild.ParentSystemId.HasValue);

        var restoredParent = await _context.HandicapSystems
            .FirstOrDefaultAsync(h => h.Id == restoredChild.ParentSystemId.Value, TestContext.Current.CancellationToken);
        Assert.NotNull(restoredParent);
        Assert.Equal(Db.HandicapSystemType.PhrfToT, restoredParent.SystemType);

        var restoredFleet = await _context.Fleets.FirstAsync(f => f.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal(restoredChild.Id, restoredFleet.DefaultHandicapSystemId);

        var restoredSeries = await _context.Series.FirstAsync(s => s.ClubId == _clubId, TestContext.Current.CancellationToken);
        Assert.Equal(restoredChild.Id, restoredSeries.HandicapSystemId);

        var restoredCompetitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        var restoredCompetitorHandicap = await _context.CompetitorHandicaps
            .FirstOrDefaultAsync(ch => ch.CompetitorId == restoredCompetitor.Id, TestContext.Current.CancellationToken);
        Assert.NotNull(restoredCompetitorHandicap);
        Assert.Equal(restoredChild.Id, restoredCompetitorHandicap.HandicapSystemId);
        Assert.Equal(123.45m, restoredCompetitorHandicap.Value);
    }

    [Fact]
    public async Task RestoreBackupAsync_OlderBackupWithoutHandicapData_DoesNotThrow()
    {
        // Arrange
        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        backup.HandicapSystems = null;
        backup.CompetitorHandicaps = null;
        backup.DefaultHandicapSystemName = null;

        // Act
        var result = await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task BackupAndRestore_WithFleetBoatClassRelationships_PreservesAssociations()
    {
        // Arrange
        var fleet = await _context.Fleets
            .Include(f => f.FleetBoatClasses)
            .FirstOrDefaultAsync(f => f.ClubId == _clubId, TestContext.Current.CancellationToken);

        if (fleet != null && fleet.FleetBoatClasses?.Any() == true)
        {
            var originalAssociationCount = fleet.FleetBoatClasses.Count;

            // Act
            var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
            await _service.RestoreBackupAsync(_clubId, backup, preserveClubName: true, cancellationToken: TestContext.Current.CancellationToken);

            // Assert
            var restoredFleet = await _context.Fleets
                .Include(f => f.FleetBoatClasses)
                .FirstOrDefaultAsync(f => f.ClubId == _clubId && f.Name == fleet.Name, TestContext.Current.CancellationToken);

            Assert.NotNull(restoredFleet);
            Assert.Equal(originalAssociationCount, restoredFleet.FleetBoatClasses.Count);
        }
    }

    #endregion

    #region Field Coverage Tests

    [Theory]
    [InlineData(typeof(Db.Club), typeof(ClubBackupData))]
    [InlineData(typeof(Db.Competitor), typeof(CompetitorBackup))]
    [InlineData(typeof(Db.Fleet), typeof(FleetBackup))]
    [InlineData(typeof(Db.BoatClass), typeof(BoatClassBackup))]
    [InlineData(typeof(Db.Season), typeof(SeasonBackup))]
    [InlineData(typeof(Db.ScoringSystem), typeof(ScoringSystemBackup))]
    [InlineData(typeof(Db.HandicapSystem), typeof(HandicapSystemBackup))]
    [InlineData(typeof(Db.CompetitorHandicap), typeof(CompetitorHandicapBackup))]
    [InlineData(typeof(Db.ScoreCode), typeof(ScoreCodeBackup))]
    [InlineData(typeof(Db.Series), typeof(SeriesBackup))]
    [InlineData(typeof(Db.Race), typeof(RaceBackup))]
    [InlineData(typeof(Db.Score), typeof(ScoreBackup))]
    [InlineData(typeof(Db.ChangeType), typeof(ChangeTypeBackup))]
    [InlineData(typeof(Db.CompetitorChange), typeof(CompetitorChangeBackup))]
    [InlineData(typeof(Db.Weather), typeof(WeatherBackup))]
    [InlineData(typeof(Db.WeatherSettings), typeof(WeatherSettingsBackup))]
    [InlineData(typeof(Db.Regatta), typeof(RegattaBackup))]
    [InlineData(typeof(Db.Announcement), typeof(AnnouncementBackup))]
    [InlineData(typeof(Db.Document), typeof(DocumentBackup))]
    [InlineData(typeof(Db.ClubSequence), typeof(ClubSequenceBackup))]
    [InlineData(typeof(Db.CompetitorForwarder), typeof(CompetitorForwarderBackup))]
    [InlineData(typeof(Db.RegattaForwarder), typeof(RegattaForwarderBackup))]
    [InlineData(typeof(Db.SeriesForwarder), typeof(SeriesForwarderBackup))]
    [InlineData(typeof(Db.File), typeof(FileBackup))]
    [InlineData(typeof(Db.SeriesChartResults), typeof(SeriesChartResultsBackup))]
    [InlineData(typeof(Db.HistoricalResults), typeof(HistoricalResultsBackup))]
    public void BackupEntity_HasAllDatabaseEntityFields(Type dbType, Type backupType)
    {
        // Arrange
        var dbProps = GetSimpleProperties(dbType);
        var backupProps = GetSimpleProperties(backupType);
        
        // Act
        var missingFields = dbProps.Except(backupProps).ToList();
        
        // Assert
        Assert.Empty(missingFields
            .Select(f => $"{dbType.Name}.{f} is missing from {backupType.Name}")
            .ToList());
    }

    [Fact]
    public void AllBackupEntities_MatchDatabaseEntities_FieldCoverage()
    {
        // Arrange
        var entityPairs = new[]
        {
            (typeof(Db.Competitor), typeof(CompetitorBackup), new[] { "ClubId", "BoatClass", "CompetitorFleets", "Scores", "ChangeHistory" }),
            (typeof(Db.Fleet), typeof(FleetBackup), new[] { "ClubId", "FleetBoatClasses", "CompetitorFleets", "IsHidden" }),
            (typeof(Db.BoatClass), typeof(BoatClassBackup), new[] { "ClubId" }),
            (typeof(Db.Season), typeof(SeasonBackup), new[] { "ClubId" }),
            (typeof(Db.ScoringSystem), typeof(ScoringSystemBackup), new[] { "ClubId" }),
            (typeof(Db.HandicapSystem), typeof(HandicapSystemBackup), new[] { "ClubId", "ParentSystem" }),
            (typeof(Db.CompetitorHandicap), typeof(CompetitorHandicapBackup), new[] { "Competitor", "HandicapSystem" }),
            (typeof(Db.ScoreCode), typeof(ScoreCodeBackup), new[] { "ScoringSystemId" }),
            (typeof(Db.ScoreCodeGroup), typeof(ScoreCodeGroupBackup), new[] { "ScoringSystemId", "ScoringSystem" }),
            (typeof(Db.Series), typeof(SeriesBackup), new[] { "ClubId", "RaceSeries", "ChildLinks", "ParentLinks", "Season", "ScoringSystem" }),
            (typeof(Db.Race), typeof(RaceBackup), new[] { "ClubId", "Fleet", "Scores", "SeriesRaces", "Weather" }),
            (typeof(Db.Score), typeof(ScoreBackup), new[] { "Competitor", "Race" }),
            (typeof(Db.ChangeType), typeof(ChangeTypeBackup), new string[0]),
            (typeof(Db.CompetitorChange), typeof(CompetitorChangeBackup), new string[0]),
            (typeof(Db.Weather), typeof(WeatherBackup), new string[0]),
            (typeof(Db.WeatherSettings), typeof(WeatherSettingsBackup), new string[0]),
            (typeof(Db.Regatta), typeof(RegattaBackup), new[] { "ClubId", "RegattaSeries", "RegattaFleet", "Season", "ScoringSystem" }),
            (typeof(Db.Announcement), typeof(AnnouncementBackup), new[] { "ClubId", "PreviousVersion", "IsDeleted" }),
            (typeof(Db.Document), typeof(DocumentBackup), new[] { "ClubId", "PreviousVersion" }),
            (typeof(Db.ClubSequence), typeof(ClubSequenceBackup), new[] { "ClubId", "Club" }),
            (typeof(Db.CompetitorForwarder), typeof(CompetitorForwarderBackup), new[] { "NewCompetitor" }),
            (typeof(Db.RegattaForwarder), typeof(RegattaForwarderBackup), new[] { "NewRegatta", "NewRegattaId" }),
            (typeof(Db.SeriesForwarder), typeof(SeriesForwarderBackup), new[] { "NewSeries", "NewSeriesId" }),
            (typeof(Db.File), typeof(FileBackup), new string[0]),
            (typeof(Db.SeriesChartResults), typeof(SeriesChartResultsBackup), new[] { "Series" }),
            (typeof(Db.HistoricalResults), typeof(HistoricalResultsBackup), new[] { "Series" }),
        };
        
        var results = new List<string>();
        
        // Act
        foreach (var (dbType, backupType, excludedFields) in entityPairs)
        {
            var coverage = AnalyzeFieldCoverage(dbType, backupType, excludedFields);
            if (!coverage.IsComplete)
            {
                results.Add($"{dbType.Name}: Missing {string.Join(", ", coverage.MissingFields)}");
            }
        }
        
        // Assert
        Assert.Empty(results);
    }

    #endregion

    #region Helper Methods

    private IEnumerable<string> GetSimpleProperties(Type type)
    {
        return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => IsSimpleType(p.PropertyType))
            .Where(p => !ShouldExcludeProperty(p.Name, type))
            .Select(p => p.Name);
    }

    private bool ShouldExcludeProperty(string propertyName, Type type)
    {
        // Properties that are handled differently in backup entities
        var commonExclusions = new[] 
        { 
            "ClubId",           // Added during restore
            "ScoringSystemId",  // For ScoreCode - it's a foreign key
            "HandicapSystemId", // For competitor handicaps - it's a foreign key
        };

        // Navigation properties
        var navigationExclusions = new[]
        {
            "Club", "BoatClass", "Fleet", "Season", "ScoringSystem", "Competitor", "Race", "Series", "Regatta",
            "FleetBoatClasses", "CompetitorFleets", "Scores", "RaceSeries", "SeriesRaces", "ChildLinks", "ParentLinks",
            "RegattaSeries", "RegattaFleet", "Weather", "NewCompetitor", "NewRegatta", "NewSeries", "ChangeHistory",
            "ParentSystem", "DefaultForClubs", "DefaultForFleets", "DefaultForSeries", "CompetitorHandicaps"
        };

        // Backup-specific exclusions
        var backupSpecificExclusions = new[]
        {
            "IsHidden",         // Fleet: not in model but in database
            "IsDeleted",        // Announcement: filtered during backup
            "PreviousVersion",  // Announcement/Document: version chains not preserved
            "NewRegattaId",     // RegattaForwarder: uses RegattaId in backup
            "NewSeriesId",      // SeriesForwarder: uses SeriesId in backup
            "DefaultHandicapSystemId", // Fleet/Club: restored via name-based backup references
            "CourseDistance",   // Race: not currently included in backup payload
            "IsRestrictedToClubs" // ScoringSystem: only used on shared systems, which aren't backed up
        };

        return commonExclusions.Contains(propertyName) 
            || navigationExclusions.Contains(propertyName)
            || backupSpecificExclusions.Contains(propertyName);
    }

    private bool IsSimpleType(Type type)
    {
        var actualType = Nullable.GetUnderlyingType(type) ?? type;
        return actualType.IsPrimitive 
            || actualType.IsEnum 
            || actualType == typeof(string)
            || actualType == typeof(Guid)
            || actualType == typeof(DateTime)
            || actualType == typeof(DateOnly)
            || actualType == typeof(TimeSpan)
            || actualType == typeof(decimal)
            || actualType == typeof(byte[]);
    }

    private (bool IsComplete, List<string> MissingFields) AnalyzeFieldCoverage(
        Type dbType, 
        Type backupType, 
        string[] additionalExclusions)
    {
        var dbProps = dbType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => IsSimpleType(p.PropertyType))
            .Where(p => !ShouldExcludeProperty(p.Name, dbType))
            .Where(p => !additionalExclusions.Contains(p.Name))
            .Select(p => p.Name)
            .ToList();

        var backupProps = backupType.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .ToList();

        var missingFields = dbProps.Except(backupProps).ToList();

        return (missingFields.Count == 0, missingFields);
    }

    #endregion
    [Fact]
    public async Task RestoreBackupAsync_HeatEntries_RestoredWithTheirRaceAndCompetitor()
    {
        // Arrange
        var race = await _context.Races.FirstAsync(r => r.ClubId == _clubId, TestContext.Current.CancellationToken);
        var competitor = await _context.Competitors.FirstAsync(c => c.ClubId == _clubId, TestContext.Current.CancellationToken);
        _context.RaceEntries.Add(new Db.RaceEntry
        {
            Id = Guid.NewGuid(),
            RaceId = race.Id,
            CompetitorId = competitor.Id,
            Order = 3,
            Reason = SailScores.Api.Enumerations.RaceEntryReason.Returned
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var backup = await _service.CreateBackupAsync(_clubId, "testuser", TestContext.Current.CancellationToken);
        var backedUp = Assert.Single(backup.Races.Single(r => r.Id == race.Id).Entries);
        Assert.Equal(competitor.Id, backedUp.CompetitorId);

        // Act
        await _service.RestoreBackupAsync(_clubId, backup, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var entry = await _context.RaceEntries.SingleAsync(TestContext.Current.CancellationToken);
        Assert.NotEqual(race.Id, entry.RaceId);
        Assert.NotEqual(competitor.Id, entry.CompetitorId);
        Assert.Equal(3, entry.Order);
        Assert.Equal(SailScores.Api.Enumerations.RaceEntryReason.Returned, entry.Reason);
        var restoredRace = await _context.Races.SingleAsync(r => r.Id == entry.RaceId, TestContext.Current.CancellationToken);
        Assert.Equal(_clubId, restoredRace.ClubId);
    }
}
