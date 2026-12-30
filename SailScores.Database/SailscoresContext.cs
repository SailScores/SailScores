using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SailScores.Api.Enumerations;
using SailScores.Database.Entities;
using File = SailScores.Database.Entities.File;

namespace SailScores.Database;

public class SailScoresContext : DbContext, ISailScoresContext
{
    private const string ClubIdParameterName = "ClubId";
    private readonly Assembly _executingAssembly;

    public DbSet<Club> Clubs { get; set; }
    public DbSet<ClubSequence> ClubSequences { get; set; }
    public DbSet<Fleet> Fleets { get; set; }
    public DbSet<BoatClass> BoatClasses { get; set; }
    public DbSet<Competitor> Competitors { get; set; }
    public DbSet<Season> Seasons { get; set; }
    public DbSet<Series> Series { get; set; }
    public DbSet<Race> Races { get; set; }
    public DbSet<RaceSet> RaceSets { get; set; }
    public DbSet<RaceEntry> RaceEntries { get; set; }
    public DbSet<Team> Teams { get; set; }
    public DbSet<TeamMember> TeamMembers { get; set; }
    public DbSet<RaceTeam> RaceTeams { get; set; }
    public DbSet<TeamStage> TeamStages { get; set; }
    public DbSet<TeamPenalty> TeamPenalties { get; set; }
    public DbSet<Score> Scores { get; set; }
    public DbSet<Regatta> Regattas { get; set; }
    public DbSet<Announcement> Announcements { get; set; }

    public DbSet<ScoreCode> ScoreCodes { get; set; }

    public DbSet<ScoringSystem> ScoringSystems { get; set; }

    public DbSet<ScoreCodeGroup> ScoreCodeGroups { get; set; }

    public DbSet<ScoringSystemClubAccess> ScoringSystemClubAccess { get; set; }

    public DbSet<ScoreCodeGroupCode> ScoreCodeGroupCodes { get; set; }

    public DbSet<UserClubPermission> UserPermissions { get; set; }

    public DbSet<File> Files { get; set; }
    public DbSet<Document> Documents { get; set; }

    public DbSet<Weather> Weather { get; set; }

    public DbSet<HistoricalResults> HistoricalResults { get; set; }
    public DbSet<SeriesChartResults> SeriesChartResults { get; set; }
    public DbSet<SeriesForwarder> SeriesForwarders { get; set; }
    public DbSet<RegattaForwarder> RegattaForwarders { get; set; }
    public DbSet<CompetitorForwarder> CompetitorForwarders { get; set; }
    public DbSet<SeriesToSeriesLink> SeriesToSeriesLinks { get; set; }

    public DbSet<SeriesResultsTemplate> SeriesResultsTemplates { get; set; }
    public DbSet<CompetitorFieldDefinition> CompetitorFieldDefinitions { get; set; }
    public DbSet<CompetitorFieldValue> CompetitorFieldValues { get; set; }
    public DbSet<SeriesResultsTemplateCustomField> SeriesResultsTemplateCustomFields { get; set; }
    public DbSet<SeriesResultsTemplateScoreCode> SeriesResultsTemplateScoreCodes { get; set; }

    public DbSet<ClubRequest> ClubRequests { get; set; }

    public DbSet<SystemAlert> SystemAlerts { get; set; }
    public DbSet<Supporter> Supporters { get; set; }

    // Junction tables for relationships
    public DbSet<SeriesRace> SeriesRaces { get; set; }
    public DbSet<CompetitorFleet> CompetitorFleets { get; set; }
    public DbSet<FleetBoatClass> FleetBoatClasses { get; set; }
    public DbSet<RegattaSeries> RegattaSeries { get; set; }
    public DbSet<RegattaFleet> RegattaFleets { get; set; }

