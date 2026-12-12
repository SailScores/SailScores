using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SailScores.Core.Model.BackupEntities;
using SailScores.Test.Unit.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;
using Db = SailScores.Database.Entities;

namespace SailScores.Test.Unit.Core.Services;

// What a club backup covers, checked against the EF model rather than a hand-kept list, so a new
// table or column fails here until someone decides how backup and restore handle it. Restore
// deletes a club's data before restoring the backup, so a club table that isn't backed up is
// lost on restore (or blocks it, when its foreign key restricts deletes).
public class BackupCoverageTests
{
    private enum Coverage
    {
        // Has its own backup type (BackedUpAs).
        BackedUp,

        // A link or child row restored with the backup of the entity it belongs to.
        WithItsParent,

        // Sitewide, or the site's record of the club, not the club's data: restore leaves it.
        NotClubData,

        // Club data that backup doesn't cover yet. Restoring a club with any loses it.
        NotBackedUpYet
    }

    private static readonly Dictionary<Type, Coverage> Decisions = new()
    {
        [typeof(Db.Announcement)] = Coverage.BackedUp,
        [typeof(Db.BoatClass)] = Coverage.BackedUp,
        [typeof(Db.ChangeType)] = Coverage.BackedUp, // sitewide; restore maps onto the existing types
        [typeof(Db.Club)] = Coverage.BackedUp,
        [typeof(Db.ClubSequence)] = Coverage.BackedUp,
        [typeof(Db.Competitor)] = Coverage.BackedUp,
        [typeof(Db.CompetitorChange)] = Coverage.BackedUp,
        [typeof(Db.CompetitorForwarder)] = Coverage.BackedUp,
        [typeof(Db.CompetitorHandicap)] = Coverage.BackedUp,
        [typeof(Db.Document)] = Coverage.BackedUp,
        [typeof(Db.File)] = Coverage.BackedUp,
        [typeof(Db.Fleet)] = Coverage.BackedUp,
        [typeof(Db.HandicapSystem)] = Coverage.BackedUp,
        [typeof(Db.HistoricalResults)] = Coverage.BackedUp,
        [typeof(Db.Race)] = Coverage.BackedUp,
        [typeof(Db.Regatta)] = Coverage.BackedUp,
        [typeof(Db.RegattaForwarder)] = Coverage.BackedUp,
        [typeof(Db.Score)] = Coverage.BackedUp,
        [typeof(Db.ScoreCode)] = Coverage.BackedUp,
        [typeof(Db.ScoreCodeGroup)] = Coverage.BackedUp,
        [typeof(Db.ScoringSystem)] = Coverage.BackedUp,
        [typeof(Db.Season)] = Coverage.BackedUp,
        [typeof(Db.Series)] = Coverage.BackedUp,
        [typeof(Db.SeriesChartResults)] = Coverage.BackedUp,
        [typeof(Db.SeriesForwarder)] = Coverage.BackedUp,
        [typeof(Db.Weather)] = Coverage.BackedUp,
        [typeof(Db.WeatherSettings)] = Coverage.BackedUp,

        [typeof(Db.CompetitorFleet)] = Coverage.WithItsParent,   // CompetitorBackup.FleetIds
        [typeof(Db.FleetBoatClass)] = Coverage.WithItsParent,    // FleetBackup.BoatClassIds
        [typeof(Db.RegattaFleet)] = Coverage.WithItsParent,      // RegattaBackup.FleetIds
        [typeof(Db.RegattaSeries)] = Coverage.WithItsParent,     // RegattaBackup.SeriesIds
        [typeof(Db.ScoreCodeGroupCode)] = Coverage.WithItsParent, // ScoreCodeGroupBackup
        [typeof(Db.SeriesRace)] = Coverage.WithItsParent,        // RaceBackup.SeriesIds
        [typeof(Db.SeriesToSeriesLink)] = Coverage.WithItsParent, // SeriesBackup

        [typeof(Db.ClubRequest)] = Coverage.NotClubData,
        [typeof(Db.ScoringSystemClubAccess)] = Coverage.NotClubData, // granted by site admins
        [typeof(Db.Supporter)] = Coverage.NotClubData,
        [typeof(Db.SystemAlert)] = Coverage.NotClubData,
        [typeof(Db.UserClubPermission)] = Coverage.NotClubData,  // who can edit the club

        [typeof(Db.ClassHandicap)] = Coverage.BackedUp,
        [typeof(Db.CompetitorFieldDefinition)] = Coverage.BackedUp,
        [typeof(Db.CompetitorFieldValue)] = Coverage.BackedUp,
        [typeof(Db.SeriesResultsTemplate)] = Coverage.BackedUp,
        [typeof(Db.SeriesResultsTemplateCustomField)] = Coverage.WithItsParent, // SeriesResultsTemplateBackup
        [typeof(Db.SeriesResultsTemplateScoreCode)] = Coverage.WithItsParent,   // SeriesResultsTemplateBackup
        [typeof(Db.RaceSet)] = Coverage.BackedUp,
        [typeof(Db.RaceEntry)] = Coverage.BackedUp, // RaceBackup.Entries
        [typeof(Db.Team)] = Coverage.BackedUp,
        [typeof(Db.TeamMember)] = Coverage.WithItsParent, // TeamBackup.MemberCompetitorIds
        [typeof(Db.RaceTeam)] = Coverage.BackedUp, // RaceBackup.Teams
        [typeof(Db.TeamStage)] = Coverage.BackedUp,
        [typeof(Db.TeamPenalty)] = Coverage.BackedUp, // TeamBackup.Penalties
    };

