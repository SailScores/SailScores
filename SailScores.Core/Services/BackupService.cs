using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using SailScores.Api.Enumerations;
using SailScores.Core.Model.BackupEntities;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Db = SailScores.Database.Entities;

namespace SailScores.Core.Services;

public class BackupService : IBackupService
{
    private readonly ISailScoresContext _dbContext;
    private readonly ILogger<BackupService> _logger;

    // Used for GUID remapping during restore
    private Dictionary<Guid, Guid> _guidMap;

    // Batch size for loading races during backup to limit database load
    private const int RaceBatchSize = 50;

    // Extended timeout for backup reads (5 minutes)
    private static readonly TimeSpan BackupCommandTimeout = TimeSpan.FromMinutes(5);

    private sealed class ClubBackupSnapshot
    {
        public Guid Id { get; set; }
        public string Name { get; set; }
        public string Initials { get; set; }
        public string Description { get; set; }
        public string HomePageDescription { get; set; }
        public bool IsHidden { get; set; }
        public bool? ShowClubInResults { get; set; }
        public bool? ShowResultsInLinkPreviews { get; set; }
        public bool? ShowCalendarInNav { get; set; }
        public string Url { get; set; }
        public string Locale { get; set; }
        public string DefaultDateFormat { get; set; }
        public int? DefaultRaceDateOffset { get; set; }
        public string StatisticsDescription { get; set; }
        public Guid? LogoFileId { get; set; }
        public bool EnableHandicapScoring { get; set; }
        public Guid? DefaultScoringSystemId { get; set; }
        public Guid? DefaultHandicapSystemId { get; set; }
        public bool? EnableAlternativeSailNumbers { get; set; }
        public bool EnableCustomCompetitorFields { get; set; }
        public Guid? DefaultSeriesResultsTemplateId { get; set; }
        public Guid? DefaultRegattaSeriesResultsTemplateId { get; set; }
        public Guid? DefaultSummarySeriesResultsTemplateId { get; set; }
    }

    public BackupService(ISailScoresContext dbContext, ILogger<BackupService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<ClubBackupData> CreateBackupAsync(Guid clubId, string createdBy, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        _logger.LogInformation("Starting backup creation for club {ClubId} by {CreatedBy}", clubId, createdBy);

        // Use ReadUncommitted isolation level for minimal database blocking during backup reads.
        // This allows dirty reads but avoids taking shared locks that would block writers.
        // For backups, slight inconsistencies are acceptable since we're taking a point-in-time snapshot.
        // Note: These relational features are only available with SQL Server, not InMemory provider.
        var isRelational = _dbContext.Database.ProviderName?.Contains("InMemory") != true;

        int? originalTimeout = null;
        IDbContextTransaction transaction = null;

        if (isRelational)
        {
            originalTimeout = _dbContext.Database.GetCommandTimeout();
            _dbContext.Database.SetCommandTimeout(BackupCommandTimeout);
            transaction = await _dbContext.Database
                .BeginTransactionAsync(IsolationLevel.ReadUncommitted, cancellationToken)
                .ConfigureAwait(false);
        }

        try
        {
            var backup = await CreateBackupInternalAsync(clubId, createdBy, cancellationToken).ConfigureAwait(false);

            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            stopwatch.Stop();
            _logger.LogInformation(
                "Backup completed for club {ClubId} in {ElapsedMs}ms. Entities: {RaceCount} races, {CompetitorCount} competitors, {SeriesCount} series, {ScoreCount} scores",
                clubId,
                stopwatch.ElapsedMilliseconds,
                backup.Races?.Count ?? 0,
                backup.Competitors?.Count ?? 0,
                backup.Series?.Count ?? 0,
                backup.Races?.Sum(r => r.Scores?.Count ?? 0) ?? 0);

            return backup;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Backup failed for club {ClubId} after {ElapsedMs}ms", clubId, stopwatch.ElapsedMilliseconds);
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }

            if (isRelational && originalTimeout.HasValue)
            {
                _dbContext.Database.SetCommandTimeout(originalTimeout);
            }
        }
    }