    // these sets below are not tables in the database 
    private DbSet<CompetitorStatsSummary> CompetitorStatsSummary { get; set; }
    private DbSet<CompetitorHandicapStatsSummary> CompetitorHandicapStatsSummary { get; set; }
    private DbSet<CompetitorRankStats> CompetitorRankStats { get; set; }
    private DbSet<ClubSeasonStats> ClubSeasonStats { get; set; }
    private DbSet<SeriesParticipationStats> SeriesParticipationStats { get; set; }
    private DbSet<SiteStats> SiteStats { get; set; }
    private DbSet<DeletableInfo> CompetitorDeletableInfo { get; set; }
    private DbSet<CompetitorActiveDates> CompetitorActiveDates { get; set; }

    private DbSet<AllCompHistogramFields> AllCompHistogramFields { get; set; }
    private DbSet<AllCompHistogramStats> AllCompHistogramStats { get; set; }

    public DbSet<ChangeType> ChangeTypes { get; set; }
    public DbSet<CompetitorChange> CompetitorChanges { get; set; }

    public DbSet<HandicapSystem> HandicapSystems { get; set; }
    public DbSet<CompetitorHandicap> CompetitorHandicaps { get; set; }
    public DbSet<ClassHandicap> ClassHandicaps { get; set; }