    // Each backed-up entity's backup type, and the columns it leaves out on purpose.
    private static readonly Dictionary<Type, (Type Backup, string[] LeftOut)> BackedUpAs = new()
    {
        // PreviousVersion: only the current version is backed up.
        [typeof(Db.Announcement)] = (typeof(AnnouncementBackup), ["ClubId", "PreviousVersion", "IsDeleted"]),
        [typeof(Db.BoatClass)] = (typeof(BoatClassBackup), ["ClubId"]),
        [typeof(Db.ChangeType)] = (typeof(ChangeTypeBackup), []),
        [typeof(Db.Club)] = (typeof(ClubBackupData), []),
        [typeof(Db.ClubSequence)] = (typeof(ClubSequenceBackup), ["ClubId"]),
        [typeof(Db.Competitor)] = (typeof(CompetitorBackup), ["ClubId"]),
        [typeof(Db.CompetitorChange)] = (typeof(CompetitorChangeBackup), []),
        [typeof(Db.CompetitorForwarder)] = (typeof(CompetitorForwarderBackup), []),
        [typeof(Db.CompetitorHandicap)] = (typeof(CompetitorHandicapBackup), []),
        [typeof(Db.Document)] = (typeof(DocumentBackup), ["ClubId", "PreviousVersion"]),
        [typeof(Db.File)] = (typeof(FileBackup), []),
        // DefaultHandicapSystemId: backed up by name (DefaultHandicapSystemName).
        [typeof(Db.Fleet)] = (typeof(FleetBackup), ["ClubId", "DefaultHandicapSystemId"]),
        [typeof(Db.HandicapSystem)] = (typeof(HandicapSystemBackup), ["ClubId"]),
        [typeof(Db.HistoricalResults)] = (typeof(HistoricalResultsBackup), []),
        [typeof(Db.Race)] = (typeof(RaceBackup), ["ClubId"]),
        [typeof(Db.Regatta)] = (typeof(RegattaBackup), ["ClubId"]),
        [typeof(Db.RegattaForwarder)] = (typeof(RegattaForwarderBackup), ["NewRegattaId"]), // as RegattaId
        [typeof(Db.Score)] = (typeof(ScoreBackup), []),
        [typeof(Db.ScoreCode)] = (typeof(ScoreCodeBackup), ["ScoringSystemId"]),
        [typeof(Db.ScoreCodeGroup)] = (typeof(ScoreCodeGroupBackup), ["ScoringSystemId"]),
        // IsRestrictedToClubs: only shared (sitewide) systems are restricted.
        [typeof(Db.ScoringSystem)] = (typeof(ScoringSystemBackup), ["ClubId", "IsRestrictedToClubs"]),
        [typeof(Db.Season)] = (typeof(SeasonBackup), ["ClubId"]),
        [typeof(Db.Series)] = (typeof(SeriesBackup), ["ClubId"]),
        [typeof(Db.SeriesChartResults)] = (typeof(SeriesChartResultsBackup), []),
        [typeof(Db.SeriesForwarder)] = (typeof(SeriesForwarderBackup), ["NewSeriesId"]), // as SeriesId
        [typeof(Db.Weather)] = (typeof(WeatherBackup), []),
        [typeof(Db.WeatherSettings)] = (typeof(WeatherSettingsBackup), []),
        [typeof(Db.ClassHandicap)] = (typeof(ClassHandicapBackup), []),
        [typeof(Db.CompetitorFieldDefinition)] = (typeof(CompetitorFieldDefinitionBackup), ["ClubId"]),
        [typeof(Db.CompetitorFieldValue)] = (typeof(CompetitorFieldValueBackup), []),
        [typeof(Db.SeriesResultsTemplate)] = (typeof(SeriesResultsTemplateBackup), ["ClubId"]),
        [typeof(Db.RaceSet)] = (typeof(RaceSetBackup), ["ClubId"]),
        // Id: a new one on restore; RaceId: from the RaceBackup it's in.
        [typeof(Db.RaceEntry)] = (typeof(RaceEntryBackup), ["Id", "RaceId"]),
        [typeof(Db.Team)] = (typeof(TeamBackup), ["ClubId"]),
        // Id: a new one on restore; RaceId: from the RaceBackup it's in.
        [typeof(Db.RaceTeam)] = (typeof(RaceTeamBackup), ["Id", "RaceId"]),
        [typeof(Db.TeamStage)] = (typeof(TeamStageBackup), []),
        [typeof(Db.TeamPenalty)] = (typeof(TeamPenaltyBackup), ["Id", "TeamId"]),
    };

