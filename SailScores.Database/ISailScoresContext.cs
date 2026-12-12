using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using SailScores.Database.Entities;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SailScores.Database
{
    public interface ISailScoresContext : IDisposable
    {
        /// <summary>
        /// Provides access to database-level operations including transactions and command timeouts.
        /// </summary>
        DatabaseFacade Database { get; }

        DbSet<Club> Clubs { get; set; }

        DbSet<BoatClass> BoatClasses { get; set; }
        DbSet<Fleet> Fleets { get; set; }
        DbSet<Competitor> Competitors { get; set; }
        DbSet<Season> Seasons { get; set; }
        DbSet<Series> Series { get; set; }
        DbSet<Race> Races { get; set; }
        DbSet<RaceSet> RaceSets { get; set; }
        DbSet<RaceEntry> RaceEntries { get; set; }
        DbSet<Team> Teams { get; set; }
        DbSet<TeamMember> TeamMembers { get; set; }
        DbSet<RaceTeam> RaceTeams { get; set; }
        DbSet<TeamStage> TeamStages { get; set; }
        DbSet<TeamPenalty> TeamPenalties { get; set; }
        DbSet<Score> Scores { get; set; }

        DbSet<Regatta> Regattas { get; set; }
        DbSet<Announcement> Announcements { get; set; }

        DbSet<ScoreCode> ScoreCodes { get; set; }

        DbSet<UserClubPermission> UserPermissions { get; set; }

        DbSet<File> Files { get; set; }

        DbSet<Document> Documents { get; set; }
        DbSet<ScoringSystem> ScoringSystems { get; set; }

        DbSet<ScoreCodeGroup> ScoreCodeGroups { get; set; }

        DbSet<ScoringSystemClubAccess> ScoringSystemClubAccess { get; set; }

        DbSet<ScoreCodeGroupCode> ScoreCodeGroupCodes { get; set; }

        DbSet<Weather> Weather { get; set; }

        DbSet<HistoricalResults> HistoricalResults { get; set; }
        DbSet<SeriesChartResults> SeriesChartResults { get; set; }
        DbSet<SeriesForwarder> SeriesForwarders { get; set; }
        DbSet<RegattaForwarder> RegattaForwarders { get; set; }
        DbSet<CompetitorForwarder> CompetitorForwarders { get; set; }

        DbSet<SeriesResultsTemplate> SeriesResultsTemplates { get; set; }
        DbSet<CompetitorFieldDefinition> CompetitorFieldDefinitions { get; set; }
        DbSet<CompetitorFieldValue> CompetitorFieldValues { get; set; }
        DbSet<SeriesResultsTemplateCustomField> SeriesResultsTemplateCustomFields { get; set; }
        DbSet<SeriesResultsTemplateScoreCode> SeriesResultsTemplateScoreCodes { get; set; }

        DbSet<ClubRequest> ClubRequests { get; set; }
        DbSet<ClubSequence> ClubSequences { get; set; }

        DbSet<SystemAlert> SystemAlerts { get; set; }

        DbSet<Supporter> Supporters { get; set; }

        DbSet<ChangeType> ChangeTypes { get; set; }
        DbSet<CompetitorChange> CompetitorChanges { get; set; }

        DbSet<HandicapSystem> HandicapSystems { get; set; }
        DbSet<CompetitorHandicap> CompetitorHandicaps { get; set; }
        DbSet<ClassHandicap> ClassHandicaps { get; set; }

        // Junction tables for backup/restore operations
        DbSet<SeriesRace> SeriesRaces { get; set; }
        DbSet<CompetitorFleet> CompetitorFleets { get; set; }
        DbSet<FleetBoatClass> FleetBoatClasses { get; set; }
        DbSet<RegattaSeries> RegattaSeries { get; set; }
        DbSet<RegattaFleet> RegattaFleets { get; set; }
        DbSet<SeriesToSeriesLink> SeriesToSeriesLinks { get; set; }

        Task<IList<CompetitorStatsSummary>> GetCompetitorStatsSummaryAsync(Guid clubId, Guid competitorId);
        Task<IList<CompetitorHandicapStatsSummary>> GetCompetitorHandicapStatsSummaryAsync(
            Guid clubId,
            Guid competitorId,
            Guid handicapSystemId,
            int systemType);

        Task<IList<CompetitorRankStats>> GetCompetitorRankCountsAsync(string clubInitials, string sailNumber);
        Task<IList<CompetitorRankStats>> GetCompetitorRankCountsAsync(
            Guid competitorId,
            string seasonUrlName);
        Task<IList<CompetitorRankStats>> GetCompetitorHandicapRankCountsAsync(
            Guid competitorId,
            string seasonUrlName);

        int SaveChanges();
        Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
        Task<IList<ClubSeasonStats>> GetClubStats(
            string clubInitials,
            DateTime? startDate = null,
            DateTime? endDate = null);
        Task<IList<SeriesParticipationStats>> GetSeriesParticipationStats(
            string clubInitials,
            DateTime? startDate = null,
            DateTime? endDate = null);
        Task<IList<SiteStats>> GetSiteStats();
        Task<IList<DeletableInfo>> GetDeletableInfoForCompetitorsAsync(Guid clubId);
        Task<IList<CompetitorActiveDates>> GetCompetitorActiveDates(Guid clubId);
        Task<IList<AllCompHistogramFields>> GetAllCompHistogramFields(
            Guid clubId,
            DateTime? startDate,
            DateTime? endDate);
        Task<IList<AllCompHistogramStats>> GetAllCompHistogramStats(
            Guid clubId,
            DateTime? startDate,
            DateTime? endDate);
    }
}