    private async Task<ClubBackupData> CreateBackupInternalAsync(Guid clubId, string createdBy, CancellationToken cancellationToken)
    {
        var club = await LoadClubBackupSnapshotAsync(clubId, cancellationToken).ConfigureAwait(false);

        if (club == null)
        {
            throw new InvalidOperationException($"Club with id {clubId} not found.");
        }

        var backup = new ClubBackupData
        {
            Metadata = new ClubBackupMetadata
            {
                Version = ClubBackupMetadata.CurrentVersion,
                CreatedDateUtc = DateTime.UtcNow,
                SourceClubId = club.Id,
                SourceClubInitials = club.Initials,
                SourceClubName = club.Name,
                CreatedBy = createdBy
            },
            Name = club.Name,
            Initials = club.Initials,
            Description = club.Description,
            HomePageDescription = club.HomePageDescription,
            IsHidden = club.IsHidden,
            ShowClubInResults = club.ShowClubInResults,
            ShowResultsInLinkPreviews = club.ShowResultsInLinkPreviews,
            ShowCalendarInNav = club.ShowCalendarInNav,
            Url = club.Url,
            Locale = club.Locale,
            DefaultDateFormat = club.DefaultDateFormat,
            DefaultRaceDateOffset = club.DefaultRaceDateOffset,
            StatisticsDescription = club.StatisticsDescription,
            LogoFileId = club.LogoFileId,
            EnableHandicapScoring = club.EnableHandicapScoring,
            DefaultScoringSystemId = club.DefaultScoringSystemId,
            DefaultHandicapSystemId = club.DefaultHandicapSystemId,
            EnableAlternativeSailNumbers = club.EnableAlternativeSailNumbers,
            EnableCustomCompetitorFields = club.EnableCustomCompetitorFields,
            DefaultSeriesResultsTemplateId = club.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = club.DefaultRegattaSeriesResultsTemplateId,
            DefaultSummarySeriesResultsTemplateId = club.DefaultSummarySeriesResultsTemplateId
        };

        // Boat Classes
        var boatClasses = await _dbContext.BoatClasses
            .Where(bc => bc.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.BoatClasses = boatClasses.Select(bc => new BoatClassBackup
        {
            Id = bc.Id,
            Name = bc.Name,
            Description = bc.Description
        }).ToList();

        // Seasons
        var seasons = await _dbContext.Seasons
            .Where(s => s.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Seasons = seasons.Select(s => new SeasonBackup
        {
            Id = s.Id,
            Name = s.Name,
            UrlName = s.UrlName,
            Start = s.Start,
            End = s.End,
            DefaultScoringSystemId = s.DefaultScoringSystemId
        }).ToList();

        // Scoring Systems (only those owned by this club)
        backup.ScoringSystems = await BackupScoringSystemsAsync(clubId, cancellationToken).ConfigureAwait(false);

        // Get default scoring system name for reference
        if (club.DefaultScoringSystemId.HasValue)
        {
            var defaultSystem = await _dbContext.ScoringSystems
                .Where(ss => ss.Id == club.DefaultScoringSystemId.Value)
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            backup.DefaultScoringSystemName = defaultSystem?.Name;
        }

        // Get default handicap system name for reference
        if (club.DefaultHandicapSystemId.HasValue)
        {
            var defaultSystem = await _dbContext.HandicapSystems
                .Where(hs => hs.Id == club.DefaultHandicapSystemId.Value)
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            backup.DefaultHandicapSystemName = defaultSystem?.Name;
        }

        // Handicap Systems (only those owned by this club)
        var handicapSystems = await _dbContext.HandicapSystems
            .Where(hs => hs.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.HandicapSystems = handicapSystems.Select(hs => new HandicapSystemBackup
        {
            Id = hs.Id,
            Name = hs.Name,
            SystemType = hs.SystemType,
            Description = hs.Description,
            ParentSystemId = hs.ParentSystemId,
            PhrfTotA = hs.PhrfTotA,
            PhrfTotB = hs.PhrfTotB
        }).ToList();

        // Competitor handicaps for this club's competitors
        var competitorHandicaps = await _dbContext.CompetitorHandicaps
            .Where(ch => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(ch.CompetitorId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.CompetitorHandicaps = competitorHandicaps.Select(ch => new CompetitorHandicapBackup
        {
            Id = ch.Id,
            CompetitorId = ch.CompetitorId,
            HandicapSystemId = ch.HandicapSystemId,
            Value = ch.Value,
            EffectiveFrom = ch.EffectiveFrom,
            EffectiveTo = ch.EffectiveTo,
            Notes = ch.Notes
        }).ToList();

        // Fleets with boat class and competitor associations
        var fleets = await _dbContext.Fleets
            .Where(f => f.ClubId == clubId)
            .Include(f => f.FleetBoatClasses)
            .Include(f => f.CompetitorFleets)
            .Include(f => f.DefaultHandicapSystem)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Fleets = fleets.Select(f => new FleetBackup
        {
            Id = f.Id,
            Name = f.Name,
            ShortName = f.ShortName,
            NickName = f.NickName,
            Description = f.Description,
            IsActive = f.IsActive,
            IsHidden = f.IsHidden,
            FleetType = f.FleetType,
            BoatClassIds = f.FleetBoatClasses?.Select(fbc => fbc.BoatClassId).ToList() ?? new List<Guid>(),
            DefaultHandicapSystemName = f.DefaultHandicapSystem?.Name
        }).ToList();

        // Competitors with fleet associations
        var competitors = await _dbContext.Competitors
            .Where(c => c.ClubId == clubId)
            .Include(c => c.CompetitorFleets)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Competitors = competitors.Select(c => new CompetitorBackup
        {
            Id = c.Id,
            Name = c.Name,
            SailNumber = c.SailNumber,
            AlternativeSailNumber = c.AlternativeSailNumber,
            BoatName = c.BoatName,
            HomeClubName = c.HomeClubName,
            Notes = c.Notes,
            IsActive = c.IsActive,
            BoatClassId = c.BoatClassId,
            UrlName = c.UrlName,
            UrlId = c.UrlId,
            Created = c.Created,
            FleetIds = c.CompetitorFleets?.Select(cf => cf.FleetId).ToList() ?? new List<Guid>()
        }).ToList();

        // Series with race associations
        var series = await _dbContext.Series
            .Where(s => s.ClubId == clubId)
            .Include(s => s.RaceSeries)
            .Include(s => s.Season)
            .Include(s => s.ChildLinks)
            .Include(s => s.ParentLinks)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Series = series.Select(s => new SeriesBackup
        {
            Id = s.Id,
            Name = s.Name,
            UrlName = s.UrlName,
            Description = s.Description,
            Type = s.Type,
            IsImportantSeries = s.IsImportantSeries,
            ResultsLocked = s.ResultsLocked,
            UpdatedDate = s.UpdatedDate,
            UpdatedBy = s.UpdatedBy,
            ScoringSystemId = s.ScoringSystemId,
            HandicapSystemId = s.HandicapSystemId,
            TrendOption = s.TrendOption,
            FleetId = s.FleetId,
            PreferAlternativeSailNumbers = s.PreferAlternativeSailNumbers,
            ExcludeFromCompetitorStats = s.ExcludeFromCompetitorStats,
            HideDncDiscards = s.HideDncDiscards,
            ChildrenSeriesAsSingleRace = s.SummaryRollupMode == SummaryRollupMode.ChildRankAsRace,
            SummaryRollupMode = s.SummaryRollupMode,
            IncludeUnrankedChildScores = s.IncludeUnrankedChildScores,
            RaceCount = s.RaceCount,
            DateRestricted = s.DateRestricted,
            EnforcedStartDate = s.EnforcedStartDate,
            EnforcedEndDate = s.EnforcedEndDate,
            StartDate = s.StartDate,
            EndDate = s.EndDate,
            SeasonId = s.Season?.Id,
            SeriesResultsTemplateId = s.SeriesResultsTemplateId,
            ChildrenSeriesIds = s.ChildLinks?.Select(cl => cl.ChildSeriesId).ToList() ?? new List<Guid>(),
            ParentSeriesIds = s.ParentLinks?.Select(pl => pl.ParentSeriesId).ToList() ?? new List<Guid>()
        }).ToList();

        var raceSets = await _dbContext.RaceSets
            .Where(rs => rs.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.RaceSets = raceSets.Select(rs => new RaceSetBackup
        {
            Id = rs.Id,
            SeriesId = rs.SeriesId,
            Number = rs.Number,
            Name = rs.Name,
            Settings = rs.Settings,
            UpdatedDate = rs.UpdatedDate,
            UpdatedBy = rs.UpdatedBy
        }).ToList();

        // Races with scores, weather, and series associations (batched to limit DTU usage)
        backup.Races = await BackupRacesAsync(clubId, cancellationToken).ConfigureAwait(false);

        // Team racing: each regatta's teams, with their boats.
        backup.Teams = await BackupTeamsAsync(clubId, cancellationToken).ConfigureAwait(false);

        // Team racing stages' settings.
        var teamStages = await _dbContext.TeamStages
            .Where(s => s.Series.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.TeamStages = teamStages.Count == 0
            ? null
            : teamStages.Select(s => new TeamStageBackup
            {
                SeriesId = s.SeriesId,
                IsCompleted = s.IsCompleted,
                CarryForwardFromSeriesId = s.CarryForwardFromSeriesId,
                DisplayOrder = s.DisplayOrder
            }).ToList();

        // Regattas
        var regattas = await _dbContext.Regattas
            .Where(r => r.ClubId == clubId)
            .Include(r => r.RegattaSeries)
            .Include(r => r.RegattaFleet)
            .Include(r => r.Season)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Regattas = regattas.Select(r => new RegattaBackup
        {
            Id = r.Id,
            Name = r.Name,
            UrlName = r.UrlName,
            Description = r.Description,
            Url = r.Url,
            StartDate = r.StartDate,
            EndDate = r.EndDate,
            UpdatedDate = r.UpdatedDate,
            ScoringSystemId = r.ScoringSystemId,
            PreferAlternateSailNumbers = r.PreferAlternateSailNumbers,
            HideFromFrontPage = r.HideFromFrontPage,
            HideFromClubHomePage = r.HideFromClubHomePage,
            SeasonId = r.Season?.Id,
            SeriesIds = r.RegattaSeries?.Select(rs => rs.SeriesId).ToList() ?? new List<Guid>(),
            FleetIds = r.RegattaFleet?.Select(rf => rf.FleetId).ToList() ?? new List<Guid>()
        }).ToList();

        // Announcements (include CreatedBy/UpdatedBy as last modified user names)
        var announcements = await _dbContext.Announcements
            .Where(a => a.ClubId == clubId && !a.IsDeleted)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Announcements = announcements.Select(a => new AnnouncementBackup
        {
            Id = a.Id,
            RegattaId = a.RegattaId,
            Content = a.Content,
            CreatedDate = a.CreatedDate,
            CreatedLocalDate = a.CreatedLocalDate,
            CreatedBy = a.CreatedBy,
            UpdatedDate = a.UpdatedDate,
            UpdatedLocalDate = a.UpdatedLocalDate,
            UpdatedBy = a.UpdatedBy,
            ArchiveAfter = a.ArchiveAfter
        }).ToList();

        // Documents (include CreatedBy as last modified user name)
        var documents = await _dbContext.Documents
            .Where(d => d.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.Documents = documents.Select(d => new DocumentBackup
        {
            Id = d.Id,
            RegattaId = d.RegattaId,
            Name = d.Name,
            ContentType = d.ContentType,
            FileContents = d.FileContents,
            CreatedDate = d.CreatedDate,
            CreatedLocalDate = d.CreatedLocalDate,
            CreatedBy = d.CreatedBy
        }).ToList();

        // Club Sequences
        var clubSequences = await _dbContext.ClubSequences
            .Where(cs => cs.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.ClubSequences = clubSequences.Select(cs => new ClubSequenceBackup
        {
            Id = cs.Id,
            NextValue = cs.NextValue,
            SequenceType = cs.SequenceType,
            SequencePrefix = cs.SequencePrefix,
            SequenceSuffix = cs.SequenceSuffix
        }).ToList();

        // Competitor Forwarders
        var competitorForwarders = await _dbContext.CompetitorForwarders
            .Where(cf => cf.OldClubInitials == club.Initials)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.CompetitorForwarders = competitorForwarders.Select(cf => new CompetitorForwarderBackup
        {
            Id = cf.Id,
            OldClubInitials = cf.OldClubInitials,
            OldCompetitorUrl = cf.OldCompetitorUrl,
            CompetitorId = cf.CompetitorId,
            Created = cf.Created
        }).ToList();

        // Regatta Forwarders
        var regattaForwarders = await _dbContext.RegattaForwarders
            .Where(rf => rf.OldClubInitials == club.Initials)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.RegattaForwarders = regattaForwarders.Select(rf => new RegattaForwarderBackup
        {
            Id = rf.Id,
            OldClubInitials = rf.OldClubInitials,
            OldSeasonUrlName = rf.OldSeasonUrlName,
            OldRegattaUrlName = rf.OldRegattaUrlName,
            RegattaId = rf.NewRegattaId,
            Created = rf.Created
        }).ToList();

        // Series Forwarders
        var seriesForwarders = await _dbContext.SeriesForwarders
            .Where(sf => sf.OldClubInitials == club.Initials)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.SeriesForwarders = seriesForwarders.Select(sf => new SeriesForwarderBackup
        {
            Id = sf.Id,
            OldClubInitials = sf.OldClubInitials,
            OldSeasonUrlName = sf.OldSeasonUrlName,
            OldSeriesUrlName = sf.OldSeriesUrlName,
            SeriesId = sf.NewSeriesId,
            Created = sf.Created
        }).ToList();

        // Files (for club logo)
        if (club.LogoFileId.HasValue)
        {
            var logoFile = await _dbContext.Files
                .Where(f => f.Id == club.LogoFileId.Value)
                .AsNoTracking()
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);

            if (logoFile != null)
            {
                backup.Files = new List<FileBackup>
                {
                    new FileBackup
                    {
                        Id = logoFile.Id,
                        FileContents = logoFile.FileContents,
                        Created = logoFile.Created,
                        ImportedTime = logoFile.ImportedTime
                    }
                };
            }
        }

        // Series Chart Results
        var seriesIds = series.Select(s => s.Id).ToList();
        var seriesChartResults = await _dbContext.SeriesChartResults
            .Where(scr => seriesIds.Contains(scr.SeriesId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.SeriesChartResults = seriesChartResults.Select(scr => new SeriesChartResultsBackup
        {
            Id = scr.Id,
            SeriesId = scr.SeriesId,
            IsCurrent = scr.IsCurrent,
            Results = scr.Results,
            Created = scr.Created
        }).ToList();

        // Historical Results
        var historicalResults = await _dbContext.HistoricalResults
            .Where(hr => seriesIds.Contains(hr.SeriesId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.HistoricalResults = historicalResults.Select(hr => new HistoricalResultsBackup
        {
            Id = hr.Id,
            SeriesId = hr.SeriesId,
            IsCurrent = hr.IsCurrent,
            Results = hr.Results,
            Created = hr.Created
        }).ToList();

        // Change Types
        var changeTypes = await _dbContext.ChangeTypes
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.ChangeTypes = changeTypes.Select(ct => new ChangeTypeBackup
        {
            Id = ct.Id,
            Name = ct.Name
        }).ToList();

        // Competitor Changes
        var competitorIds = competitors.Select(c => c.Id).ToList();
        var competitorChanges = await _dbContext.CompetitorChanges
            .Where(cc => competitorIds.Contains(cc.CompetitorId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.CompetitorChanges = competitorChanges.Select(cc => new CompetitorChangeBackup
        {
            Id = cc.Id,
            CompetitorId = cc.CompetitorId,
            ChangeTypeId = cc.ChangeTypeId,
            ChangedBy = cc.ChangedBy,
            ChangeTimeStamp = cc.ChangeTimeStamp,
            NewValue = cc.NewValue,
            Summary = cc.Summary
        }).ToList();

        // Class handicaps (the club's boat classes, in any handicap system)
        var boatClassIds = boatClasses.Select(bc => bc.Id).ToList();
        var classHandicaps = await _dbContext.ClassHandicaps
            .Where(ch => boatClassIds.Contains(ch.BoatClassId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.ClassHandicaps = classHandicaps.Select(ch => new ClassHandicapBackup
        {
            Id = ch.Id,
            BoatClassId = ch.BoatClassId,
            HandicapSystemId = ch.HandicapSystemId,
            Value = ch.Value,
            EffectiveFrom = ch.EffectiveFrom,
            EffectiveTo = ch.EffectiveTo,
            Notes = ch.Notes
        }).ToList();

        // Custom competitor fields and their values
        var fieldDefinitions = await _dbContext.CompetitorFieldDefinitions
            .Where(d => d.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.CompetitorFieldDefinitions = fieldDefinitions.Select(d => new CompetitorFieldDefinitionBackup
        {
            Id = d.Id,
            Name = d.Name,
            DisplayHeader = d.DisplayHeader,
            DataType = d.DataType,
            DisplayOrder = d.DisplayOrder,
            IsActive = d.IsActive,
            HighlyVisible = d.HighlyVisible
        }).ToList();
        var fieldValues = await _dbContext.CompetitorFieldValues
            .Where(v => competitorIds.Contains(v.CompetitorId))
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.CompetitorFieldValues = fieldValues.Select(v => new CompetitorFieldValueBackup
        {
            Id = v.Id,
            CompetitorId = v.CompetitorId,
            FieldDefinitionId = v.FieldDefinitionId,
            Value = v.Value,
            EffectiveFrom = v.EffectiveFrom,
            EffectiveTo = v.EffectiveTo,
            Notes = v.Notes
        }).ToList();

        // Series results templates
        var templates = await _dbContext.SeriesResultsTemplates
            .Where(t => t.ClubId == clubId)
            .Include(t => t.CustomFields)
            .Include(t => t.ScoreCodes)
            .AsNoTracking()
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        backup.SeriesResultsTemplates = templates.Select(t => new SeriesResultsTemplateBackup
        {
            Id = t.Id,
            Name = t.Name,
            SailNumberVisibility = t.SailNumberVisibility,
            SailNumberHeader = t.SailNumberHeader,
            AlternativeSailNumberVisibility = t.AlternativeSailNumberVisibility,
            AlternativeSailNumberHeader = t.AlternativeSailNumberHeader,
            CompetitorNameVisibility = t.CompetitorNameVisibility,
            CompetitorNameHeader = t.CompetitorNameHeader,
            BoatNameVisibility = t.BoatNameVisibility,
            BoatNameHeader = t.BoatNameHeader,
            CompetitorClubVisibility = t.CompetitorClubVisibility,
            CompetitorClubHeader = t.CompetitorClubHeader,
            TotalHeader = t.TotalHeader,
            ShowPreDiscardTotal = t.ShowPreDiscardTotal,
            ShowClubLogo = t.ShowClubLogo,
            PreDiscardTotalVisibility = t.PreDiscardTotalVisibility,
            ParticipationVisibility = t.ParticipationVisibility,
            HighlightTopThree = t.HighlightTopThree,
            ColumnSeparators = t.ColumnSeparators,
            RaceColumnsVisibility = t.RaceColumnsVisibility,
            TotalsSeparator = t.TotalsSeparator,
            ShowWeather = t.ShowWeather,
            DiscardStrikethrough = t.DiscardStrikethrough,
            DiscardFaded = t.DiscardFaded,
            CustomFields = (t.CustomFields ?? []).Select(f => new SeriesResultsTemplateCustomFieldBackup
            {
                Id = f.Id,
                FieldDefinitionId = f.FieldDefinitionId,
                Visibility = f.Visibility,
                DisplayOrder = f.DisplayOrder
            }).ToList(),
            ScoreCodes = (t.ScoreCodes ?? []).Select(c => new SeriesResultsTemplateScoreCodeBackup
            {
                Id = c.Id,
                Code = c.Code,
                Display = c.Display,
                Faded = c.Faded
            }).ToList()
        }).ToList();

        // Populate entity counts for validation
        backup.Metadata.BoatClassCount = backup.BoatClasses?.Count ?? 0;
        backup.Metadata.CompetitorCount = backup.Competitors?.Count ?? 0;
        backup.Metadata.FleetCount = backup.Fleets?.Count ?? 0;
        backup.Metadata.RaceCount = backup.Races?.Count ?? 0;
        backup.Metadata.ScoreCount = backup.Races?.Sum(r => r.Scores?.Count ?? 0) ?? 0;
        backup.Metadata.SeasonCount = backup.Seasons?.Count ?? 0;
        backup.Metadata.SeriesCount = backup.Series?.Count ?? 0;
        backup.Metadata.RegattaCount = backup.Regattas?.Count ?? 0;
        backup.Metadata.ScoringSystemCount = backup.ScoringSystems?.Count ?? 0;

        return backup;
    }

    // The club's own scoring systems, with their codes and code groups.
    private async Task<List<ScoringSystemBackup>> BackupScoringSystemsAsync(Guid clubId, CancellationToken cancellationToken)
    {
        var scoringSystems = await _dbContext.ScoringSystems
            .Where(ss => ss.ClubId == clubId)
            .Include(ss => ss.ScoreCodes)
            .Include(ss => ss.ScoreCodeGroups)
                .ThenInclude(g => g.Codes)
            .AsSplitQuery()
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return scoringSystems.Select(ss => new ScoringSystemBackup
        {
            Id = ss.Id,
            Name = ss.Name,
            DiscardPattern = ss.DiscardPattern,
            ParticipationPercent = ss.ParticipationPercent,
            ParentSystemId = ss.ParentSystemId,
            IsSiteDefault = ss.IsSiteDefault,
            CalculatorType = ss.CalculatorType,
            Settings = ss.Settings,
            DiscardMethod = ss.DiscardMethod,
            ScoreCodes = ss.ScoreCodes?.Select(sc => new ScoreCodeBackup
            {
                Id = sc.Id,
                Name = sc.Name,
                Description = sc.Description,
                Formula = sc.Formula,
                FormulaValue = sc.FormulaValueDecimal,
                FormulaValueDecimal = sc.FormulaValueDecimal,
                ScoreLike = sc.ScoreLike,
                Discardable = sc.Discardable,
                CameToStart = sc.CameToStart,
                Started = sc.Started,
                Finished = sc.Finished,
                PreserveResult = sc.PreserveResult,
                AdjustOtherScores = sc.AdjustOtherScores,
                CountAsParticipation = sc.CountAsParticipation,
                IncludeInAverage = sc.IncludeInAverage
            }).ToList() ?? new List<ScoreCodeBackup>(),
            ScoreCodeGroups = ss.ScoreCodeGroups?.Select(g => new ScoreCodeGroupBackup
            {
                Id = g.Id,
                Name = g.Name,
                LimitationType = (Model.ScoreCodeGroupLimitationType)g.LimitationType,
                LimitationValue = g.LimitationValue,
                UseNonDiscardedRaces = g.UseNonDiscardedRaces,
                OverageCodeName = g.OverageCodeName,
                OverageSelectionMethod = (Model.ScoreCodeGroupOverageSelection)g.OverageSelectionMethod,
                Codes = g.Codes?.Select(c => c.CodeName).ToList() ?? new List<string>()
            }).ToList() ?? new List<ScoreCodeGroupBackup>()
        }).ToList();
    }

    // The club's races with scores, weather, entries, sides and series associations, loaded in
    // batches to limit DTU usage.
    private async Task<List<RaceBackup>> BackupRacesAsync(Guid clubId, CancellationToken cancellationToken)
    {
        var raceIds = await _dbContext.Races
            .Where(r => r.ClubId == clubId)
            .Select(r => r.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        _logger.LogDebug("Loading {RaceCount} races in batches of {BatchSize} for club {ClubId}", raceIds.Count, RaceBatchSize, clubId);

        var allRaceBackups = new List<RaceBackup>();
        var batchNumber = 0;
        var batchStopwatch = Stopwatch.StartNew();

        foreach (var batch in raceIds.Chunk(RaceBatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            batchNumber++;
            batchStopwatch.Restart();

            var raceBatch = await _dbContext.Races
                .Where(r => batch.Contains(r.Id))
                .Include(r => r.Fleet)
                .Include(r => r.Scores)
                .Include(r => r.Weather)
                .Include(r => r.SeriesRaces)
                .AsNoTracking()
                .AsSplitQuery()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            _logger.LogDebug("Race batch {BatchNumber} loaded {Count} races in {ElapsedMs}ms", batchNumber, raceBatch.Count, batchStopwatch.ElapsedMilliseconds);

            var entriesByRace = (await _dbContext.RaceEntries
                .Where(e => batch.Contains(e.RaceId))
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .GroupBy(e => e.RaceId)
                .ToDictionary(g => g.Key, g => g.OrderBy(e => e.Order).ToList());

            var teamsByRace = (await _dbContext.RaceTeams
                .Where(rt => batch.Contains(rt.RaceId))
                .AsNoTracking()
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
                .GroupBy(rt => rt.RaceId)
                .ToDictionary(g => g.Key, g => g.OrderBy(rt => rt.Side).ToList());

            allRaceBackups.AddRange(raceBatch.Select(r => new RaceBackup
            {
                Id = r.Id,
                Name = r.Name,
                Date = r.Date,
                State = r.State,
                Order = r.Order,
                Description = r.Description,
                TrackingUrl = r.TrackingUrl,
                UpdatedDate = r.UpdatedDate,
                UpdatedBy = r.UpdatedBy,
                StartTime = r.StartTime,
                TrackTimes = r.TrackTimes,
                CourseDistance = r.CourseDistance,
                PhrfTotB = r.PhrfTotB,
                RaceSetId = r.RaceSetId,
                StartName = r.StartName,
                StartRank = r.StartRank,
                Flight = r.Flight,
                FleetId = r.Fleet?.Id,
                Weather = r.Weather != null ? new WeatherBackup
                {
                    Id = r.Weather.Id,
                    Description = r.Weather.Description,
                    Icon = r.Weather.Icon,
                    TemperatureString = r.Weather.TemperatureString,
                    TemperatureDegreesKelvin = r.Weather.TemperatureDegreesKelvin,
                    WindSpeedString = r.Weather.WindSpeedString,
                    WindSpeedMeterPerSecond = r.Weather.WindSpeedMeterPerSecond,
                    WindDirectionString = r.Weather.WindDirectionString,
                    WindDirectionDegrees = r.Weather.WindDirectionDegrees,
                    WindGustString = r.Weather.WindGustString,
                    WindGustMeterPerSecond = r.Weather.WindGustMeterPerSecond,
                    Humidity = r.Weather.Humidity,
                    CloudCoverPercent = r.Weather.CloudCoverPercent,
                    CreatedDate = r.Weather.CreatedDate
                } : null,
                Scores = r.Scores?.Select(sc => new ScoreBackup
                {
                    Id = sc.Id,
                    CompetitorId = sc.CompetitorId,
                    RaceId = sc.RaceId,
                    Place = sc.Place,
                    Code = sc.Code,
                    CodePoints = sc.CodePoints,
                    RaceSetPlace = sc.RaceSetPlace,
                    FinishTime = sc.FinishTime,
                    ElapsedTime = sc.ElapsedTime
                }).ToList() ?? new List<ScoreBackup>(),
                Entries = entriesByRace.TryGetValue(r.Id, out var entries)
                    ? entries.Select(e => new RaceEntryBackup
                    {
                        CompetitorId = e.CompetitorId,
                        Order = e.Order,
                        Reason = e.Reason
                    }).ToList()
                    : null,
                Teams = teamsByRace.TryGetValue(r.Id, out var raceTeams)
                    ? raceTeams.Select(rt => new RaceTeamBackup
                    {
                        TeamId = rt.TeamId,
                        Side = rt.Side
                    }).ToList()
                    : null,
                SeriesIds = r.SeriesRaces?.Select(sr => sr.SeriesId).ToList() ?? new List<Guid>()
            }));
        }
        return allRaceBackups;
    }

    // Team racing: each regatta's teams, with their boats and penalties; null when there are
    // none.
    private async Task<List<TeamBackup>> BackupTeamsAsync(Guid clubId, CancellationToken cancellationToken)
    {
        var teams = await _dbContext.Teams
            .Where(t => t.ClubId == clubId)
            .Include(t => t.Members)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var penaltiesByTeam = (await _dbContext.TeamPenalties
            .Where(p => p.Team.ClubId == clubId)
            .AsNoTracking()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false))
            .GroupBy(p => p.TeamId)
            .ToDictionary(g => g.Key, g => g.ToList());
        return teams.Count == 0
            ? null
            : teams.OrderBy(t => t.Order).Select(t => new TeamBackup
            {
                Id = t.Id,
                RegattaId = t.RegattaId,
                Name = t.Name,
                ShortName = t.ShortName,
                Order = t.Order,
                MemberCompetitorIds = (t.Members ?? []).Select(m => m.CompetitorId).ToList(),
                Penalties = penaltiesByTeam.TryGetValue(t.Id, out var penalties)
                    ? penalties.Select(p => new TeamPenaltyBackup
                    {
                        SeriesId = p.SeriesId,
                        WinsDeducted = p.WinsDeducted,
                        Reason = p.Reason
                    }).ToList()
                    : null
            }).ToList();
    }

    public BackupValidationResult ValidateBackup(ClubBackupData backup)
    {
        if (backup == null)
        {
            return new BackupValidationResult
            {
                IsValid = false,
                ErrorMessage = "Backup data is null."
            };
        }

        if (backup.Metadata == null)
        {
            return new BackupValidationResult
            {
                IsValid = false,
                ErrorMessage = "Backup metadata is missing."
            };
        }

        if (backup.Metadata.Version > ClubBackupMetadata.CurrentVersion)
        {
            return new BackupValidationResult
            {
                IsValid = false,
                ErrorMessage = $"Backup version {backup.Metadata.Version} is newer than supported version {ClubBackupMetadata.CurrentVersion}.",
                Version = backup.Metadata.Version,
                SourceClubName = backup.Metadata.SourceClubName,
                CreatedDateUtc = backup.Metadata.CreatedDateUtc
            };
        }

        if (!string.IsNullOrEmpty(backup.Metadata.Schema)
            && backup.Metadata.Schema != ClubBackupMetadata.SchemaIdentifier)
        {
            return new BackupValidationResult
            {
                IsValid = false,
                ErrorMessage = $"Unrecognized backup schema: '{backup.Metadata.Schema}'.",
                Version = backup.Metadata.Version,
                SourceClubName = backup.Metadata.SourceClubName,
                CreatedDateUtc = backup.Metadata.CreatedDateUtc
            };
        }

        // Validate entity counts match actual data when counts are present
        var warnings = new List<string>();
        if (backup.Metadata.RaceCount.HasValue
            && backup.Races != null
            && backup.Metadata.RaceCount.Value != backup.Races.Count)
        {
            warnings.Add($"Expected {backup.Metadata.RaceCount} races but found {backup.Races.Count}.");
        }
        if (backup.Metadata.CompetitorCount.HasValue
            && backup.Competitors != null
            && backup.Metadata.CompetitorCount.Value != backup.Competitors.Count)
        {
            warnings.Add($"Expected {backup.Metadata.CompetitorCount} competitors but found {backup.Competitors.Count}.");
        }
        if (backup.Metadata.SeriesCount.HasValue
            && backup.Series != null
            && backup.Metadata.SeriesCount.Value != backup.Series.Count)
        {
            warnings.Add($"Expected {backup.Metadata.SeriesCount} series but found {backup.Series.Count}.");
        }

        return new BackupValidationResult
        {
            IsValid = true,
            Version = backup.Metadata.Version,
            SourceClubName = backup.Metadata.SourceClubName,
            CreatedDateUtc = backup.Metadata.CreatedDateUtc,
            Warnings = warnings
        };
    }

    public async Task<BackupDryRunResult> ValidateBackupAsync(Guid targetClubId, ClubBackupData backup, CancellationToken cancellationToken = default)
    {
        _logger.LogInformation("Starting dry-run validation of backup from {SourceClub} for club {TargetClubId}",
            backup.Metadata?.SourceClubName ?? "unknown", targetClubId);

        var result = new BackupDryRunResult
        {
            Errors = new List<string>(),
            Warnings = new List<string>(),
            ReferenceIssues = new BackupReferenceIssues()
        };

        // First run quick validation
        var quickValidation = ValidateBackup(backup);
        if (!quickValidation.IsValid)
        {
            result.IsValid = false;
            result.CanRestore = false;
            result.Errors.Add(quickValidation.ErrorMessage);
            return result;
        }

        result.Version = quickValidation.Version;
        result.SourceClubName = quickValidation.SourceClubName;
        result.CreatedDateUtc = quickValidation.CreatedDateUtc;
        result.Warnings.AddRange(quickValidation.Warnings);

        // Verify target club exists
        var targetClubExists = await _dbContext.Clubs
            .AsNoTracking()
            .AnyAsync(c => c.Id == targetClubId, cancellationToken)
            .ConfigureAwait(false);

        if (!targetClubExists)
        {
            result.IsValid = false;
            result.CanRestore = false;
            result.Errors.Add($"Target club {targetClubId} not found.");
            return result;
        }

        // Build entity summary
        result.EntitySummary = new BackupEntitySummary
        {
            BoatClassCount = backup.BoatClasses?.Count ?? 0,
            SeasonCount = backup.Seasons?.Count ?? 0,
            FleetCount = backup.Fleets?.Count ?? 0,
            CompetitorCount = backup.Competitors?.Count ?? 0,
            ScoringSystemCount = backup.ScoringSystems?.Count ?? 0,
            SeriesCount = backup.Series?.Count ?? 0,
            RaceCount = backup.Races?.Count ?? 0,
            ScoreCount = backup.Races?.Sum(r => r.Scores?.Count ?? 0) ?? 0,
            RegattaCount = backup.Regattas?.Count ?? 0,
            AnnouncementCount = backup.Announcements?.Count ?? 0,
            DocumentCount = backup.Documents?.Count ?? 0
        };

        // Build lookup sets for reference checking
        var boatClassIds = new HashSet<Guid>(backup.BoatClasses?.Select(bc => bc.Id) ?? Enumerable.Empty<Guid>());
        var fleetIds = new HashSet<Guid>(backup.Fleets?.Select(f => f.Id) ?? Enumerable.Empty<Guid>());
        var seasonIds = new HashSet<Guid>(backup.Seasons?.Select(s => s.Id) ?? Enumerable.Empty<Guid>());
        var competitorIds = new HashSet<Guid>(backup.Competitors?.Select(c => c.Id) ?? Enumerable.Empty<Guid>());
        var scoringSystemIds = new HashSet<Guid>(backup.ScoringSystems?.Select(ss => ss.Id) ?? Enumerable.Empty<Guid>());
        var seriesIds = new HashSet<Guid>(backup.Series?.Select(s => s.Id) ?? Enumerable.Empty<Guid>());

        // Check competitor boat class references
        foreach (var competitor in backup.Competitors ?? Enumerable.Empty<CompetitorBackup>())
        {
            if (competitor.BoatClassId != Guid.Empty && !boatClassIds.Contains(competitor.BoatClassId))
            {
                result.ReferenceIssues.OrphanedCompetitorBoatClasses.Add(
                    $"Competitor '{competitor.Name}' ({competitor.SailNumber}) references missing boat class {competitor.BoatClassId}");
            }
        }

        // Check fleet boat class references
        foreach (var fleet in backup.Fleets ?? Enumerable.Empty<FleetBackup>())
        {
            foreach (var bcId in fleet.BoatClassIds ?? Enumerable.Empty<Guid>())
            {
                if (!boatClassIds.Contains(bcId))
                {
                    result.ReferenceIssues.OrphanedFleetBoatClasses.Add(
                        $"Fleet '{fleet.Name}' references missing boat class {bcId}");
                }
            }
        }

        // Check series references
        foreach (var series in backup.Series ?? Enumerable.Empty<SeriesBackup>())
        {
            if (series.SeasonId.HasValue && !seasonIds.Contains(series.SeasonId.Value))
            {
                result.ReferenceIssues.OrphanedSeriesSeasons.Add(
                    $"Series '{series.Name}' references missing season {series.SeasonId.Value}");
            }
            if (series.FleetId.HasValue && !fleetIds.Contains(series.FleetId.Value))
            {
                result.ReferenceIssues.OrphanedSeriesFleets.Add(
                    $"Series '{series.Name}' references missing fleet {series.FleetId.Value}");
            }
            if (series.ScoringSystemId.HasValue && !scoringSystemIds.Contains(series.ScoringSystemId.Value))
            {
                result.ReferenceIssues.OrphanedSeriesScoringSystems.Add(
                    $"Series '{series.Name}' references missing scoring system {series.ScoringSystemId.Value}");
            }
        }

        // Check scoring system parent references
        foreach (var ss in backup.ScoringSystems ?? Enumerable.Empty<ScoringSystemBackup>())
        {
            if (ss.ParentSystemId.HasValue && !scoringSystemIds.Contains(ss.ParentSystemId.Value))
            {
                // Check if parent exists in database (might be a site-wide scoring system)
                var parentExists = await _dbContext.ScoringSystems
                    .AsNoTracking()
                    .AnyAsync(s => s.Id == ss.ParentSystemId.Value, cancellationToken)
                    .ConfigureAwait(false);

                if (!parentExists)
                {
                    result.ReferenceIssues.UnresolvableParentScoringSystems.Add(
                        $"Scoring system '{ss.Name}' references missing parent system {ss.ParentSystemId.Value}");
                }
            }
        }

        // Check score competitor references
        foreach (var race in backup.Races ?? Enumerable.Empty<RaceBackup>())
        {
            foreach (var score in race.Scores ?? Enumerable.Empty<ScoreBackup>())
            {
                if (!competitorIds.Contains(score.CompetitorId))
                {
                    result.ReferenceIssues.OrphanedScoreCompetitors.Add(
                        $"Score in race '{race.Name}' ({race.Date:d}) references missing competitor {score.CompetitorId}");
                }
            }
        }

        // Determine overall validity
        result.IsValid = !result.ReferenceIssues.HasIssues && result.Errors.Count == 0;
        result.CanRestore = result.Errors.Count == 0; // Can restore even with warnings/orphans

        // Add warnings for any reference issues found
        if (result.ReferenceIssues.HasIssues)
        {
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedCompetitorBoatClasses.Count} orphaned competitor boat class references");
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedFleetBoatClasses.Count} orphaned fleet boat class references");
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedScoreCompetitors.Count} orphaned score competitor references");
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedSeriesSeasons.Count} orphaned series season references");
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedSeriesFleets.Count} orphaned series fleet references");
            result.Warnings.Add($"Found {result.ReferenceIssues.OrphanedSeriesScoringSystems.Count} orphaned series scoring system references");
            result.Warnings.Add($"Found {result.ReferenceIssues.UnresolvableParentScoringSystems.Count} unresolvable parent scoring systems");

            // Remove zero-count warnings
            result.Warnings = result.Warnings.Where(w => !w.Contains(" 0 ")).ToList();
        }

        _logger.LogInformation(
            "Dry-run validation completed for club {TargetClubId}. IsValid={IsValid}, CanRestore={CanRestore}, Errors={ErrorCount}, Warnings={WarningCount}",
            targetClubId, result.IsValid, result.CanRestore, result.Errors.Count, result.Warnings.Count);

        return result;
    }

    public async Task<bool> RestoreBackupAsync(Guid targetClubId, ClubBackupData backup, bool preserveClubName = true, CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        _logger.LogInformation(
            "Starting restore of backup from {SourceClub} (created {CreatedDate:u}) to club {TargetClubId}",
            backup.Metadata?.SourceClubName ?? "unknown",
            backup.Metadata?.CreatedDateUtc,
            targetClubId);

        var validation = ValidateBackup(backup);
        if (!validation.IsValid)
        {
            _logger.LogWarning("Restore validation failed for club {TargetClubId}: {ErrorMessage}", targetClubId, validation.ErrorMessage);
            throw new InvalidOperationException($"Invalid backup: {validation.ErrorMessage}");
        }

        // Wrap entire restore in a transaction for atomicity.
        // If any step fails, all changes will be rolled back to prevent partial restores.
        // Note: Transactions are only supported with relational providers, not InMemory.
        var isRelational = _dbContext.Database.ProviderName?.Contains("InMemory") != true;
        IDbContextTransaction transaction = null;

        int? originalTimeout = null;
        if (isRelational)
        {
            // A large club's deletes and inserts can take longer than the default 30 seconds.
            originalTimeout = _dbContext.Database.GetCommandTimeout();
            _dbContext.Database.SetCommandTimeout(BackupCommandTimeout);
            transaction = await _dbContext.Database
                .BeginTransactionAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        try
        {
            _guidMap = new Dictionary<Guid, Guid>();

            if (!await _dbContext.Clubs
                .AsNoTracking()
                .AnyAsync(c => c.Id == targetClubId, cancellationToken)
                .ConfigureAwait(false))
            {
                throw new InvalidOperationException($"Target club {targetClubId} not found.");
            }

            _logger.LogDebug("Deleting existing data for club {TargetClubId}", targetClubId);
            await DeleteExistingClubDataAsync(targetClubId, ReplacesClubSetup(backup), cancellationToken).ConfigureAwait(false);

            RestoreBoatClasses(backup, targetClubId);
            RestoreSeasons(backup, targetClubId);
            var defaultScoringSystemId = RestoreScoringSystems(backup, targetClubId);
            var defaultHandicapSystemId = RestoreHandicapSystems(backup, targetClubId);
            RestoreFleets(backup, targetClubId);
            RestoreCompetitors(backup, targetClubId);
            RestoreCompetitorHandicaps(backup);
            RestoreClassHandicaps(backup);
            RestoreCompetitorFields(backup, targetClubId);
            RestoreSeriesResultsTemplates(backup, targetClubId);

            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            await UpdateScoringSystemParentReferencesAsync(backup, cancellationToken).ConfigureAwait(false);
            await UpdateSeasonDefaultScoringSystemsAsync(backup, cancellationToken).ConfigureAwait(false);
            await UpdateHandicapSystemParentReferencesAsync(backup, cancellationToken).ConfigureAwait(false);
            await UpdateHandicapDefaultReferencesAsync(targetClubId, backup, cancellationToken).ConfigureAwait(false);

            await UpdateClubSettingsAsync(
                targetClubId,
                backup,
                preserveClubName,
                defaultScoringSystemId,
                defaultHandicapSystemId,
                cancellationToken).ConfigureAwait(false);

            await RestoreSeriesAsync(backup, targetClubId, cancellationToken).ConfigureAwait(false);
            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            RestoreSeriesLinks(backup);
            RestoreRaceSets(backup, targetClubId);
            await RestoreRacesAsync(backup, targetClubId, cancellationToken).ConfigureAwait(false);
            await RestoreRegattasAsync(backup, targetClubId, cancellationToken).ConfigureAwait(false);
            RestoreTeams(backup, targetClubId);

            RestoreAnnouncements(backup, targetClubId);
            RestoreDocuments(backup, targetClubId);
            await RestoreFilesAsync(backup, targetClubId, cancellationToken);
            RestoreClubSequences(backup, targetClubId);
            RestoreForwarders(backup);
            RestoreSeriesResults(backup);
            await RestoreChangeTypesAsync(backup, cancellationToken).ConfigureAwait(false);
            RestoreCompetitorChanges(backup);

            await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            if (transaction != null)
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }

            stopwatch.Stop();
            _logger.LogInformation(
                "Restore completed for club {TargetClubId} in {ElapsedMs}ms. Restored: {RaceCount} races, {CompetitorCount} competitors, {SeriesCount} series",
                targetClubId,
                stopwatch.ElapsedMilliseconds,
                backup.Races?.Count ?? 0,
                backup.Competitors?.Count ?? 0,
                backup.Series?.Count ?? 0);

            return true;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex, "Restore failed for club {TargetClubId} after {ElapsedMs}ms", targetClubId, stopwatch.ElapsedMilliseconds);

            if (transaction != null)
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }
            throw;
        }
        finally
        {
            if (transaction != null)
            {
                await transaction.DisposeAsync().ConfigureAwait(false);
            }
            if (isRelational)
            {
                _dbContext.Database.SetCommandTimeout(originalTimeout);
            }
        }
    }

    private bool IsRelationalProvider => _dbContext.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) != true;

    private async Task UpdateClubSettingsAsync(
        Guid clubId,
        ClubBackupData backup,
        bool preserveClubName,
        Guid? defaultScoringSystemId,
        Guid? defaultHandicapSystemId,
        CancellationToken cancellationToken = default)
    {
        if (!IsRelationalProvider)
        {
            var club = await _dbContext.Clubs.FirstOrDefaultAsync(c => c.Id == clubId, cancellationToken).ConfigureAwait(false);
            if (club == null)
            {
                return;
            }

            ApplyClubSettingsToEntity(
                backup,
                club,
                preserveClubName,
                defaultScoringSystemId,
                defaultHandicapSystemId);
            return;
        }

        var assignments = new List<string>();
        var parameters = new List<(string Name, object Value)>();

        AddBasicClubSettingsAssignments(assignments, parameters, backup, preserveClubName);
        await AddOptionalClubSettingsAssignmentsAsync(
            assignments,
            parameters,
            backup,
            defaultScoringSystemId,
            defaultHandicapSystemId,
            cancellationToken).ConfigureAwait(false);

        if (assignments.Count == 0)
        {
            return;
        }

        await EnsureDatabaseConnectionOpenAsync(cancellationToken).ConfigureAwait(false);

        var command = CreateDbCommand();
        command.CommandText = $"UPDATE Clubs SET {string.Join(", ", assignments)} WHERE Id = @clubId";
        command.Parameters.Add(CreateDbParameter(command, "@clubId", clubId));

        foreach (var (name, value) in parameters)
        {
            command.Parameters.Add(CreateDbParameter(command, name, value));
        }

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ApplyClubSettingsToEntity(
        ClubBackupData backup,
        Db.Club club,
        bool preserveClubName,
        Guid? defaultScoringSystemId,
        Guid? defaultHandicapSystemId)
    {
        if (!preserveClubName)
        {
            club.Name = backup.Name;
        }

        club.Url = backup.Url;
        club.Description = backup.Description;
        club.HomePageDescription = backup.HomePageDescription;
        // A hidden club stays hidden: restoring a visible club's backup doesn't publish it.
        club.IsHidden = club.IsHidden || backup.IsHidden;
        club.ShowClubInResults = backup.ShowClubInResults;
        club.ShowResultsInLinkPreviews = backup.ShowResultsInLinkPreviews ?? true;
        club.ShowCalendarInNav = backup.ShowCalendarInNav;
        club.Locale = backup.Locale;
        club.DefaultDateFormat = backup.DefaultDateFormat;
        club.DefaultRaceDateOffset = backup.DefaultRaceDateOffset;
        club.StatisticsDescription = backup.StatisticsDescription;
        club.EnableHandicapScoring = backup.EnableHandicapScoring;
        club.DefaultScoringSystemId = defaultScoringSystemId;
        club.DefaultHandicapSystemId = defaultHandicapSystemId;
        club.EnableAlternativeSailNumbers = backup.EnableAlternativeSailNumbers;
        club.DefaultSeriesResultsTemplateId = MapTemplateId(backup, backup.DefaultSeriesResultsTemplateId);
        club.DefaultRegattaSeriesResultsTemplateId = MapTemplateId(backup, backup.DefaultRegattaSeriesResultsTemplateId);
        club.DefaultSummarySeriesResultsTemplateId = MapTemplateId(backup, backup.DefaultSummarySeriesResultsTemplateId);
    }

    private static void AddBasicClubSettingsAssignments(
        List<string> assignments,
        List<(string Name, object Value)> parameters,
        ClubBackupData backup,
        bool preserveClubName)
    {
        if (!preserveClubName)
        {
            AddAssignment(assignments, parameters, "Name = @name", "@name", backup.Name ?? string.Empty);
        }

        AddAssignment(assignments, parameters, "Url = @url", "@url", backup.Url ?? (object)DBNull.Value);
        AddAssignment(assignments, parameters, "Description = @description", "@description",
            backup.Description ?? (object)DBNull.Value);
        AddAssignment(assignments, parameters, "HomePageDescription = @homePageDescription",
            "@homePageDescription", backup.HomePageDescription ?? (object)DBNull.Value);
        // A hidden club stays hidden: restoring a visible club's backup doesn't publish it.
        AddAssignment(assignments, parameters, "IsHidden = CASE WHEN IsHidden = 1 THEN 1 ELSE @isHidden END",
            "@isHidden", backup.IsHidden);
        AddAssignment(assignments, parameters, "Locale = @locale", "@locale",
            backup.Locale ?? (object)DBNull.Value);
        AddAssignment(assignments, parameters, "StatisticsDescription = @statisticsDescription",
            "@statisticsDescription", backup.StatisticsDescription ?? (object)DBNull.Value);
    }

    private async Task AddOptionalClubSettingsAssignmentsAsync(
        List<string> assignments,
        List<(string Name, object Value)> parameters,
        ClubBackupData backup,
        Guid? defaultScoringSystemId,
        Guid? defaultHandicapSystemId,
        CancellationToken cancellationToken)
    {
        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultDateFormat",
            "DefaultDateFormat = @defaultDateFormat",
            "@defaultDateFormat",
            backup.DefaultDateFormat ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "ShowClubInResults",
            "ShowClubInResults = @showClubInResults",
            "@showClubInResults",
            backup.ShowClubInResults ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "ShowResultsInLinkPreviews",
            "ShowResultsInLinkPreviews = @showResultsInLinkPreviews",
            "@showResultsInLinkPreviews",
            backup.ShowResultsInLinkPreviews ?? true,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "ShowCalendarInNav",
            "ShowCalendarInNav = @showCalendarInNav",
            "@showCalendarInNav",
            backup.ShowCalendarInNav ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultRaceDateOffset",
            "DefaultRaceDateOffset = @defaultRaceDateOffset",
            "@defaultRaceDateOffset",
            backup.DefaultRaceDateOffset ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "EnableHandicapScoring",
            "EnableHandicapScoring = @enableHandicapScoring",
            "@enableHandicapScoring",
            backup.EnableHandicapScoring,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultScoringSystemId",
            "DefaultScoringSystemId = @defaultScoringSystemId",
            "@defaultScoringSystemId",
            defaultScoringSystemId ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultHandicapSystemId",
            "DefaultHandicapSystemId = @defaultHandicapSystemId",
            "@defaultHandicapSystemId",
            defaultHandicapSystemId ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "EnableAlternativeSailNumbers",
            "EnableAlternativeSailNumbers = @enableAlternativeSailNumbers",
            "@enableAlternativeSailNumbers",
            backup.EnableAlternativeSailNumbers ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "EnableCustomCompetitorFields",
            "EnableCustomCompetitorFields = @enableCustomCompetitorFields",
            "@enableCustomCompetitorFields",
            backup.EnableCustomCompetitorFields,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultSeriesResultsTemplateId",
            "DefaultSeriesResultsTemplateId = @defaultSeriesResultsTemplateId",
            "@defaultSeriesResultsTemplateId",
            MapTemplateId(backup, backup.DefaultSeriesResultsTemplateId) ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultRegattaSeriesResultsTemplateId",
            "DefaultRegattaSeriesResultsTemplateId = @defaultRegattaSeriesResultsTemplateId",
            "@defaultRegattaSeriesResultsTemplateId",
            MapTemplateId(backup, backup.DefaultRegattaSeriesResultsTemplateId) ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);

        await AddAssignmentIfColumnExistsAsync(
            assignments,
            parameters,
            "DefaultSummarySeriesResultsTemplateId",
            "DefaultSummarySeriesResultsTemplateId = @defaultSummarySeriesResultsTemplateId",
            "@defaultSummarySeriesResultsTemplateId",
            MapTemplateId(backup, backup.DefaultSummarySeriesResultsTemplateId) ?? (object)DBNull.Value,
            cancellationToken).ConfigureAwait(false);
    }

    private static void AddAssignment(
        List<string> assignments,
        List<(string Name, object Value)> parameters,
        string assignment,
        string parameterName,
        object value)
    {
        assignments.Add(assignment);
        parameters.Add((parameterName, value));
    }

    private async Task AddAssignmentIfColumnExistsAsync(
        List<string> assignments,
        List<(string Name, object Value)> parameters,
        string columnName,
        string assignment,
        string parameterName,
        object value,
        CancellationToken cancellationToken)
    {
        if (!await ClubColumnExistsAsync(columnName, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        AddAssignment(assignments, parameters, assignment, parameterName, value);
    }

    private async Task<bool> ClubColumnExistsAsync(string columnName, CancellationToken cancellationToken)
    {
        if (!IsRelationalProvider)
        {
            return true;
        }

        await EnsureDatabaseConnectionOpenAsync(cancellationToken).ConfigureAwait(false);

        var command = CreateDbCommand();
        command.CommandText = "SELECT CASE WHEN EXISTS (SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'Clubs' AND COLUMN_NAME = @columnName) THEN 1 ELSE 0 END";
        command.Parameters.Add(CreateDbParameter(command, "@columnName", columnName));

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(result) == 1;
    }

    private async Task<ClubBackupSnapshot?> LoadClubBackupSnapshotAsync(Guid clubId, CancellationToken cancellationToken)
    {
        if (!IsRelationalProvider)
        {
            return await LoadClubBackupSnapshotFromContextAsync(clubId, cancellationToken).ConfigureAwait(false);
        }

        var requestedColumns = await BuildClubBackupSnapshotColumnsAsync(cancellationToken).ConfigureAwait(false);

        await EnsureDatabaseConnectionOpenAsync(cancellationToken).ConfigureAwait(false);

        var command = CreateDbCommand();
        command.CommandText = $"SELECT {string.Join(", ", requestedColumns)} FROM Clubs WHERE Id = @clubId";
        command.Parameters.Add(CreateDbParameter(command, "@clubId", clubId));

        using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var snapshot = CreateClubBackupSnapshot(reader);
        ApplyOptionalClubBackupSnapshotValues(snapshot, requestedColumns, reader);
        return snapshot;
    }

    private async Task<ClubBackupSnapshot?> LoadClubBackupSnapshotFromContextAsync(
        Guid clubId,
        CancellationToken cancellationToken)
    {
        var club = await _dbContext.Clubs
            .Where(c => c.Id == clubId)
            .AsNoTracking()
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (club == null)
        {
            return null;
        }

        return new ClubBackupSnapshot
        {
            Id = club.Id,
            Name = club.Name,
            Initials = club.Initials,
            Description = club.Description,
            HomePageDescription = club.HomePageDescription,
            IsHidden = club.IsHidden,
            ShowClubInResults = club.ShowClubInResults,
            ShowResultsInLinkPreviews = club.ShowResultsInLinkPreviews,
            ShowCalendarInNav = club.ShowCalendarInNav,
            Url = club.Url,
            Locale = club.Locale,
            DefaultDateFormat = club.DefaultDateFormat,
            DefaultRaceDateOffset = club.DefaultRaceDateOffset,
            StatisticsDescription = club.StatisticsDescription,
            LogoFileId = club.LogoFileId,
            EnableHandicapScoring = club.EnableHandicapScoring,
            DefaultScoringSystemId = club.DefaultScoringSystemId,
            DefaultHandicapSystemId = club.DefaultHandicapSystemId,
            EnableAlternativeSailNumbers = club.EnableAlternativeSailNumbers,
            DefaultSeriesResultsTemplateId = club.DefaultSeriesResultsTemplateId,
            DefaultRegattaSeriesResultsTemplateId = club.DefaultRegattaSeriesResultsTemplateId,
            DefaultSummarySeriesResultsTemplateId = club.DefaultSummarySeriesResultsTemplateId
        };
    }

    private async Task<List<string>> BuildClubBackupSnapshotColumnsAsync(CancellationToken cancellationToken)
    {
        var requestedColumns = new List<string>
        {
            "Id",
            "Name",
            "Initials",
            "Description",
            "HomePageDescription",
            "IsHidden",
            "Url",
            "Locale",
            "StatisticsDescription",
            "LogoFileId"
        };

        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultDateFormat", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "ShowClubInResults", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "ShowResultsInLinkPreviews", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "ShowCalendarInNav", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultRaceDateOffset", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "EnableHandicapScoring", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultScoringSystemId", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultHandicapSystemId", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "EnableAlternativeSailNumbers", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultSeriesResultsTemplateId", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultRegattaSeriesResultsTemplateId", cancellationToken).ConfigureAwait(false);
        await AddClubBackupSnapshotColumnIfExistsAsync(requestedColumns, "DefaultSummarySeriesResultsTemplateId", cancellationToken).ConfigureAwait(false);

        return requestedColumns;
    }

    private async Task AddClubBackupSnapshotColumnIfExistsAsync(
        List<string> requestedColumns,
        string columnName,
        CancellationToken cancellationToken)
    {
        if (!await ClubColumnExistsAsync(columnName, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        requestedColumns.Add(columnName);
    }

    private static ClubBackupSnapshot CreateClubBackupSnapshot(DbDataReader reader)
    {
        var ordinal = reader.GetOrdinal("Id");
        return new ClubBackupSnapshot
        {
            Id = reader.GetGuid(ordinal),
            Name = ReadOptionalString(reader, reader.GetOrdinal("Name")),
            Initials = ReadOptionalString(reader, reader.GetOrdinal("Initials")),
            Description = ReadOptionalString(reader, reader.GetOrdinal("Description")),
            HomePageDescription = ReadOptionalString(reader, reader.GetOrdinal("HomePageDescription")),
            IsHidden = reader.GetBoolean(reader.GetOrdinal("IsHidden")),
            Url = ReadOptionalString(reader, reader.GetOrdinal("Url")),
            Locale = ReadOptionalString(reader, reader.GetOrdinal("Locale")),
            StatisticsDescription = ReadOptionalString(reader, reader.GetOrdinal("StatisticsDescription")),
            LogoFileId = ReadOptionalGuid(reader, reader.GetOrdinal("LogoFileId"))
        };
    }

    private static void ApplyOptionalClubBackupSnapshotValues(
        ClubBackupSnapshot snapshot,
        IReadOnlyCollection<string> requestedColumns,
        DbDataReader reader)
    {
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultDateFormat",
            (s, value) => s.DefaultDateFormat = value,
            ReadOptionalString);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "ShowClubInResults",
            (s, value) => s.ShowClubInResults = value,
            ReadOptionalBoolean);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "ShowResultsInLinkPreviews",
            (s, value) => s.ShowResultsInLinkPreviews = value,
            ReadOptionalBoolean);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "ShowCalendarInNav",
            (s, value) => s.ShowCalendarInNav = value,
            ReadOptionalBoolean);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultRaceDateOffset",
            (s, value) => s.DefaultRaceDateOffset = value,
            ReadOptionalInt32);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "EnableHandicapScoring",
            (s, value) => s.EnableHandicapScoring = value,
            (r, ordinal) => r.GetBoolean(ordinal));
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultScoringSystemId",
            (s, value) => s.DefaultScoringSystemId = value,
            ReadOptionalGuid);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultHandicapSystemId",
            (s, value) => s.DefaultHandicapSystemId = value,
            ReadOptionalGuid);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "EnableAlternativeSailNumbers",
            (s, value) => s.EnableAlternativeSailNumbers = value,
            ReadOptionalBoolean);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultSeriesResultsTemplateId",
            (s, value) => s.DefaultSeriesResultsTemplateId = value,
            ReadOptionalGuid);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultRegattaSeriesResultsTemplateId",
            (s, value) => s.DefaultRegattaSeriesResultsTemplateId = value,
            ReadOptionalGuid);
        ApplyOptionalSnapshotValue(
            snapshot,
            requestedColumns,
            reader,
            "DefaultSummarySeriesResultsTemplateId",
            (s, value) => s.DefaultSummarySeriesResultsTemplateId = value,
            ReadOptionalGuid);
    }

    private static void ApplyOptionalSnapshotValue<T>(
        ClubBackupSnapshot snapshot,
        IReadOnlyCollection<string> requestedColumns,
        DbDataReader reader,
        string columnName,
        Action<ClubBackupSnapshot, T> applyValue,
        Func<DbDataReader, int, T> readValue)
    {
        if (!requestedColumns.Contains(columnName, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        var ordinal = reader.GetOrdinal(columnName);
        applyValue(snapshot, readValue(reader, ordinal));
    }

    private static string ReadOptionalString(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private static bool? ReadOptionalBoolean(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetBoolean(ordinal);
    }

    private static int? ReadOptionalInt32(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }

    private static Guid? ReadOptionalGuid(DbDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetGuid(ordinal);
    }

    private async Task EnsureDatabaseConnectionOpenAsync(CancellationToken cancellationToken)
    {
        var connection = _dbContext.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private DbCommand CreateDbCommand()
    {
        var command = _dbContext.Database.GetDbConnection().CreateCommand();
        var currentTransaction = _dbContext.Database.CurrentTransaction;
        if (currentTransaction != null)
        {
            command.Transaction = currentTransaction.GetDbTransaction();
        }

        return command;
    }

    private DbParameter CreateDbParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value ?? DBNull.Value;
        return parameter;
    }

    private async Task SetClubLogoFileIdAsync(Guid clubId, Guid logoFileId, CancellationToken cancellationToken)
    {
        if (!IsRelationalProvider)
        {
            var club = await _dbContext.Clubs.FirstOrDefaultAsync(c => c.Id == clubId, cancellationToken).ConfigureAwait(false);
            if (club != null)
            {
                club.LogoFileId = logoFileId;
            }

            return;
        }

        if (!await ClubColumnExistsAsync("LogoFileId", cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await EnsureDatabaseConnectionOpenAsync(cancellationToken).ConfigureAwait(false);
        var command = CreateDbCommand();
        command.CommandText = "UPDATE Clubs SET LogoFileId = @logoFileId WHERE Id = @clubId";
        command.Parameters.Add(CreateDbParameter(command, "@clubId", clubId));
        command.Parameters.Add(CreateDbParameter(command, "@logoFileId", logoFileId));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // A handicap system is the club's own (restored, so mapped) or shared (its id stands).
    private void RestoreClassHandicaps(ClubBackupData backup)
    {
        foreach (var handicap in backup.ClassHandicaps ?? Enumerable.Empty<ClassHandicapBackup>())
        {
            var boatClassId = GetNewGuidIfExists(handicap.BoatClassId);
            if (!boatClassId.HasValue)
            {
                continue;
            }
            _dbContext.ClassHandicaps.Add(new Db.ClassHandicap
            {
                Id = GetNewGuid(handicap.Id),
                BoatClassId = boatClassId.Value,
                HandicapSystemId = GetNewOrOldGuid(handicap.HandicapSystemId).Value,
                Value = handicap.Value,
                EffectiveFrom = handicap.EffectiveFrom,
                EffectiveTo = handicap.EffectiveTo,
                Notes = handicap.Notes
            });
        }
    }

    private void RestoreCompetitorFields(ClubBackupData backup, Guid targetClubId)
    {
        if (!ReplacesClubSetup(backup))
        {
            return;
        }
        foreach (var definition in backup.CompetitorFieldDefinitions)
        {
            _dbContext.CompetitorFieldDefinitions.Add(new Db.CompetitorFieldDefinition
            {
                Id = GetNewGuid(definition.Id),
                ClubId = targetClubId,
                Name = definition.Name,
                DisplayHeader = definition.DisplayHeader,
                DataType = definition.DataType,
                DisplayOrder = definition.DisplayOrder,
                IsActive = definition.IsActive,
                HighlyVisible = definition.HighlyVisible
            });
        }

        // A value whose competitor or field definition isn't in the backup is skipped.
        foreach (var value in backup.CompetitorFieldValues ?? Enumerable.Empty<CompetitorFieldValueBackup>())
        {
            var competitorId = GetNewGuidIfExists(value.CompetitorId);
            var definitionId = GetNewGuidIfExists(value.FieldDefinitionId);
            if (!competitorId.HasValue || !definitionId.HasValue)
            {
                continue;
            }
            _dbContext.CompetitorFieldValues.Add(new Db.CompetitorFieldValue
            {
                Id = GetNewGuid(value.Id),
                CompetitorId = competitorId.Value,
                FieldDefinitionId = definitionId.Value,
                Value = value.Value,
                EffectiveFrom = value.EffectiveFrom,
                EffectiveTo = value.EffectiveTo,
                Notes = value.Notes
            });
        }
    }

    private void RestoreSeriesResultsTemplates(ClubBackupData backup, Guid targetClubId)
    {
        if (!ReplacesClubSetup(backup))
        {
            return;
        }
        foreach (var template in backup.SeriesResultsTemplates)
        {
            var dbTemplate = new Db.SeriesResultsTemplate
            {
                Id = GetNewGuid(template.Id),
                ClubId = targetClubId,
                Name = template.Name,
                SailNumberVisibility = template.SailNumberVisibility,
                SailNumberHeader = template.SailNumberHeader,
                AlternativeSailNumberVisibility = template.AlternativeSailNumberVisibility,
                AlternativeSailNumberHeader = template.AlternativeSailNumberHeader,
                CompetitorNameVisibility = template.CompetitorNameVisibility,
                CompetitorNameHeader = template.CompetitorNameHeader,
                BoatNameVisibility = template.BoatNameVisibility,
                BoatNameHeader = template.BoatNameHeader,
                CompetitorClubVisibility = template.CompetitorClubVisibility,
                CompetitorClubHeader = template.CompetitorClubHeader,
                TotalHeader = template.TotalHeader,
                ShowPreDiscardTotal = template.ShowPreDiscardTotal,
                ShowClubLogo = template.ShowClubLogo,
                PreDiscardTotalVisibility = template.PreDiscardTotalVisibility,
                ParticipationVisibility = template.ParticipationVisibility,
                HighlightTopThree = template.HighlightTopThree,
                ColumnSeparators = template.ColumnSeparators,
                RaceColumnsVisibility = template.RaceColumnsVisibility,
                TotalsSeparator = template.TotalsSeparator,
                ShowWeather = template.ShowWeather,
                DiscardStrikethrough = template.DiscardStrikethrough,
                DiscardFaded = template.DiscardFaded,
                CustomFields = [],
                ScoreCodes = []
            };
            foreach (var field in template.CustomFields ?? [])
            {
                var definitionId = GetNewGuidIfExists(field.FieldDefinitionId);
                if (!definitionId.HasValue)
                {
                    continue;
                }
                dbTemplate.CustomFields.Add(new Db.SeriesResultsTemplateCustomField
                {
                    Id = GetNewGuid(field.Id),
                    SeriesResultsTemplateId = dbTemplate.Id,
                    FieldDefinitionId = definitionId.Value,
                    Visibility = field.Visibility,
                    DisplayOrder = field.DisplayOrder
                });
            }
            foreach (var code in template.ScoreCodes ?? [])
            {
                dbTemplate.ScoreCodes.Add(new Db.SeriesResultsTemplateScoreCode
                {
                    Id = GetNewGuid(code.Id),
                    SeriesResultsTemplateId = dbTemplate.Id,
                    Code = code.Code,
                    Display = code.Display,
                    Faded = code.Faded
                });
            }
            _dbContext.SeriesResultsTemplates.Add(dbTemplate);
        }
    }

    private void RestoreBoatClasses(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var bc in backup.BoatClasses ?? Enumerable.Empty<BoatClassBackup>())
        {
            var dbBc = new Db.BoatClass
            {
                Id = GetNewGuid(bc.Id),
                ClubId = targetClubId,
                Name = bc.Name,
                Description = bc.Description
            };
            _dbContext.BoatClasses.Add(dbBc);
        }
    }

    private void RestoreSeasons(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var season in backup.Seasons ?? Enumerable.Empty<SeasonBackup>())
        {
            var dbSeason = new Db.Season
            {
                Id = GetNewGuid(season.Id),
                ClubId = targetClubId,
                Name = season.Name,
                UrlName = season.UrlName,
                Start = season.Start,
                End = season.End
            };
            _dbContext.Seasons.Add(dbSeason);
        }
    }

    private Guid? RestoreScoringSystems(ClubBackupData backup, Guid targetClubId)
    {
        Guid? defaultScoringSystemId = null;

        foreach (var ss in backup.ScoringSystems ?? Enumerable.Empty<ScoringSystemBackup>())
        {
            var dbSs = new Db.ScoringSystem
            {
                Id = GetNewGuid(ss.Id),
                ClubId = targetClubId,
                Name = ss.Name,
                DiscardPattern = ss.DiscardPattern,
                ParticipationPercent = ss.ParticipationPercent,
                IsSiteDefault = ss.IsSiteDefault,
                CalculatorType = ss.CalculatorType,
                Settings = ss.Settings,
                DiscardMethod = ss.DiscardMethod
            };

            if (ss.Name == backup.DefaultScoringSystemName)
            {
                defaultScoringSystemId = dbSs.Id;
            }

            _dbContext.ScoringSystems.Add(dbSs);
            RestoreScoreCodes(ss, dbSs.Id);
            RestoreScoreCodeGroups(ss, dbSs.Id);
        }

        return defaultScoringSystemId;
    }

    private Guid? RestoreHandicapSystems(ClubBackupData backup, Guid targetClubId)
    {
        Guid? defaultHandicapSystemId = null;

        foreach (var hs in backup.HandicapSystems ?? Enumerable.Empty<HandicapSystemBackup>())
        {
            var dbHs = new Db.HandicapSystem
            {
                Id = GetNewGuid(hs.Id),
                ClubId = targetClubId,
                Name = hs.Name,
                SystemType = hs.SystemType,
                Description = hs.Description,
                PhrfTotA = hs.PhrfTotA,
                PhrfTotB = hs.PhrfTotB
            };

            if (hs.Name == backup.DefaultHandicapSystemName)
            {
                defaultHandicapSystemId = dbHs.Id;
            }

            _dbContext.HandicapSystems.Add(dbHs);
        }

        return defaultHandicapSystemId;
    }

    private void RestoreScoreCodes(ScoringSystemBackup ss, Guid scoringSystemId)
    {
        foreach (var sc in ss.ScoreCodes ?? Enumerable.Empty<ScoreCodeBackup>())
        {
            var dbSc = new Db.ScoreCode
            {
                Id = GetNewGuid(sc.Id),
                ScoringSystemId = scoringSystemId,
                Name = sc.Name,
                Description = sc.Description,
                Formula = sc.Formula,
                FormulaValueDecimal = sc.FormulaValueDecimal ?? sc.FormulaValue,
                ScoreLike = sc.ScoreLike,
                Discardable = sc.Discardable,
                CameToStart = sc.CameToStart,
                Started = sc.Started,
                Finished = sc.Finished,
                PreserveResult = sc.PreserveResult,
                AdjustOtherScores = sc.AdjustOtherScores,
                CountAsParticipation = sc.CountAsParticipation,
                IncludeInAverage = sc.IncludeInAverage
            };
            _dbContext.ScoreCodes.Add(dbSc);
        }
    }

    private void RestoreScoreCodeGroups(ScoringSystemBackup ss, Guid scoringSystemId)
    {
        foreach (var group in ss.ScoreCodeGroups ?? Enumerable.Empty<ScoreCodeGroupBackup>())
        {
            var dbGroup = new Db.ScoreCodeGroup(
                GetNewGuid(group.Id),
                scoringSystemId,
                group.Name,
                (int)group.LimitationType,
                group.LimitationValue,
                group.UseNonDiscardedRaces,
                group.OverageCodeName,
                (int)group.OverageSelectionMethod);
            foreach (var codeName in (group.Codes ?? Enumerable.Empty<string>()).Distinct())
            {
                dbGroup.Codes.Add(new Db.ScoreCodeGroupCode
                {
                    ScoreCodeGroupId = dbGroup.Id,
                    CodeName = codeName
                });
            }
            _dbContext.ScoreCodeGroups.Add(dbGroup);
        }
    }

    // Runs after scoring systems are saved. A default that is not one of the restored
    // systems is kept only if it exists here as a site-wide system.
    private async Task UpdateSeasonDefaultScoringSystemsAsync(ClubBackupData backup, CancellationToken cancellationToken = default)
    {
        foreach (var season in backup.Seasons ?? Enumerable.Empty<SeasonBackup>())
        {
            if (!season.DefaultScoringSystemId.HasValue) continue;

            var newSeasonId = GetNewGuidIfExists(season.Id);
            if (!newSeasonId.HasValue) continue;

            var systemId = GetNewGuidIfExists(season.DefaultScoringSystemId.Value);
            if (!systemId.HasValue
                && await _dbContext.ScoringSystems
                    .AnyAsync(s => s.Id == season.DefaultScoringSystemId.Value && s.ClubId == null, cancellationToken)
                    .ConfigureAwait(false))
            {
                systemId = season.DefaultScoringSystemId.Value;
            }
            if (!systemId.HasValue) continue;

            var dbSeason = await _dbContext.Seasons.FindAsync([newSeasonId.Value], cancellationToken).ConfigureAwait(false);
            if (dbSeason != null)
            {
                dbSeason.DefaultScoringSystemId = systemId;
            }
        }
    }

    private async Task UpdateScoringSystemParentReferencesAsync(ClubBackupData backup, CancellationToken cancellationToken = default)
    {
        foreach (var ss in backup.ScoringSystems ?? Enumerable.Empty<ScoringSystemBackup>())
        {
            if (!ss.ParentSystemId.HasValue) continue;

            var newId = GetNewGuidIfExists(ss.Id);
            var newParentId = GetNewOrOldGuid(ss.ParentSystemId.Value);

            if (newId.HasValue && newParentId.HasValue)
            {
                var dbSs = await _dbContext.ScoringSystems.FindAsync([newId.Value], cancellationToken).ConfigureAwait(false);
                if (dbSs != null)
                {
                    dbSs.ParentSystemId = newParentId.Value;
                }
            }
        }
    }

    private void RestoreFleets(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var fleet in backup.Fleets ?? Enumerable.Empty<FleetBackup>())
        {
            var dbFleet = new Db.Fleet
            {
                Id = GetNewGuid(fleet.Id),
                ClubId = targetClubId,
                Name = fleet.Name,
                ShortName = fleet.ShortName,
                NickName = fleet.NickName,
                Description = fleet.Description,
                IsHidden = fleet.IsHidden ?? false,
                IsActive = fleet.IsActive,
                FleetType = fleet.FleetType
            };
            _dbContext.Fleets.Add(dbFleet);
            RestoreFleetBoatClasses(fleet, dbFleet.Id);
        }
    }

    private void RestoreFleetBoatClasses(FleetBackup fleet, Guid fleetId)
    {
        foreach (var bcId in fleet.BoatClassIds ?? Enumerable.Empty<Guid>())
        {
            var newBcId = GetNewGuidIfExists(bcId);
            if (newBcId.HasValue)
            {
                var fbc = new Db.FleetBoatClass
                {
                    FleetId = fleetId,
                    BoatClassId = newBcId.Value
                };
                _dbContext.FleetBoatClasses.Add(fbc);
            }
        }
    }

    private void RestoreCompetitors(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var comp in backup.Competitors ?? Enumerable.Empty<CompetitorBackup>())
        {
            var newBoatClassId = GetNewGuidIfExists(comp.BoatClassId);
            var dbComp = new Db.Competitor
            {
                Id = GetNewGuid(comp.Id),
                ClubId = targetClubId,
                Name = comp.Name,
                SailNumber = comp.SailNumber,
                AlternativeSailNumber = comp.AlternativeSailNumber,
                BoatName = comp.BoatName,
                HomeClubName = comp.HomeClubName,
                Notes = comp.Notes,
                IsActive = comp.IsActive,
                BoatClassId = newBoatClassId ?? Guid.Empty,
                UrlName = comp.UrlName,
                UrlId = comp.UrlId,
                Created = comp.Created
            };
            _dbContext.Competitors.Add(dbComp);
            RestoreCompetitorFleets(comp, dbComp.Id);
        }
    }

    private void RestoreCompetitorHandicaps(ClubBackupData backup)
    {
        foreach (var handicap in backup.CompetitorHandicaps ?? Enumerable.Empty<CompetitorHandicapBackup>())
        {
            var newCompetitorId = GetNewGuidIfExists(handicap.CompetitorId);
            var mappedHandicapSystemId = GetNewOrOldGuid(handicap.HandicapSystemId);

            if (!newCompetitorId.HasValue || !mappedHandicapSystemId.HasValue)
            {
                continue;
            }

            var dbCompetitorHandicap = new Db.CompetitorHandicap
            {
                Id = GetNewGuid(handicap.Id),
                CompetitorId = newCompetitorId.Value,
                HandicapSystemId = mappedHandicapSystemId.Value,
                Value = handicap.Value,
                EffectiveFrom = handicap.EffectiveFrom,
                EffectiveTo = handicap.EffectiveTo,
                Notes = handicap.Notes
            };

            _dbContext.CompetitorHandicaps.Add(dbCompetitorHandicap);
        }
    }

    private void RestoreCompetitorFleets(CompetitorBackup comp, Guid competitorId)
    {
        foreach (var fleetId in comp.FleetIds ?? Enumerable.Empty<Guid>())
        {
            var newFleetId = GetNewGuidIfExists(fleetId);
            if (newFleetId.HasValue)
            {
                var cf = new Db.CompetitorFleet
                {
                    CompetitorId = competitorId,
                    FleetId = newFleetId.Value
                };
                _dbContext.CompetitorFleets.Add(cf);
            }
        }
    }

    private async Task RestoreSeriesAsync(ClubBackupData backup, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        foreach (var series in backup.Series ?? Enumerable.Empty<SeriesBackup>())
        {
            var newSeasonId = series.SeasonId.HasValue ? GetNewGuidIfExists(series.SeasonId.Value) : null;
            var newScoringId = series.ScoringSystemId.HasValue ? GetNewGuidIfExists(series.ScoringSystemId.Value) : null;
            var newHandicapId = series.HandicapSystemId.HasValue ? GetNewOrOldGuid(series.HandicapSystemId.Value) : null;

            var dbSeries = new Db.Series
            {
                Id = GetNewGuid(series.Id),
                ClubId = targetClubId,
                Name = series.Name,
                UrlName = series.UrlName,
                Description = series.Description,
                Type = (Db.SeriesType?)(int?)series.Type,
                IsImportantSeries = series.IsImportantSeries,
                ResultsLocked = series.ResultsLocked,
                UpdatedDate = series.UpdatedDate,
                UpdatedBy = series.UpdatedBy,
                ScoringSystemId = newScoringId,
                HandicapSystemId = newHandicapId,
                TrendOption = series.TrendOption,
                FleetId = series.FleetId.HasValue ? GetNewGuidIfExists(series.FleetId.Value) : null,
                PreferAlternativeSailNumbers = series.PreferAlternativeSailNumbers,
                ExcludeFromCompetitorStats = series.ExcludeFromCompetitorStats,
                HideDncDiscards = series.HideDncDiscards,
                SummaryRollupMode = series.SummaryRollupMode
                    ?? (series.ChildrenSeriesAsSingleRace == true
                        ? SummaryRollupMode.ChildRankAsRace
                        : SummaryRollupMode.ChildRaces),
                IncludeUnrankedChildScores = series.IncludeUnrankedChildScores,
                RaceCount = series.RaceCount,
                DateRestricted = series.DateRestricted,
                EnforcedStartDate = series.EnforcedStartDate,
                EnforcedEndDate = series.EnforcedEndDate,
                StartDate = series.StartDate,
                EndDate = series.EndDate,
                SeriesResultsTemplateId = MapTemplateId(backup, series.SeriesResultsTemplateId)
            };

            if (newSeasonId.HasValue)
            {
                var season = await _dbContext.Seasons.FindAsync([newSeasonId.Value], cancellationToken).ConfigureAwait(false);
                dbSeries.Season = season;
            }

            _dbContext.Series.Add(dbSeries);
        }
    }

    private void RestoreSeriesLinks(ClubBackupData backup)
    {
        foreach (var series in backup.Series ?? Enumerable.Empty<SeriesBackup>())
        {
            var newSeriesId = GetNewGuidIfExists(series.Id);
            if (!newSeriesId.HasValue) continue;

            foreach (var childId in series.ChildrenSeriesIds ?? Enumerable.Empty<Guid>())
            {
                var newChildId = GetNewGuidIfExists(childId);
                if (newChildId.HasValue)
                {
                    var link = new Db.SeriesToSeriesLink
                    {
                        ParentSeriesId = newSeriesId.Value,
                        ChildSeriesId = newChildId.Value
                    };
                    _dbContext.SeriesToSeriesLinks.Add(link);
                }
            }
        }
    }

    private void RestoreRaceSets(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var raceSet in backup.RaceSets ?? Enumerable.Empty<RaceSetBackup>())
        {
            var newSeriesId = GetNewGuidIfExists(raceSet.SeriesId);
            if (!newSeriesId.HasValue) continue;

            _dbContext.RaceSets.Add(new Db.RaceSet
            {
                Id = GetNewGuid(raceSet.Id),
                ClubId = targetClubId,
                SeriesId = newSeriesId.Value,
                Number = raceSet.Number,
                Name = raceSet.Name,
                Settings = raceSet.Settings,
                UpdatedDate = raceSet.UpdatedDate,
                UpdatedBy = raceSet.UpdatedBy
            });
        }
    }

    private async Task RestoreRacesAsync(ClubBackupData backup, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        foreach (var race in backup.Races ?? Enumerable.Empty<RaceBackup>())
        {
            var dbRace = await CreateRaceEntityAsync(race, targetClubId, cancellationToken).ConfigureAwait(false);
            _dbContext.Races.Add(dbRace);
            RestoreScores(race, dbRace.Id);
            RestoreEntries(race, dbRace.Id);
            RestoreSeriesRaceLinks(race, dbRace.Id);
        }
    }

    private async Task<Db.Race> CreateRaceEntityAsync(RaceBackup race, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        var newFleetId = race.FleetId.HasValue ? GetNewGuidIfExists(race.FleetId.Value) : null;

        var dbRace = new Db.Race
        {
            Id = GetNewGuid(race.Id),
            ClubId = targetClubId,
            Name = race.Name,
            Date = race.Date,
            State = race.State,
            Order = race.Order,
            Description = race.Description,
            TrackingUrl = race.TrackingUrl,
            UpdatedDate = race.UpdatedDate,
            UpdatedBy = race.UpdatedBy,
            StartTime = race.StartTime,
            TrackTimes = race.TrackTimes,
            CourseDistance = race.CourseDistance,
            PhrfTotB = race.PhrfTotB
        };

        // A start whose RaceSet isn't in the backup restores as an ordinary race.
        var newRaceSetId = race.RaceSetId.HasValue ? GetNewGuidIfExists(race.RaceSetId.Value) : null;
        if (newRaceSetId.HasValue)
        {
            dbRace.RaceSetId = newRaceSetId;
            dbRace.StartName = race.StartName;
            dbRace.StartRank = race.StartRank;
        }
        dbRace.Flight = race.Flight;

        if (newFleetId.HasValue)
        {
            var fleet = await _dbContext.Fleets.FindAsync([newFleetId.Value], cancellationToken).ConfigureAwait(false);
            dbRace.Fleet = fleet;
        }

        if (race.Weather != null)
        {
            dbRace.Weather = CreateWeatherEntity(race.Weather);
        }

        return dbRace;
    }

    private static Db.Weather CreateWeatherEntity(WeatherBackup weather)
    {
        return new Db.Weather
        {
            Id = Guid.NewGuid(),
            Description = weather.Description,
            Icon = weather.Icon,
            TemperatureString = weather.TemperatureString,
            TemperatureDegreesKelvin = weather.TemperatureDegreesKelvin,
            WindSpeedString = weather.WindSpeedString,
            WindSpeedMeterPerSecond = weather.WindSpeedMeterPerSecond,
            WindDirectionString = weather.WindDirectionString,
            WindDirectionDegrees = weather.WindDirectionDegrees,
            WindGustString = weather.WindGustString,
            WindGustMeterPerSecond = weather.WindGustMeterPerSecond,
            Humidity = weather.Humidity,
            CloudCoverPercent = weather.CloudCoverPercent,
            CreatedDate = weather.CreatedDate
        };
    }

    private void RestoreScores(RaceBackup race, Guid raceId)
    {
        foreach (var score in race.Scores ?? Enumerable.Empty<ScoreBackup>())
        {
            var newCompId = GetNewGuidIfExists(score.CompetitorId);
            if (!newCompId.HasValue) continue;

            var dbScore = new Db.Score
            {
                Id = GetNewGuid(score.Id),
                CompetitorId = newCompId.Value,
                RaceId = raceId,
                Place = score.Place,
                Code = score.Code,
                CodePoints = score.CodePoints,
                RaceSetPlace = score.RaceSetPlace,
                FinishTime = score.FinishTime,
                ElapsedTime = score.ElapsedTime
            };
            _dbContext.Scores.Add(dbScore);
        }
    }

    private void RestoreEntries(RaceBackup race, Guid raceId)
    {
        foreach (var entry in race.Entries ?? Enumerable.Empty<RaceEntryBackup>())
        {
            var newCompId = GetNewGuidIfExists(entry.CompetitorId);
            if (!newCompId.HasValue) continue;

            _dbContext.RaceEntries.Add(new Db.RaceEntry
            {
                Id = Guid.NewGuid(),
                RaceId = raceId,
                CompetitorId = newCompId.Value,
                Order = entry.Order,
                Reason = entry.Reason
            });
        }
    }

    // Team racing, after races, regattas and competitors have their new ids: each regatta's
    // teams with the boats in the backup, then each race's teams. A team whose regatta isn't
    // in the backup is left out, and so are its races' sides.
    private void RestoreTeams(ClubBackupData backup, Guid targetClubId)
    {
        var restored = new HashSet<Guid>();
        foreach (var team in backup.Teams ?? Enumerable.Empty<TeamBackup>())
        {
            var newTeamId = RestoreTeam(team, targetClubId);
            if (newTeamId.HasValue)
            {
                restored.Add(newTeamId.Value);
            }
        }

        foreach (var stage in backup.TeamStages ?? Enumerable.Empty<TeamStageBackup>())
        {
            RestoreTeamStage(stage);
        }

        foreach (var race in backup.Races ?? Enumerable.Empty<RaceBackup>())
        {
            RestoreRaceTeams(race, restored);
        }
    }

    // The team with its boats and penalties; its new id, or null when its regatta isn't in the
    // backup.
    private Guid? RestoreTeam(TeamBackup team, Guid targetClubId)
    {
        var newRegattaId = GetNewGuidIfExists(team.RegattaId);
        if (!newRegattaId.HasValue) return null;

        var newTeamId = GetNewGuid(team.Id);
        _dbContext.Teams.Add(new Db.Team
        {
            Id = newTeamId,
            ClubId = targetClubId,
            RegattaId = newRegattaId.Value,
            Name = team.Name,
            ShortName = team.ShortName,
            Order = team.Order
        });
        foreach (var competitorId in (team.MemberCompetitorIds ?? Enumerable.Empty<Guid>()).Distinct())
        {
            var newCompetitorId = GetNewGuidIfExists(competitorId);
            if (!newCompetitorId.HasValue) continue;
            _dbContext.TeamMembers.Add(new Db.TeamMember
            {
                Id = Guid.NewGuid(),
                TeamId = newTeamId,
                CompetitorId = newCompetitorId.Value
            });
        }
        foreach (var penalty in team.Penalties ?? Enumerable.Empty<TeamPenaltyBackup>())
        {
            var newSeriesId = GetNewGuidIfExists(penalty.SeriesId);
            if (!newSeriesId.HasValue) continue;
            _dbContext.TeamPenalties.Add(new Db.TeamPenalty
            {
                Id = Guid.NewGuid(),
                SeriesId = newSeriesId.Value,
                TeamId = newTeamId,
                WinsDeducted = penalty.WinsDeducted,
                Reason = penalty.Reason
            });
        }
        return newTeamId;
    }

    private void RestoreTeamStage(TeamStageBackup stage)
    {
        var newSeriesId = GetNewGuidIfExists(stage.SeriesId);
        if (!newSeriesId.HasValue) return;
        _dbContext.TeamStages.Add(new Db.TeamStage
        {
            SeriesId = newSeriesId.Value,
            IsCompleted = stage.IsCompleted,
            CarryForwardFromSeriesId = stage.CarryForwardFromSeriesId.HasValue
                ? GetNewGuidIfExists(stage.CarryForwardFromSeriesId.Value)
                : null,
            DisplayOrder = stage.DisplayOrder
        });
    }

    // The race's sides, for the teams restored.
    private void RestoreRaceTeams(RaceBackup race, HashSet<Guid> restored)
    {
        var newRaceId = GetNewGuidIfExists(race.Id);
        if (!newRaceId.HasValue) return;
        foreach (var raceTeam in race.Teams ?? Enumerable.Empty<RaceTeamBackup>())
        {
            var newTeamId = GetNewGuidIfExists(raceTeam.TeamId);
            if (!newTeamId.HasValue || !restored.Contains(newTeamId.Value)) continue;
            _dbContext.RaceTeams.Add(new Db.RaceTeam
            {
                Id = Guid.NewGuid(),
                RaceId = newRaceId.Value,
                TeamId = newTeamId.Value,
                Side = raceTeam.Side
            });
        }
    }

    private void RestoreSeriesRaceLinks(RaceBackup race, Guid raceId)
    {
        foreach (var seriesId in race.SeriesIds ?? Enumerable.Empty<Guid>())
        {
            var newSeriesId = GetNewGuidIfExists(seriesId);
            if (newSeriesId.HasValue)
            {
                var sr = new Db.SeriesRace
                {
                    RaceId = raceId,
                    SeriesId = newSeriesId.Value
                };
                _dbContext.SeriesRaces.Add(sr);
            }
        }
    }

    private async Task RestoreRegattasAsync(ClubBackupData backup, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        foreach (var regatta in backup.Regattas ?? Enumerable.Empty<RegattaBackup>())
        {
            var dbRegatta = await CreateRegattaEntityAsync(regatta, targetClubId, cancellationToken).ConfigureAwait(false);
            _dbContext.Regattas.Add(dbRegatta);
            RestoreRegattaSeriesLinks(regatta, dbRegatta.Id);
            RestoreRegattaFleetLinks(regatta, dbRegatta.Id);
        }
    }

    private async Task<Db.Regatta> CreateRegattaEntityAsync(RegattaBackup regatta, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        var newSeasonId = regatta.SeasonId.HasValue ? GetNewGuidIfExists(regatta.SeasonId.Value) : null;
        var newScoringId = regatta.ScoringSystemId.HasValue ? GetNewGuidIfExists(regatta.ScoringSystemId.Value) : null;

        var dbRegatta = new Db.Regatta
        {
            Id = GetNewGuid(regatta.Id),
            ClubId = targetClubId,
            Name = regatta.Name,
            UrlName = regatta.UrlName,
            Description = regatta.Description,
            Url = regatta.Url,
            StartDate = regatta.StartDate,
            EndDate = regatta.EndDate,
            UpdatedDate = regatta.UpdatedDate,
            ScoringSystemId = newScoringId,
            PreferAlternateSailNumbers = regatta.PreferAlternateSailNumbers,
            HideFromFrontPage = regatta.HideFromFrontPage,
            HideFromClubHomePage = regatta.HideFromClubHomePage
        };

        if (newSeasonId.HasValue)
        {
            var season = await _dbContext.Seasons.FindAsync([newSeasonId.Value], cancellationToken).ConfigureAwait(false);
            dbRegatta.Season = season;
        }

        return dbRegatta;
    }

    private void RestoreRegattaSeriesLinks(RegattaBackup regatta, Guid regattaId)
    {
        foreach (var seriesId in regatta.SeriesIds ?? Enumerable.Empty<Guid>())
        {
            var newSeriesId = GetNewGuidIfExists(seriesId);
            if (newSeriesId.HasValue)
            {
                var rs = new Db.RegattaSeries
                {
                    RegattaId = regattaId,
                    SeriesId = newSeriesId.Value
                };
                _dbContext.RegattaSeries.Add(rs);
            }
        }
    }

    private void RestoreRegattaFleetLinks(RegattaBackup regatta, Guid regattaId)
    {
        foreach (var fleetId in regatta.FleetIds ?? Enumerable.Empty<Guid>())
        {
            var newFleetId = GetNewGuidIfExists(fleetId);
            if (newFleetId.HasValue)
            {
                var rf = new Db.RegattaFleet
                {
                    RegattaId = regattaId,
                    FleetId = newFleetId.Value
                };
                _dbContext.RegattaFleets.Add(rf);
            }
        }
    }

    private void RestoreAnnouncements(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var ann in backup.Announcements ?? Enumerable.Empty<AnnouncementBackup>())
        {
            var newRegattaId = ann.RegattaId.HasValue ? GetNewGuidIfExists(ann.RegattaId.Value) : null;

            var dbAnn = new Db.Announcement
            {
                Id = GetNewGuid(ann.Id),
                ClubId = targetClubId,
                RegattaId = newRegattaId,
                Content = ann.Content,
                CreatedDate = ann.CreatedDate,
                CreatedLocalDate = ann.CreatedLocalDate,
                CreatedBy = ann.CreatedBy,
                UpdatedDate = ann.UpdatedDate,
                UpdatedLocalDate = ann.UpdatedLocalDate,
                UpdatedBy = ann.UpdatedBy,
                ArchiveAfter = ann.ArchiveAfter,
                PreviousVersion = null,
                IsDeleted = false
            };
            _dbContext.Announcements.Add(dbAnn);
        }
    }

    private void RestoreDocuments(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var doc in backup.Documents ?? Enumerable.Empty<DocumentBackup>())
        {
            var newRegattaId = doc.RegattaId.HasValue ? GetNewGuidIfExists(doc.RegattaId.Value) : null;

            var dbDoc = new Db.Document
            {
                Id = GetNewGuid(doc.Id),
                ClubId = targetClubId,
                RegattaId = newRegattaId,
                Name = doc.Name,
                ContentType = doc.ContentType,
                FileContents = doc.FileContents,
                CreatedDate = doc.CreatedDate,
                CreatedLocalDate = doc.CreatedLocalDate,
                CreatedBy = doc.CreatedBy,
                PreviousVersion = null
            };
            _dbContext.Documents.Add(dbDoc);
        }
    }

    private async Task RestoreFilesAsync(ClubBackupData backup, Guid targetClubId, CancellationToken cancellationToken = default)
    {
        foreach (var file in backup.Files ?? Enumerable.Empty<FileBackup>())
        {
            var dbFile = new Db.File
            {
                Id = GetNewGuid(file.Id),
                FileContents = file.FileContents,
                Created = file.Created,
                ImportedTime = file.ImportedTime
            };
            _dbContext.Files.Add(dbFile);
        }

        if (backup.LogoFileId.HasValue)
        {
            var newLogoFileId = GetNewGuidIfExists(backup.LogoFileId.Value);
            if (newLogoFileId.HasValue)
            {
                await SetClubLogoFileIdAsync(targetClubId, newLogoFileId.Value, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private void RestoreClubSequences(ClubBackupData backup, Guid targetClubId)
    {
        foreach (var sequence in backup.ClubSequences ?? Enumerable.Empty<ClubSequenceBackup>())
        {
            var dbSequence = new Db.ClubSequence
            {
                Id = GetNewGuid(sequence.Id),
                ClubId = targetClubId,
                NextValue = sequence.NextValue,
                SequenceType = sequence.SequenceType,
                SequencePrefix = sequence.SequencePrefix,
                SequenceSuffix = sequence.SequenceSuffix
            };
            _dbContext.ClubSequences.Add(dbSequence);
        }
    }

    private void RestoreForwarders(ClubBackupData backup)
    {
        RestoreCompetitorForwarders(backup);
        RestoreRegattaForwarders(backup);
        RestoreSeriesForwarders(backup);
    }

    private void RestoreCompetitorForwarders(ClubBackupData backup)
    {
        foreach (var forwarder in backup.CompetitorForwarders ?? Enumerable.Empty<CompetitorForwarderBackup>())
        {
            var newCompetitorId = GetNewGuidIfExists(forwarder.CompetitorId);
            if (newCompetitorId.HasValue)
            {
                var dbForwarder = new Db.CompetitorForwarder
                {
                    Id = GetNewGuid(forwarder.Id),
                    OldClubInitials = forwarder.OldClubInitials,
                    OldCompetitorUrl = forwarder.OldCompetitorUrl,
                    CompetitorId = newCompetitorId.Value,
                    Created = forwarder.Created
                };
                _dbContext.CompetitorForwarders.Add(dbForwarder);
            }
        }
    }

    private void RestoreRegattaForwarders(ClubBackupData backup)
    {
        foreach (var forwarder in backup.RegattaForwarders ?? Enumerable.Empty<RegattaForwarderBackup>())
        {
            var newRegattaId = GetNewGuidIfExists(forwarder.RegattaId);
            if (newRegattaId.HasValue)
            {
                var dbForwarder = new Db.RegattaForwarder
                {
                    Id = GetNewGuid(forwarder.Id),
                    OldClubInitials = forwarder.OldClubInitials,
                    OldSeasonUrlName = forwarder.OldSeasonUrlName,
                    OldRegattaUrlName = forwarder.OldRegattaUrlName,
                    NewRegattaId = newRegattaId.Value,
                    Created = forwarder.Created
                };
                _dbContext.RegattaForwarders.Add(dbForwarder);
            }
        }
    }

    private void RestoreSeriesForwarders(ClubBackupData backup)
    {
        foreach (var forwarder in backup.SeriesForwarders ?? Enumerable.Empty<SeriesForwarderBackup>())
        {
            var newSeriesId = GetNewGuidIfExists(forwarder.SeriesId);
            if (newSeriesId.HasValue)
            {
                var dbForwarder = new Db.SeriesForwarder
                {
                    Id = GetNewGuid(forwarder.Id),
                    OldClubInitials = forwarder.OldClubInitials,
                    OldSeasonUrlName = forwarder.OldSeasonUrlName,
                    OldSeriesUrlName = forwarder.OldSeriesUrlName,
                    NewSeriesId = newSeriesId.Value,
                    Created = forwarder.Created
                };
                _dbContext.SeriesForwarders.Add(dbForwarder);
            }
        }
    }

    private void RestoreSeriesResults(ClubBackupData backup)
    {
        RestoreSeriesChartResults(backup);
        RestoreHistoricalResults(backup);
    }

    private void RestoreSeriesChartResults(ClubBackupData backup)
    {
        foreach (var chartResult in backup.SeriesChartResults ?? Enumerable.Empty<SeriesChartResultsBackup>())
        {
            var newSeriesId = GetNewGuidIfExists(chartResult.SeriesId);
            if (newSeriesId.HasValue)
            {
                var dbChartResult = new Db.SeriesChartResults
                {
                    Id = GetNewGuid(chartResult.Id),
                    SeriesId = newSeriesId.Value,
                    IsCurrent = chartResult.IsCurrent,
                    Results = chartResult.Results,
                    Created = chartResult.Created
                };
                _dbContext.SeriesChartResults.Add(dbChartResult);
            }
        }
    }

     private void RestoreHistoricalResults(ClubBackupData backup)
     {
         foreach (var historicalResult in backup.HistoricalResults ?? Enumerable.Empty<HistoricalResultsBackup>())
         {
             var newSeriesId = GetNewGuidIfExists(historicalResult.SeriesId);
             if (newSeriesId.HasValue)
             {
                 var dbHistoricalResult = new Db.HistoricalResults
                 {
                     Id = GetNewGuid(historicalResult.Id),
                     SeriesId = newSeriesId.Value,
                     IsCurrent = historicalResult.IsCurrent,
                    Results = ReplaceGuidsInJson(historicalResult.Results),
                     Created = historicalResult.Created
                 };
                 _dbContext.HistoricalResults.Add(dbHistoricalResult);
             }
         }
     }

    private async Task UpdateHandicapSystemParentReferencesAsync(ClubBackupData backup, CancellationToken cancellationToken = default)
    {
        foreach (var hs in backup.HandicapSystems ?? Enumerable.Empty<HandicapSystemBackup>())
        {
            if (!hs.ParentSystemId.HasValue) continue;

            var newId = GetNewGuidIfExists(hs.Id);
            if (!newId.HasValue) continue;

            var dbHs = await _dbContext.HandicapSystems.FindAsync([newId.Value], cancellationToken).ConfigureAwait(false);
            if (dbHs == null) continue;

            // First priority: remap to a restored handicap system if present.
            var mappedParentId = GetNewGuidIfExists(hs.ParentSystemId.Value);
            if (mappedParentId.HasValue)
            {
                dbHs.ParentSystemId = mappedParentId.Value;
                continue;
            }

            // Fallback: map to site-wide base system by system type, then optional name tie-breaker.
            var parentName = backup.HandicapSystems?
                .FirstOrDefault(x => x.Id == hs.ParentSystemId.Value)?.Name;

            var siteWideCandidates = await _dbContext.HandicapSystems
                .Where(x => x.ClubId == null && x.SystemType == hs.SystemType)
                .OrderBy(x => x.Name)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

            var siteWideParent = !string.IsNullOrWhiteSpace(parentName)
                ? siteWideCandidates.FirstOrDefault(x => x.Name == parentName) ?? siteWideCandidates.FirstOrDefault()
                : siteWideCandidates.FirstOrDefault();

            if (siteWideParent != null)
            {
                dbHs.ParentSystemId = siteWideParent.Id;
                continue;
            }

            _logger.LogWarning(
                "Could not resolve handicap parent for restored handicap system {HandicapSystemId} ({HandicapSystemName}). Parent source id {ParentSourceId}.",
                dbHs.Id,
                dbHs.Name,
                hs.ParentSystemId.Value);
        }
    }

    private async Task UpdateHandicapDefaultReferencesAsync(Guid clubId, ClubBackupData backup, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(backup.DefaultHandicapSystemName))
        {
            return;
        }

        foreach (var fleet in backup.Fleets ?? Enumerable.Empty<FleetBackup>())
        {
            if (string.IsNullOrWhiteSpace(fleet.DefaultHandicapSystemName))
            {
                continue;
            }

            var newFleetId = GetNewGuidIfExists(fleet.Id);
            if (!newFleetId.HasValue)
            {
                continue;
            }

            var dbFleet = await _dbContext.Fleets.FindAsync([newFleetId.Value], cancellationToken).ConfigureAwait(false);
            if (dbFleet == null)
            {
                continue;
            }

            dbFleet.DefaultHandicapSystemId = await ResolveHandicapSystemIdByNameAsync(
                    fleet.DefaultHandicapSystemName,
                    backup,
                    cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task<Guid?> ResolveHandicapSystemIdByNameAsync(
        string systemName,
        ClubBackupData backup,
        CancellationToken cancellationToken = default)
    {
        var restoredSystem = (backup.HandicapSystems ?? Enumerable.Empty<HandicapSystemBackup>())
            .FirstOrDefault(h => h.Name == systemName);

        if (restoredSystem != null)
        {
            var mappedId = GetNewGuidIfExists(restoredSystem.Id);
            if (mappedId.HasValue)
            {
                return mappedId.Value;
            }
        }

        return await _dbContext.HandicapSystems
            .Where(h => h.ClubId == null && h.Name == systemName)
            .OrderBy(h => h.SystemType)
            .Select(h => (Guid?)h.Id)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Replace GUID strings in JSON payload with their remapped GUIDs from _guidMap (creating mappings when necessary).
    private string ReplaceGuidsInJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return json;

        try
        {
            // Replace all GUID-like tokens in the JSON using regex. This avoids manipulating JsonNode trees
            // and ensures any GUIDs stored as strings are remapped consistently via GetNewGuid.
            var guidPattern = new System.Text.RegularExpressions.Regex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b", System.Text.RegularExpressions.RegexOptions.Compiled);

            var replaced = guidPattern.Replace(json, m =>
            {
                if (Guid.TryParse(m.Value, out var oldGuid))
                {
                    var newGuid = GetNewGuid(oldGuid);
                    return newGuid.ToString();
                }
                return m.Value;
            });

            return replaced;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to replace GUIDs in historical results JSON; leaving original payload unchanged.");
            return json;
        }
    }

     // Change types are sitewide: a backup's type maps to the existing one with its id, else one
     // with its name. Only a type the site doesn't have is added, keeping its id.
     private async Task RestoreChangeTypesAsync(ClubBackupData backup, CancellationToken cancellationToken)
     {
         var existing = await _dbContext.ChangeTypes
             .AsNoTracking()
             .ToListAsync(cancellationToken)
             .ConfigureAwait(false);
         foreach (var changeType in backup.ChangeTypes ?? Enumerable.Empty<ChangeTypeBackup>())
         {
             var match = existing.FirstOrDefault(ct => ct.Id == changeType.Id)
                 ?? existing.FirstOrDefault(ct => String.Equals(ct.Name, changeType.Name, StringComparison.OrdinalIgnoreCase));
             if (match != null)
             {
                 _guidMap[changeType.Id] = match.Id;
                 continue;
             }
             _guidMap[changeType.Id] = changeType.Id;
             var added = new Db.ChangeType { Id = changeType.Id, Name = changeType.Name };
             _dbContext.ChangeTypes.Add(added);
             existing.Add(added);
         }
     }

     private void RestoreCompetitorChanges(ClubBackupData backup)
     {
         foreach (var competitorChange in backup.CompetitorChanges ?? Enumerable.Empty<CompetitorChangeBackup>())
         {
             var newCompetitorId = GetNewGuidIfExists(competitorChange.CompetitorId);
             var newChangeTypeId = GetNewGuidIfExists(competitorChange.ChangeTypeId);

             if (newCompetitorId.HasValue && newChangeTypeId.HasValue)
             {
                 var dbCompetitorChange = new Db.CompetitorChange
                 {
                     Id = GetNewGuid(competitorChange.Id),
                     CompetitorId = newCompetitorId.Value,
                     ChangeTypeId = newChangeTypeId.Value,
                     ChangedBy = competitorChange.ChangedBy,
                     ChangeTimeStamp = competitorChange.ChangeTimeStamp,
                     NewValue = competitorChange.NewValue,
                     Summary = competitorChange.Summary
                 };
                 _dbContext.CompetitorChanges.Add(dbCompetitorChange);
             }
         }
     }

    // A backup made before custom field definitions and results templates were backed up
    // (they're null in it) leaves the club's as they are.
    private static bool ReplacesClubSetup(ClubBackupData backup) =>
        backup.CompetitorFieldDefinitions != null && backup.SeriesResultsTemplates != null;

    // A results template id in the backup, mapped to the restored template. From a backup without
    // templates, the id stands: the club's templates weren't replaced.
    private Guid? MapTemplateId(ClubBackupData backup, Guid? templateId)
    {
        if (templateId == null || !ReplacesClubSetup(backup))
        {
            return templateId;
        }
        return GetNewGuidIfExists(templateId.Value);
    }

    private async Task DeleteExistingClubDataAsync(Guid clubId, bool replaceClubSetup, CancellationToken cancellationToken = default)
    {
        // Delete in reverse dependency order using ExecuteDeleteAsync() for relational providers.
        // For InMemory/other providers that don't support ExecuteDeleteAsync, fall back to load-then-remove.
        // ExecuteDeleteAsync() avoids:
        // - DbUpdateConcurrencyException when entities have optimistic concurrency tokens
        // - Memory overhead of loading large datasets
        // - Stale concurrency tokens from time gaps between entity load and SaveChangesAsync()

        var isRelational = _dbContext.Database.ProviderName?.Contains("InMemory") != true;

        if (isRelational)
        {
            await DeleteExistingClubDataUsingExecuteDeleteAsync(clubId, replaceClubSetup, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await DeleteExistingClubDataUsingLoadAndRemove(clubId, replaceClubSetup, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DeleteExistingClubDataUsingExecuteDeleteAsync(Guid clubId, bool replaceClubSetup, CancellationToken cancellationToken = default)
    {
        // Direct SQL delete operations - no entity loading, avoiding concurrency token issues

        // SeriesChartResults (depends on series)
        await _dbContext.SeriesChartResults
            .Where(scr => _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(scr.SeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Historical Results (depends on series)
        await _dbContext.HistoricalResults
            .Where(hr => _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(hr.SeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Competitor Forwarders
        await _dbContext.CompetitorForwarders
            .Where(cf => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(cf.CompetitorId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Regatta Forwarders
        await _dbContext.RegattaForwarders
            .Where(rf => _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(rf.NewRegattaId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Series Forwarders
        await _dbContext.SeriesForwarders
            .Where(sf => _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(sf.NewSeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Competitor Changes (depends on competitors)
        await _dbContext.CompetitorChanges
            .Where(cc => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(cc.CompetitorId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Change Types are sitewide, with ids the code uses (ChangeType.CreatedId and so on), and
        // every club's competitor changes cascade from them: they're never deleted here.

        // Documents (can be club-owned or regatta-owned)
        await _dbContext.Documents
            .Where(d => d.ClubId == clubId || 
                       (d.RegattaId.HasValue && _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(d.RegattaId.Value)))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Announcements (can be club-owned or regatta-owned, respecting query filters)
        await _dbContext.Announcements
            .IgnoreQueryFilters()
            .Where(a => a.ClubId == clubId || 
                       (a.RegattaId.HasValue && _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(a.RegattaId.Value)))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Scores (depends on races)
        await _dbContext.Scores
            .Where(s => _dbContext.Races.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(s.RaceId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Heat entries (depend on races and competitors)
        await _dbContext.RaceEntries
            .Where(e => _dbContext.Races.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(e.RaceId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Team racing: races' teams, then teams' members and the teams (depend on races,
        // regattas and competitors)
        await _dbContext.RaceTeams
            .Where(rt => _dbContext.Races.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(rt.RaceId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await _dbContext.TeamMembers
            .Where(m => _dbContext.Teams.Where(t => t.ClubId == clubId).Select(t => t.Id).Contains(m.TeamId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await _dbContext.TeamPenalties
            .Where(p => _dbContext.Teams.Where(t => t.ClubId == clubId).Select(t => t.Id).Contains(p.TeamId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await _dbContext.TeamStages
            .Where(s => _dbContext.Series.Where(x => x.ClubId == clubId).Select(x => x.Id).Contains(s.SeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await _dbContext.Teams
            .Where(t => t.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // SeriesRace links
        await _dbContext.SeriesRaces
            .Where(sr => _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(sr.SeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Races (and we'll handle their associated weather separately)
        await _dbContext.Races
            .Where(r => r.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // RaceSets (after their races; deleting series would cascade, but be explicit)
        await _dbContext.RaceSets
            .Where(rs => rs.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Orphaned Weather entities (not referenced by any race after race deletion). NOT EXISTS
        // on the server, using the index on Races.WeatherId: sending every race's weather id as a
        // NOT IN list took minutes on a full database and timed out.
        await _dbContext.Weather
            .Where(w => !_dbContext.Races.Any(r => r.Weather.Id == w.Id))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // RegattaSeries links
        await _dbContext.RegattaSeries
            .Where(rs => _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(rs.RegattaId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // RegattaFleet links
        await _dbContext.RegattaFleets
            .Where(rf => _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).Contains(rf.RegattaId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Regattas
        await _dbContext.Regattas
            .Where(r => r.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // SeriesToSeriesLinks (both parent and child sides)
        await _dbContext.SeriesToSeriesLinks
            .Where(l => _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(l.ParentSeriesId) ||
                       _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).Contains(l.ChildSeriesId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Series
        await _dbContext.Series
            .Where(s => s.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // CompetitorFleet links
        await _dbContext.CompetitorFleets
            .Where(cf => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(cf.CompetitorId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Competitor handicaps (safety cleanup in case provider does not cascade)
        await _dbContext.CompetitorHandicaps
            .Where(ch => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(ch.CompetitorId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Custom field values (their foreign key to competitors restricts deletes)
        await _dbContext.CompetitorFieldValues
            .Where(v => _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).Contains(v.CompetitorId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Competitors
        await _dbContext.Competitors
            .Where(c => c.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Class handicaps (depends on boat classes)
        await _dbContext.ClassHandicaps
            .Where(ch => _dbContext.BoatClasses.Where(bc => bc.ClubId == clubId).Select(bc => bc.Id).Contains(ch.BoatClassId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // FleetBoatClass links
        await _dbContext.FleetBoatClasses
            .Where(fbc => _dbContext.Fleets.Where(f => f.ClubId == clubId).Select(f => f.Id).Contains(fbc.FleetId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Fleets
        await _dbContext.Fleets
            .Where(f => f.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // ScoreCodes (via scoring systems)
        await _dbContext.ScoreCodes
            .Where(sc => _dbContext.ScoringSystems.Where(ss => ss.ClubId == clubId).Select(ss => ss.Id).Contains(sc.ScoringSystemId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // ScoreCodeGroups and their codes (via scoring systems)
        await _dbContext.ScoreCodeGroupCodes
            .Where(c => _dbContext.ScoreCodeGroups
                .Where(g => _dbContext.ScoringSystems.Where(ss => ss.ClubId == clubId).Select(ss => ss.Id).Contains(g.ScoringSystemId))
                .Select(g => g.Id)
                .Contains(c.ScoreCodeGroupId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
        await _dbContext.ScoreCodeGroups
            .Where(g => _dbContext.ScoringSystems.Where(ss => ss.ClubId == clubId).Select(ss => ss.Id).Contains(g.ScoringSystemId))
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Clear default system references on the club before deleting ScoringSystems.
        // This prevents FK constraint violations when the club still references a scoring or handicap system.
        await ClearClubDefaultSystemReferencesAsync(clubId, cancellationToken).ConfigureAwait(false);

        // Seasons reference scoring systems too, and are deleted after them.
        await _dbContext.Seasons
            .Where(s => s.ClubId == clubId && s.DefaultScoringSystemId != null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.DefaultScoringSystemId, (Guid?)null), cancellationToken)
            .ConfigureAwait(false);

        if (replaceClubSetup)
        {
            // Results templates (after the series that use them; the club's defaults point at
            // them), with their columns and score code display, then custom field definitions.
            await _dbContext.Clubs
                .Where(c => c.Id == clubId)
                .ExecuteUpdateAsync(c => c
                    .SetProperty(x => x.DefaultSeriesResultsTemplateId, (Guid?)null)
                    .SetProperty(x => x.DefaultRegattaSeriesResultsTemplateId, (Guid?)null)
                    .SetProperty(x => x.DefaultSummarySeriesResultsTemplateId, (Guid?)null), cancellationToken)
                .ConfigureAwait(false);
            await _dbContext.SeriesResultsTemplateCustomFields
                .Where(f => _dbContext.SeriesResultsTemplates.Where(t => t.ClubId == clubId).Select(t => t.Id).Contains(f.SeriesResultsTemplateId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            await _dbContext.SeriesResultsTemplateScoreCodes
                .Where(c => _dbContext.SeriesResultsTemplates.Where(t => t.ClubId == clubId).Select(t => t.Id).Contains(c.SeriesResultsTemplateId))
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            await _dbContext.SeriesResultsTemplates
                .Where(t => t.ClubId == clubId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
            await _dbContext.CompetitorFieldDefinitions
                .Where(d => d.ClubId == clubId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        // ScoringSystems
        await _dbContext.ScoringSystems
            .Where(ss => ss.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // HandicapSystems (club-owned only)
        await _dbContext.HandicapSystems
            .Where(hs => hs.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Seasons
        await _dbContext.Seasons
            .Where(s => s.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // BoatClasses
        await _dbContext.BoatClasses
            .Where(bc => bc.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // ClubSequences
        await _dbContext.ClubSequences
            .Where(cs => cs.ClubId == clubId)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        // Orphaned Files cleanup (only delete club logo files that are not referenced elsewhere)
        if (await UnsharedLogoFileIdAsync(clubId, cancellationToken).ConfigureAwait(false) is Guid logoFileId)
        {
            await _dbContext.Files
                .Where(f => f.Id == logoFileId)
                .ExecuteDeleteAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }

    // The club's logo file, when no other club or supporter uses it.
    private async Task<Guid?> UnsharedLogoFileIdAsync(Guid clubId, CancellationToken cancellationToken)
    {
        var club = await _dbContext.Clubs
            .AsNoTracking()
            .Where(c => c.Id == clubId)
            .Select(c => new { c.LogoFileId })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        if (club?.LogoFileId is not Guid logoFileId)
        {
            return null;
        }

        var isReferencedByOtherClub = await _dbContext.Clubs
            .AsNoTracking()
            .AnyAsync(c => c.Id != clubId && c.LogoFileId == logoFileId, cancellationToken)
            .ConfigureAwait(false);
        var isReferencedBySupporter = await _dbContext.Supporters
            .AsNoTracking()
            .AnyAsync(s => s.LogoFileId == logoFileId, cancellationToken)
            .ConfigureAwait(false);
        return !isReferencedByOtherClub && !isReferencedBySupporter ? logoFileId : null;
    }

    private async Task ClearClubDefaultSystemReferencesAsync(Guid clubId, CancellationToken cancellationToken)
    {
        if (!IsRelationalProvider)
        {
            var club = await _dbContext.Clubs.FirstOrDefaultAsync(c => c.Id == clubId, cancellationToken).ConfigureAwait(false);
            if (club != null)
            {
                club.DefaultScoringSystemId = null;
                club.DefaultHandicapSystemId = null;
            }

            return;
        }

        var hasDefaultScoringSystemColumn = await ClubColumnExistsAsync("DefaultScoringSystemId", cancellationToken).ConfigureAwait(false);
        var hasDefaultHandicapSystemColumn = await ClubColumnExistsAsync("DefaultHandicapSystemId", cancellationToken).ConfigureAwait(false);

        if (!hasDefaultScoringSystemColumn && !hasDefaultHandicapSystemColumn)
        {
            return;
        }

        await EnsureDatabaseConnectionOpenAsync(cancellationToken).ConfigureAwait(false);
        var command = CreateDbCommand();

        if (hasDefaultScoringSystemColumn && hasDefaultHandicapSystemColumn)
        {
            command.CommandText = "UPDATE Clubs SET DefaultScoringSystemId = @defaultScoringSystemId, DefaultHandicapSystemId = @defaultHandicapSystemId WHERE Id = @clubId";
            command.Parameters.Add(CreateDbParameter(command, "@defaultScoringSystemId", (Guid?)null));
            command.Parameters.Add(CreateDbParameter(command, "@defaultHandicapSystemId", (Guid?)null));
        }
        else if (hasDefaultScoringSystemColumn)
        {
            command.CommandText = "UPDATE Clubs SET DefaultScoringSystemId = @defaultScoringSystemId WHERE Id = @clubId";
            command.Parameters.Add(CreateDbParameter(command, "@defaultScoringSystemId", (Guid?)null));
        }
        else
        {
            command.CommandText = "UPDATE Clubs SET DefaultHandicapSystemId = @defaultHandicapSystemId WHERE Id = @clubId";
            command.Parameters.Add(CreateDbParameter(command, "@defaultHandicapSystemId", (Guid?)null));
        }

        command.Parameters.Add(CreateDbParameter(command, "@clubId", clubId));
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task DeleteExistingClubDataUsingLoadAndRemove(Guid clubId, bool replaceClubSetup, CancellationToken cancellationToken = default)
    {
        // Fallback for InMemory and other providers that don't support ExecuteDeleteAsync.
        // Uses the traditional load-then-remove pattern. Note: This may have concurrency issues
        // with production relational databases due to stale tokens, but is necessary for InMemory.

        // Delete in reverse dependency order

        // Series Chart Results (depends on series)
        var seriesIds = await _dbContext.Series.Where(s => s.ClubId == clubId).Select(s => s.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var seriesChartResults = await _dbContext.SeriesChartResults.Where(scr => seriesIds.Contains(scr.SeriesId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.SeriesChartResults.RemoveRange(seriesChartResults);

        // Historical Results (depends on series)
        var historicalResults = await _dbContext.HistoricalResults.Where(hr => seriesIds.Contains(hr.SeriesId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.HistoricalResults.RemoveRange(historicalResults);

        // Competitor Forwarders
        var competitorIds = await _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var competitorForwarders = await _dbContext.CompetitorForwarders.Where(cf => competitorIds.Contains(cf.CompetitorId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.CompetitorForwarders.RemoveRange(competitorForwarders);

        // Regatta Forwarders
        var regattaIds = await _dbContext.Regattas.Where(r => r.ClubId == clubId).Select(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var regattaForwarders = await _dbContext.RegattaForwarders.Where(rf => regattaIds.Contains(rf.NewRegattaId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RegattaForwarders.RemoveRange(regattaForwarders);

        // Series Forwarders
        var seriesForwarders = await _dbContext.SeriesForwarders.Where(sf => seriesIds.Contains(sf.NewSeriesId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.SeriesForwarders.RemoveRange(seriesForwarders);

        // Competitor Changes (depends on competitors)
        var competitorChanges = await _dbContext.CompetitorChanges.Where(cc => competitorIds.Contains(cc.CompetitorId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.CompetitorChanges.RemoveRange(competitorChanges);

        // Change Types are sitewide: never deleted (see DeleteExistingClubDataUsingExecuteDeleteAsync).

        // Documents
        var documents = await _dbContext.Documents.Where(d => d.ClubId == clubId || (d.RegattaId.HasValue && regattaIds.Contains(d.RegattaId.Value))).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Documents.RemoveRange(documents);

        // Announcements
        var announcements = await _dbContext.Announcements.IgnoreQueryFilters().Where(a => a.ClubId == clubId || (a.RegattaId.HasValue && regattaIds.Contains(a.RegattaId.Value))).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Announcements.RemoveRange(announcements);

        // Scores (via races)
        var raceIds = await _dbContext.Races.Where(r => r.ClubId == clubId).Select(r => r.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var scores = await _dbContext.Scores.Where(s => raceIds.Contains(s.RaceId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Scores.RemoveRange(scores);

        // Heat entries (via races)
        var entries = await _dbContext.RaceEntries.Where(e => raceIds.Contains(e.RaceId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RaceEntries.RemoveRange(entries);

        // Team racing: races' teams, then teams' members and the teams
        var raceTeams = await _dbContext.RaceTeams.Where(rt => raceIds.Contains(rt.RaceId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RaceTeams.RemoveRange(raceTeams);
        var teams = await _dbContext.Teams.Where(t => t.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var teamIds = teams.Select(t => t.Id).ToList();
        var teamMembers = await _dbContext.TeamMembers.Where(m => teamIds.Contains(m.TeamId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.TeamMembers.RemoveRange(teamMembers);
        var teamPenalties = await _dbContext.TeamPenalties.Where(p => teamIds.Contains(p.TeamId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.TeamPenalties.RemoveRange(teamPenalties);
        var teamStages = await _dbContext.TeamStages.Where(s => seriesIds.Contains(s.SeriesId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.TeamStages.RemoveRange(teamStages);
        _dbContext.Teams.RemoveRange(teams);

        // SeriesRace links
        var seriesRaces = await _dbContext.SeriesRaces.Where(sr => seriesIds.Contains(sr.SeriesId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.SeriesRaces.RemoveRange(seriesRaces);

        // Races and orphaned Weather entities
        var races = await _dbContext.Races.Where(r => r.ClubId == clubId).Include(r => r.Weather).ToListAsync(cancellationToken).ConfigureAwait(false);
        var weatherIds = races.Where(r => r.Weather != null).Select(r => r.Weather.Id).ToList();
        _dbContext.Races.RemoveRange(races);

        // RaceSets (after their races)
        var raceSets = await _dbContext.RaceSets.Where(rs => rs.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RaceSets.RemoveRange(raceSets);

        await RemoveOrphanedWeatherAsync(weatherIds, cancellationToken).ConfigureAwait(false);

        // RegattaSeries and RegattaFleet links
        var regattaSeries = await _dbContext.RegattaSeries.Where(rs => regattaIds.Contains(rs.RegattaId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RegattaSeries.RemoveRange(regattaSeries);
        var regattaFleets = await _dbContext.RegattaFleets.Where(rf => regattaIds.Contains(rf.RegattaId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.RegattaFleets.RemoveRange(regattaFleets);

        // Regattas
        var regattas = await _dbContext.Regattas.Where(r => r.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Regattas.RemoveRange(regattas);

        // SeriesToSeriesLinks
        var seriesToSeriesLinks = await _dbContext.SeriesToSeriesLinks
            .Where(l => seriesIds.Contains(l.ParentSeriesId) || seriesIds.Contains(l.ChildSeriesId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.SeriesToSeriesLinks.RemoveRange(seriesToSeriesLinks);

        // Series
        var series = await _dbContext.Series.Where(s => s.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Series.RemoveRange(series);

        // CompetitorFleet links
        var competitorIds2 = await _dbContext.Competitors.Where(c => c.ClubId == clubId).Select(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var competitorFleets = await _dbContext.CompetitorFleets.Where(cf => competitorIds2.Contains(cf.CompetitorId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.CompetitorFleets.RemoveRange(competitorFleets);

        // Competitor handicaps (safety cleanup in case provider does not cascade)
        var competitorHandicaps = await _dbContext.CompetitorHandicaps
            .Where(ch => competitorIds2.Contains(ch.CompetitorId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        _dbContext.CompetitorHandicaps.RemoveRange(competitorHandicaps);

        // Custom field values
        var fieldValues = await _dbContext.CompetitorFieldValues.Where(v => competitorIds2.Contains(v.CompetitorId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.CompetitorFieldValues.RemoveRange(fieldValues);

        if (replaceClubSetup)
        {
            await RemoveClubSetupAsync(clubId, cancellationToken).ConfigureAwait(false);
        }

        // Competitors
        var competitors = await _dbContext.Competitors.Where(c => c.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Competitors.RemoveRange(competitors);

        // FleetBoatClass links
        var fleetIds = await _dbContext.Fleets.Where(f => f.ClubId == clubId).Select(f => f.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var fleetBoatClasses = await _dbContext.FleetBoatClasses.Where(fbc => fleetIds.Contains(fbc.FleetId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.FleetBoatClasses.RemoveRange(fleetBoatClasses);

        // Fleets
        var fleets = await _dbContext.Fleets.Where(f => f.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Fleets.RemoveRange(fleets);

        // Class handicaps (depends on boat classes)
        var classHandicaps = await _dbContext.ClassHandicaps
            .Where(ch => _dbContext.BoatClasses.Where(bc => bc.ClubId == clubId).Select(bc => bc.Id).Contains(ch.BoatClassId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        _dbContext.ClassHandicaps.RemoveRange(classHandicaps);

        // ScoreCodes (via scoring systems)
        var scoringSystemIds = await _dbContext.ScoringSystems.Where(ss => ss.ClubId == clubId).Select(ss => ss.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var scoreCodes = await _dbContext.ScoreCodes.Where(sc => scoringSystemIds.Contains(sc.ScoringSystemId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.ScoreCodes.RemoveRange(scoreCodes);

        // ScoreCodeGroups and their codes (via scoring systems)
        var scoreCodeGroups = await _dbContext.ScoreCodeGroups.Where(g => scoringSystemIds.Contains(g.ScoringSystemId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var scoreCodeGroupIds = scoreCodeGroups.Select(g => g.Id).ToList();
        var scoreCodeGroupCodes = await _dbContext.ScoreCodeGroupCodes.Where(c => scoreCodeGroupIds.Contains(c.ScoreCodeGroupId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.ScoreCodeGroupCodes.RemoveRange(scoreCodeGroupCodes);
        _dbContext.ScoreCodeGroups.RemoveRange(scoreCodeGroups);

        // Clear default system references on the club before deleting ScoringSystems
        await ClearClubDefaultSystemReferencesAsync(clubId, cancellationToken).ConfigureAwait(false);

        // ScoringSystems
        var scoringSystems = await _dbContext.ScoringSystems.Where(ss => ss.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.ScoringSystems.RemoveRange(scoringSystems);

        // HandicapSystems (club-owned only)
        var handicapSystems = await _dbContext.HandicapSystems.Where(hs => hs.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.HandicapSystems.RemoveRange(handicapSystems);

        // Seasons
        var seasons = await _dbContext.Seasons.Where(s => s.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.Seasons.RemoveRange(seasons);

        // BoatClasses
        var boatClasses = await _dbContext.BoatClasses.Where(bc => bc.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.BoatClasses.RemoveRange(boatClasses);

        // Club Sequences
        var clubSequences = await _dbContext.ClubSequences.Where(cs => cs.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.ClubSequences.RemoveRange(clubSequences);

        // Orphaned Files cleanup (only delete club logo files that are not referenced elsewhere)
        if (await UnsharedLogoFileIdAsync(clubId, cancellationToken).ConfigureAwait(false) is Guid logoFileId)
        {
            var fileToDelete = await _dbContext.Files
                .Where(f => f.Id == logoFileId)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
            if (fileToDelete != null)
            {
                _dbContext.Files.Remove(fileToDelete);
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // The deleted races' Weather, and any Weather no race uses (orphaned by a failed operation).
    private async Task RemoveOrphanedWeatherAsync(List<Guid> weatherIds, CancellationToken cancellationToken)
    {
        if (weatherIds.Any())
        {
            var weatherEntities = await _dbContext.Weather.Where(w => weatherIds.Contains(w.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
            _dbContext.Weather.RemoveRange(weatherEntities);
        }

        var allRaces = await _dbContext.Races.Include(r => r.Weather).Where(r => r.Weather != null).ToListAsync(cancellationToken).ConfigureAwait(false);
        var allReferencedWeatherIds = allRaces.Where(r => r.Weather != null).Select(r => r.Weather.Id).ToHashSet();
        var orphanedWeather = await _dbContext.Weather.Where(w => !allReferencedWeatherIds.Contains(w.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (orphanedWeather.Any())
        {
            _dbContext.Weather.RemoveRange(orphanedWeather);
        }
    }

    // The club's results templates and custom field definitions, with the club's default
    // templates cleared.
    private async Task RemoveClubSetupAsync(Guid clubId, CancellationToken cancellationToken)
    {
        var club = await _dbContext.Clubs.FirstOrDefaultAsync(c => c.Id == clubId, cancellationToken).ConfigureAwait(false);
        if (club != null)
        {
            club.DefaultSeriesResultsTemplateId = null;
            club.DefaultRegattaSeriesResultsTemplateId = null;
            club.DefaultSummarySeriesResultsTemplateId = null;
        }
        var templateIds = await _dbContext.SeriesResultsTemplates.Where(t => t.ClubId == clubId).Select(t => t.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        _dbContext.SeriesResultsTemplateCustomFields.RemoveRange(await _dbContext.SeriesResultsTemplateCustomFields.Where(f => templateIds.Contains(f.SeriesResultsTemplateId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        _dbContext.SeriesResultsTemplateScoreCodes.RemoveRange(await _dbContext.SeriesResultsTemplateScoreCodes.Where(c => templateIds.Contains(c.SeriesResultsTemplateId)).ToListAsync(cancellationToken).ConfigureAwait(false));
        _dbContext.SeriesResultsTemplates.RemoveRange(await _dbContext.SeriesResultsTemplates.Where(t => t.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false));
        _dbContext.CompetitorFieldDefinitions.RemoveRange(await _dbContext.CompetitorFieldDefinitions.Where(d => d.ClubId == clubId).ToListAsync(cancellationToken).ConfigureAwait(false));
    }

    private Guid GetNewGuid(Guid oldGuid)
    {
        if (!_guidMap.ContainsKey(oldGuid))
        {
            _guidMap[oldGuid] = Guid.NewGuid();
        }
        return _guidMap[oldGuid];
    }

    private Guid? GetNewGuidIfExists(Guid oldGuid)
    {
        if (_guidMap.TryGetValue(oldGuid, out var newGuid))
        {
            return newGuid;
        }
        return null;
    }

    private Guid? GetNewOrOldGuid(Guid oldGuid)
    {
        if (_guidMap.TryGetValue(oldGuid, out var newGuid))
        {
            return newGuid;
        }
        return oldGuid;
    }
}