    public async Task<IList<AllCompHistogramFields>> GetAllCompHistogramFields(
        Guid clubId,
        DateTime? startDate,
        DateTime? endDate)
    {
        var query = await GetSqlQuery("AllCompHistogramFields");
        var clubParam = new SqlParameter(ClubIdParameterName, clubId);
        var startDateParam = new SqlParameter("StartDate", startDate ?? (object)DBNull.Value);
        var endDateParam = new SqlParameter("EndDate", endDate ?? (object)DBNull.Value);
        var result = await this.AllCompHistogramFields
            .FromSqlRaw(query, clubParam, startDateParam, endDateParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<AllCompHistogramStats>> GetAllCompHistogramStats(
        Guid clubId,
        DateTime? startDate,
        DateTime? endDate)
    {
        var query = await GetSqlQuery("AllCompHistogram");
        var clubParam = new SqlParameter(ClubIdParameterName, clubId);
        var startDateParam = new SqlParameter("StartDate", startDate ?? (object)DBNull.Value);
        var endDateParam = new SqlParameter("EndDate", endDate ?? (object)DBNull.Value);
        var result = await this.AllCompHistogramStats
            .FromSqlRaw(query, clubParam, startDateParam, endDateParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorStatsSummary>> GetCompetitorStatsSummaryAsync(Guid clubId, Guid competitorId)
    {
        var query = "EXECUTE dbo.SS_SP_GetSeasonSummary @CompetitorId = @competitorId, @ClubId = @clubId";

        var clubParam = new SqlParameter("clubId", clubId);
        var sailParam = new SqlParameter("competitorId", competitorId);
        var result = await this.CompetitorStatsSummary
            .FromSqlRaw(query, sailParam, clubParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorHandicapStatsSummary>> GetCompetitorHandicapStatsSummaryAsync(
        Guid clubId,
        Guid competitorId,
        Guid handicapSystemId,
        int systemType)
    {
        var query = "EXECUTE dbo.SS_SP_GetSeasonSummaryHandicap" +
            " @CompetitorId = @competitorId, @ClubId = @clubId," +
            " @HandicapSystemId = @handicapSystemId, @SystemType = @systemType";

        var clubParam = new SqlParameter("clubId", clubId);
        var competitorParam = new SqlParameter("competitorId", competitorId);
        var systemParam = new SqlParameter("handicapSystemId", handicapSystemId);
        var typeParam = new SqlParameter("systemType", systemType);
        var result = await this.CompetitorHandicapStatsSummary
            .FromSqlRaw(query, competitorParam, clubParam, systemParam, typeParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorRankStats>> GetCompetitorRankCountsAsync(string clubInitials, string sailNumber)
    {
        var query = await GetSqlQuery("RankCounts");
        var clubParam = new SqlParameter("ClubInitials", clubInitials);
        var sailParam = new SqlParameter("SailNumber", sailNumber);
        var result = await this.CompetitorRankStats
            .FromSqlRaw(query, clubParam, sailParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorRankStats>> GetCompetitorRankCountsAsync(
        Guid competitorId,
        string seasonUrlName)
    {
        var query = await GetSqlQuery("RankCountsById");
        var competitorParam = new SqlParameter("CompetitorId", competitorId);
        var seasonParam = new SqlParameter("SeasonUrlName", seasonUrlName);
        var result = await this.CompetitorRankStats
            .FromSqlRaw(query, competitorParam, seasonParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorRankStats>> GetCompetitorHandicapRankCountsAsync(
        Guid competitorId,
        string seasonUrlName)
    {
        var query = await GetSqlQuery("RankCountsByIdHandicap");
        var competitorParam = new SqlParameter("CompetitorId", competitorId);
        var seasonParam = new SqlParameter("SeasonUrlName", seasonUrlName);
        var result = await this.CompetitorRankStats
            .FromSqlRaw(query, competitorParam, seasonParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<ClubSeasonStats>> GetClubStats(
        string clubInitials,
        DateTime? startDate = null,
        DateTime? endDate = null)
    {
        var query = await GetSqlQuery("ClubStats");
        var clubParam = new SqlParameter("ClubInitials", clubInitials);
        var startDateParam = new SqlParameter("StartDate", (object)startDate ?? DBNull.Value);
        var endDateParam = new SqlParameter("EndDate", (object)endDate ?? DBNull.Value);
        var result = await this.ClubSeasonStats
            .FromSqlRaw(query, clubParam, startDateParam, endDateParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<SeriesParticipationStats>> GetSeriesParticipationStats(
        string clubInitials,
        DateTime? startDate = null,
        DateTime? endDate = null)
    {
        var query = await GetSqlQuery("SeriesParticipationStats");
        var clubParam = new SqlParameter("ClubInitials", clubInitials);
        var startDateParam = new SqlParameter("StartDate", (object)startDate ?? DBNull.Value);
        var endDateParam = new SqlParameter("EndDate", (object)endDate ?? DBNull.Value);
        var result = await this.SeriesParticipationStats
            .FromSqlRaw(query, clubParam, startDateParam, endDateParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<SiteStats>> GetSiteStats()
    {
        var query = await GetSqlQuery("SiteStats");
        var result = await this.SiteStats
            .FromSqlRaw(query)
            .ToListAsync();
        return result;
    }


    public async Task<IList<DeletableInfo>> GetDeletableInfoForCompetitorsAsync(Guid clubId)
    {
        var query = await GetSqlQuery("DeletableCompetitors");
        var clubParam = new SqlParameter(ClubIdParameterName, clubId); 
        var result = await this.CompetitorDeletableInfo
            .FromSqlRaw(query, clubParam)
            .ToListAsync();
        return result;
    }

    public async Task<IList<CompetitorActiveDates>> GetCompetitorActiveDates(Guid clubId)
    {
        var query = await GetSqlQuery("CompetitorActiveDates");
        var clubParam = new SqlParameter(ClubIdParameterName, clubId);
        var result = await this.CompetitorActiveDates
            .FromSqlRaw(query, clubParam)
            .ToListAsync();
        return result;
    }


    private async Task<string> GetSqlQuery(string name)
    {
        string resourceName = $"SailScores.Database.Sql.{name}.sql";
        using (Stream stream = _executingAssembly.GetManifestResourceStream(resourceName))
        using (StreamReader reader = new StreamReader(stream))
        {
            return await reader.ReadToEndAsync();
        }
    }

    public SailScoresContext(
        DbContextOptions<SailScoresContext> options)
        : base(options)
    {
        _executingAssembly = typeof(SailScoresContext).Assembly;
    }

    protected override void
        OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var property in modelBuilder.Model.GetEntityTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => p.ClrType == typeof(decimal) || p.ClrType == typeof(decimal?)))
        {
            // EF Core 3
            property.SetColumnType("decimal(18, 2)");
        }

        modelBuilder.Entity<CompetitorFleet>()
            .ToTable("CompetitorFleet")
            .HasKey(x => new { x.CompetitorId, x.FleetId });
        modelBuilder.Entity<SeriesRace>()
            .ToTable("SeriesRace")
            .HasKey(x => new { x.SeriesId, x.RaceId });
        modelBuilder.Entity<FleetBoatClass>()
            .ToTable("FleetBoatClass")
            .HasKey(x => new { x.FleetId, x.BoatClassId });
        modelBuilder.Entity<RegattaFleet>()
            .ToTable("RegattaFleet")
            .HasKey(x => new { x.RegattaId, x.FleetId });
        modelBuilder.Entity<RegattaSeries>()
            .ToTable("RegattaSeries")
            .HasKey(x => new { x.RegattaId, x.SeriesId });
        modelBuilder.Entity<SeriesToSeriesLink>()
            .ToTable("SeriesToSeriesLink");

        modelBuilder.Entity<Club>()
            .HasOne(c => c.DefaultScoringSystem)
            .WithMany(s => s.DefaultForClubs)
            .HasForeignKey(c => c.DefaultScoringSystemId);

        modelBuilder.Entity<Club>()
            .HasMany(c => c.ClubSequences)
            .WithOne(cs => cs.Club);

        // Following lines resolve multiple deletion paths to entities.
        modelBuilder.Entity<Club>()
            .HasMany(c => c.Competitors);

        modelBuilder.Entity<Series>()
            .HasMany(s => s.RaceSeries)
            .WithOne(rs => rs.Series)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Series>()
            .HasOne(s => s.Season)
            .WithMany(s => s.Series)
            .OnDelete(DeleteBehavior.Restrict);

        // Deleting a series deletes its RaceSets. A RaceSet's races aren't deleted with it:
        // clear Race.RaceSetId first (SeriesService.Delete, RaceSetService.DeleteAsync).
        modelBuilder.Entity<RaceSet>()
            .HasOne(rs => rs.Series)
            .WithMany(s => s.RaceSets)
            .HasForeignKey(rs => rs.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Race>()
            .HasOne(r => r.RaceSet)
            .WithMany(rs => rs.Races)
            .HasForeignKey(r => r.RaceSetId)
            .OnDelete(DeleteBehavior.ClientSetNull);

        // A heat's entries go with it. A competitor with entries isn't deleted by the database:
        // CompetitorService and MergeService remove or move them first.
        modelBuilder.Entity<RaceEntry>()
            .HasOne(e => e.Race)
            .WithMany()
            .HasForeignKey(e => e.RaceId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RaceEntry>()
            .HasOne(e => e.Competitor)
            .WithMany()
            .HasForeignKey(e => e.CompetitorId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<RaceEntry>()
            .HasIndex(e => new { e.RaceId, e.CompetitorId })
            .IsUnique();

        modelBuilder.Entity<RaceEntry>()
            .Property(e => e.Reason)
            .HasConversion(
                v => v.ToString(),
                v => (RaceEntryReason)Enum.Parse(typeof(RaceEntryReason), v));

        // Team racing. A regatta's teams and their members go with it. A team in a race isn't
        // deleted by the database (two cascade paths from Clubs): RegattaService and the club
        // reset remove RaceTeams first, leaving the races as ordinary races. A competitor in a
        // team isn't deleted by the database either: CompetitorService and MergeService remove
        // or move the membership first.
        modelBuilder.Entity<Team>()
            .HasOne(t => t.Regatta)
            .WithMany(r => r.Teams)
            .HasForeignKey(t => t.RegattaId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TeamMember>()
            .HasOne(m => m.Team)
            .WithMany(t => t.Members)
            .HasForeignKey(m => m.TeamId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TeamMember>()
            .HasOne(m => m.Competitor)
            .WithMany()
            .HasForeignKey(m => m.CompetitorId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TeamMember>()
            .HasIndex(m => new { m.TeamId, m.CompetitorId })
            .IsUnique();

        modelBuilder.Entity<RaceTeam>()
            .HasOne(rt => rt.Race)
            .WithMany()
            .HasForeignKey(rt => rt.RaceId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<RaceTeam>()
            .HasOne(rt => rt.Team)
            .WithMany()
            .HasForeignKey(rt => rt.TeamId)
            .OnDelete(DeleteBehavior.Restrict);

        // One team on each side of a race.
        modelBuilder.Entity<RaceTeam>()
            .HasIndex(rt => new { rt.RaceId, rt.Side })
            .IsUnique();

        modelBuilder.Entity<RaceTeam>()
            .HasIndex(rt => new { rt.RaceId, rt.TeamId })
            .IsUnique();

        // A stage's settings and penalties go with its series. A penalty's team isn't deleted
        // by the database (two cascade paths from Clubs): TeamService, RegattaService and the
        // club reset remove the team's penalties first.
        modelBuilder.Entity<TeamStage>()
            .HasKey(s => s.SeriesId);

        modelBuilder.Entity<TeamStage>()
            .HasOne(s => s.Series)
            .WithOne()
            .HasForeignKey<TeamStage>(s => s.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TeamPenalty>()
            .HasOne(p => p.Series)
            .WithMany()
            .HasForeignKey(p => p.SeriesId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<TeamPenalty>()
            .HasOne(p => p.Team)
            .WithMany()
            .HasForeignKey(p => p.TeamId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TeamPenalty>()
            .Property(p => p.WinsDeducted)
            .HasColumnType("decimal(6, 2)");

        modelBuilder.Entity<RaceTeam>()
            .Property(rt => rt.Side)
            .HasConversion(
                v => v.ToString(),
                v => (TeamSide)Enum.Parse(typeof(TeamSide), v));

        modelBuilder.Entity<Series>()
            .Property(e => e.UpdatedDate)
            .HasConversion(v => v, v =>
                v.HasValue ?
                DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) :
                v);

        modelBuilder.Entity<SeriesToSeriesLink>()
            .HasKey(sl => new { sl.ParentSeriesId, sl.ChildSeriesId });

        modelBuilder.Entity<SeriesToSeriesLink>()
            .ToTable("SeriesToSeriesLink");

        modelBuilder.Entity<SeriesToSeriesLink>()
            .HasOne(sl => sl.ParentSeries)
            .WithMany(s => s.ChildLinks)
            .HasForeignKey(sl => sl.ParentSeriesId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<SeriesToSeriesLink>()
            .HasOne(sl => sl.ChildSeries)
            .WithMany(s => s.ParentLinks)
            .HasForeignKey(sl => sl.ChildSeriesId)
            .OnDelete(DeleteBehavior.Restrict);

        // SeriesResultsTemplate relationships
        modelBuilder.Entity<SeriesResultsTemplate>()
            .HasOne(t => t.Club)
            .WithMany(c => c.SeriesResultsTemplates)
            .HasForeignKey(t => t.ClubId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CompetitorFieldDefinition>()
            .HasOne(d => d.Club)
            .WithMany(c => c.CompetitorFieldDefinitions)
            .HasForeignKey(d => d.ClubId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CompetitorFieldValue>()
            .HasOne(v => v.Competitor)
            .WithMany(c => c.CustomFieldValues)
            .HasForeignKey(v => v.CompetitorId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CompetitorFieldValue>()
            .HasOne(v => v.FieldDefinition)
            .WithMany(d => d.Values)
            .HasForeignKey(v => v.FieldDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SeriesResultsTemplateCustomField>()
            .HasOne(f => f.SeriesResultsTemplate)
            .WithMany(t => t.CustomFields)
            .HasForeignKey(f => f.SeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SeriesResultsTemplateScoreCode>()
            .HasOne(c => c.SeriesResultsTemplate)
            .WithMany(t => t.ScoreCodes)
            .HasForeignKey(c => c.SeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<SeriesResultsTemplateScoreCode>()
            .HasIndex(c => new { c.SeriesResultsTemplateId, c.Code })
            .IsUnique();

        modelBuilder.Entity<SeriesResultsTemplateCustomField>()
            .HasOne(f => f.FieldDefinition)
            .WithMany(d => d.TemplateFields)
            .HasForeignKey(f => f.FieldDefinitionId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CompetitorFieldDefinition>()
            .HasIndex(d => new { d.ClubId, d.DisplayOrder })
            .HasDatabaseName("IX_CompetitorFieldDefinition_ClubOrder");

        modelBuilder.Entity<CompetitorFieldValue>()
            .HasIndex(v => new { v.CompetitorId, v.FieldDefinitionId })
            .HasDatabaseName("IX_CompetitorFieldValue_CompetitorField");

        modelBuilder.Entity<SeriesResultsTemplateCustomField>()
            .HasIndex(f => new { f.SeriesResultsTemplateId, f.FieldDefinitionId })
            .HasDatabaseName("IX_TemplateCustomField_TemplateField");

        modelBuilder.Entity<Series>()
            .HasOne(s => s.SeriesResultsTemplate)
            .WithMany()
            .HasForeignKey(s => s.SeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Club>()
            .HasOne<SeriesResultsTemplate>()
            .WithMany()
            .HasForeignKey(c => c.DefaultSeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Club>()
            .HasOne<SeriesResultsTemplate>()
            .WithMany()
            .HasForeignKey(c => c.DefaultRegattaSeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Club>()
            .HasOne<SeriesResultsTemplate>()
            .WithMany()
            .HasForeignKey(c => c.DefaultSummarySeriesResultsTemplateId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Regatta>()
            .Property(e => e.UpdatedDate)
            .HasConversion(v => v, v =>
                v.HasValue ?
                DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) :
                v);

        modelBuilder.Entity<Fleet>()
            .HasMany(f => f.CompetitorFleets)
            .WithOne(cf => cf.Fleet)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Fleet>()
            .HasMany(f => f.FleetBoatClasses)
            .WithOne(c => c.Fleet)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Regatta>()
            .HasMany(f => f.RegattaFleet)
            .WithOne(c => c.Regatta)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Regatta>()
            .HasMany(f => f.RegattaSeries)
            .WithOne(c => c.Regatta)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Regatta>()
            .HasOne(f => f.Season)
            .WithMany()
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Score>()
            .HasOne(s => s.Competitor)
            .WithMany(c => c.Scores)
            .OnDelete(DeleteBehavior.Restrict);

        // Named here because EF drops its foreign key index when another index covers the column.
        modelBuilder.Entity<Score>()
            .HasIndex(s => s.CompetitorId);

        // The competitor stats queries (Sql folder) read a boat's scores from this index alone.
        modelBuilder.Entity<Score>()
            .HasIndex(s => s.CompetitorId, "IX_Scores_CompetitorId_Stats")
            .IncludeProperties(s => new { s.RaceId, s.Place, s.Code, s.RaceSetPlace });

        modelBuilder.Entity<HistoricalResults>()
            .Property(b => b.Created)
            .HasDefaultValueSql("getdate()");

        modelBuilder.Entity<SeriesChartResults>()
            .Property(b => b.Created)
            .HasDefaultValueSql("getdate()");

        modelBuilder.Entity<SeriesForwarder>()
            .Property(b => b.Created)
            .HasDefaultValueSql("getdate()");
        modelBuilder.Entity<RegattaForwarder>()
            .Property(b => b.Created)
            .HasDefaultValueSql("getdate()");
        modelBuilder.Entity<CompetitorForwarder>()
            .Property(b => b.Created)
            .HasDefaultValueSql("getdate()");

        modelBuilder
            .Entity<Race>()
            .Property(e => e.State)
            .HasConversion(
                v => v.ToString(),
                v => (RaceState)Enum.Parse(typeof(RaceState), v));

        modelBuilder
            .Entity<Series>()
            .Property(e => e.TrendOption)
            .HasConversion(
                v => v.ToString(),
                v => (TrendOption)Enum.Parse(typeof(TrendOption), v));

        modelBuilder.Entity<Announcement>().HasQueryFilter(p => !p.IsDeleted);

        modelBuilder.Entity<CompetitorStatsSummary>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });
        modelBuilder.Entity<CompetitorHandicapStatsSummary>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });
        modelBuilder.Entity<CompetitorRankStats>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<ClubSeasonStats>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<SeriesParticipationStats>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<SiteStats>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<AllCompHistogramStats>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<AllCompHistogramFields>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<DeletableInfo>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<CompetitorActiveDates>(
            cs =>
            {
                cs.HasNoKey();
                cs.ToTable((string)null);
            });

        modelBuilder.Entity<Club>()
            .HasOne(c => c.DefaultHandicapSystem)
            .WithMany(h => h.DefaultForClubs)
            .HasForeignKey(c => c.DefaultHandicapSystemId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Fleet>()
            .HasOne(f => f.DefaultHandicapSystem)
            .WithMany(h => h.DefaultForFleets)
            .HasForeignKey(f => f.DefaultHandicapSystemId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Series>()
            .HasOne(s => s.HandicapSystem)
            .WithMany(h => h.DefaultForSeries)
            .HasForeignKey(s => s.HandicapSystemId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CompetitorHandicap>()
            .HasOne(ch => ch.Competitor)
            .WithMany(c => c.Handicaps)
            .HasForeignKey(ch => ch.CompetitorId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CompetitorHandicap>()
            .HasOne(ch => ch.HandicapSystem)
            .WithMany(h => h.CompetitorHandicaps)
            .HasForeignKey(ch => ch.HandicapSystemId)
            .OnDelete(DeleteBehavior.Restrict);

        // At most one row per (CompetitorId, HandicapSystemId) may have EffectiveFrom IS NULL
        modelBuilder.Entity<CompetitorHandicap>()
            .HasIndex(ch => new { ch.CompetitorId, ch.HandicapSystemId })
            .HasFilter("[EffectiveFrom] IS NULL")
            .IsUnique()
            .HasDatabaseName("IX_CompetitorHandicap_NullStart");

        // At most one row per (CompetitorId, HandicapSystemId) may have EffectiveTo IS NULL
        modelBuilder.Entity<CompetitorHandicap>()
            .HasIndex(ch => new { ch.CompetitorId, ch.HandicapSystemId })
            .HasFilter("[EffectiveTo] IS NULL")
            .IsUnique()
            .HasDatabaseName("IX_CompetitorHandicap_NullEnd");

        modelBuilder.Entity<ClassHandicap>()
            .HasOne(ch => ch.BoatClass)
            .WithMany()
            .HasForeignKey(ch => ch.BoatClassId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ClassHandicap>()
            .HasOne(ch => ch.HandicapSystem)
            .WithMany()
            .HasForeignKey(ch => ch.HandicapSystemId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<ScoreCode>()
            .Property(sc => sc.FormulaValueDecimal)
            .HasColumnType("decimal(6, 3)");

        modelBuilder.Entity<HandicapSystem>()
            .Property(h => h.PhrfTotA)
            .HasColumnType("decimal(7, 2)");

        modelBuilder.Entity<HandicapSystem>()
            .Property(h => h.PhrfTotB)
            .HasColumnType("decimal(7, 2)");

        modelBuilder.Entity<Race>()
            .Property(r => r.PhrfTotB)
            .HasColumnType("decimal(7, 2)");

        modelBuilder.Entity<CompetitorHandicap>()
            .Property(ch => ch.Value)
            .HasColumnType("decimal(18, 6)");

        modelBuilder.Entity<ClassHandicap>()
            .Property(ch => ch.Value)
            .HasColumnType("decimal(18, 6)");

        // At most one row per (BoatClassId, HandicapSystemId) may have EffectiveFrom IS NULL
        modelBuilder.Entity<ClassHandicap>()
            .HasIndex(ch => new { ch.BoatClassId, ch.HandicapSystemId })
            .HasFilter("[EffectiveFrom] IS NULL")
            .IsUnique()
            .HasDatabaseName("IX_ClassHandicap_NullStart");

        // At most one row per (BoatClassId, HandicapSystemId) may have EffectiveTo IS NULL
        modelBuilder.Entity<ClassHandicap>()
            .HasIndex(ch => new { ch.BoatClassId, ch.HandicapSystemId })
            .HasFilter("[EffectiveTo] IS NULL")
            .IsUnique()
            .HasDatabaseName("IX_ClassHandicap_NullEnd");

        modelBuilder.Entity<ScoringSystemClubAccess>()
            .ToTable("ScoringSystemClubAccess")
            .HasKey(x => new { x.ScoringSystemId, x.ClubId });

        modelBuilder.Entity<ScoringSystemClubAccess>()
            .HasOne(a => a.ScoringSystem)
            .WithMany(s => s.ClubAccess)
            .HasForeignKey(a => a.ScoringSystemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ScoringSystemClubAccess>()
            .HasOne(a => a.Club)
            .WithMany()
            .HasForeignKey(a => a.ClubId)
            .OnDelete(DeleteBehavior.Cascade);

        // ScoreCodeGroup relationships
        modelBuilder.Entity<ScoreCodeGroup>()
            .HasOne(scg => scg.ScoringSystem)
            .WithMany(ss => ss.ScoreCodeGroups)
            .HasForeignKey(scg => scg.ScoringSystemId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ScoreCodeGroupCode>()
            .HasKey(scgc => new { scgc.ScoreCodeGroupId, scgc.CodeName });

        modelBuilder.Entity<ScoreCodeGroupCode>()
            .HasOne(scgc => scgc.ScoreCodeGroup)
            .WithMany(scg => scg.Codes)
            .HasForeignKey(scgc => scgc.ScoreCodeGroupId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<HandicapSystem>().HasData(
            new HandicapSystem
            {
                Id = new Guid("a1b2c3d4-0001-0000-0000-000000000001"),
                ClubId = null,
                Name = "PHRF Time-on-Distance",
                SystemType = HandicapSystemType.PhrfToD,
                Description = "corrected = elapsed_sec - (rating × distance_nm). " +
                    "Rating is seconds-per-mile; scratch boat rating is 0."
            },
            new HandicapSystem
            {
                Id = new Guid("a1b2c3d4-0001-0000-0000-000000000002"),
                ClubId = null,
                Name = "PHRF Time-on-Time",
                SystemType = HandicapSystemType.PhrfToT,
                Description = "corrected = elapsed_sec × A / (B + rating). A and B default to 600. " +
                    "Uses the same PHRF rating as ToD but requires no course distance."
            },
            new HandicapSystem
            {
                Id = new Guid("a1b2c3d4-0001-0000-0000-000000000003"),
                ClubId = null,
                Name = "Portsmouth Yardstick",
                SystemType = HandicapSystemType.Portsmouth,
                Description = "corrected = elapsed_sec / PY × 1000. " +
                    "Ratings published by RYA; baseline is 1000."
            }
        );

        modelBuilder.Entity<ChangeType>().HasData(
            new ChangeType { Id = ChangeType.CreatedId, Name = "Created" },
            new ChangeType { Id = ChangeType.DeletedId, Name = "Deleted" },
            new ChangeType { Id = ChangeType.ActivatedId, Name = "Activated" },
            new ChangeType { Id = ChangeType.DeactivatedId, Name = "Deactivated" },
            new ChangeType { Id = ChangeType.PropertyChangedId, Name = "Property Changed" },
            new ChangeType { Id = ChangeType.AdminNoteId, Name = "Admin Note" },
            new ChangeType { Id = ChangeType.MergedId, Name = "Merged" }
        );
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        return base.SaveChangesAsync(cancellationToken);
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
#if DEBUG
        optionsBuilder.ConfigureWarnings(w =>
            w.Throw(RelationalEventId.MultipleCollectionIncludeWarning));

#endif
        base.OnConfiguring(optionsBuilder);
    }

}