    private static IReadOnlyList<IEntityType> ModelTables() =>
        ((DbContext)InMemoryContextBuilder.GetContext()).Model.GetEntityTypes()
            .Where(e => e.FindPrimaryKey() != null && !e.IsOwned())
            .ToList();

    [Fact]
    public void EveryTableInTheModel_HasABackupDecision()
    {
        var undecided = ModelTables()
            .Select(e => e.ClrType)
            .Where(t => !Decisions.ContainsKey(t))
            .Select(t => t.Name)
            .ToList();

        Assert.True(undecided.Count == 0,
            "Decide how club backup and restore handle these tables, and add them to Decisions: "
            + String.Join(", ", undecided));
    }

    [Fact]
    public void Decisions_OnlyTablesInTheModel()
    {
        var tables = ModelTables().Select(e => e.ClrType).ToHashSet();

        Assert.Empty(Decisions.Keys.Where(t => !tables.Contains(t)).Select(t => t.Name));
    }

    [Fact]
    public void BackedUpTables_HaveABackupType()
    {
        var backedUp = Decisions.Where(d => d.Value == Coverage.BackedUp).Select(d => d.Key).ToHashSet();

        Assert.Equal(
            backedUp.Select(t => t.Name).OrderBy(n => n),
            BackedUpAs.Keys.Select(t => t.Name).OrderBy(n => n));
    }

    // Every column of a backed-up table (from the EF model, foreign keys included, navigations
    // not) is in its backup type, unless it is left out on purpose.
    [Fact]
    public void BackedUpTables_EveryColumnInTheBackup()
    {
        var tables = ModelTables().ToDictionary(e => e.ClrType);
        var missing = new List<string>();
        foreach (var (dbType, (backupType, leftOut)) in BackedUpAs)
        {
            var backupProperties = backupType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(p => p.Name)
                .ToHashSet();
            missing.AddRange(tables[dbType].GetProperties()
                .Where(p => !p.IsShadowProperty())
                .Select(p => p.Name)
                .Where(name => !backupProperties.Contains(name) && !leftOut.Contains(name))
                .Select(name => $"{dbType.Name}.{name}"));
        }

        Assert.True(missing.Count == 0,
            "Columns missing from their backup type (add them, or to LeftOut with a reason): "
            + String.Join(", ", missing));
    }
}
