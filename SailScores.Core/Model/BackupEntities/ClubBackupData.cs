using System;
using System.Collections.Generic;

namespace SailScores.Core.Model.BackupEntities;

/// <summary>
/// Complete backup of a club's data for export/import.
/// Uses dedicated backup entities instead of domain models.
/// Excludes scorekeeper information except for last modified user names.
/// </summary>
public class ClubBackupData
{
    public ClubBackupMetadata Metadata { get; set; }

    // Club settings
    public Guid Id { get; set; }
    public string Name { get; set; }
    public string Initials { get; set; }
    public string Description { get; set; }
    public string HomePageDescription { get; set; }
    public bool IsHidden { get; set; }
    public bool? ShowClubInResults { get; set; }
    // Null in backups made before this setting existed; those restore as on.
    public bool? ShowResultsInLinkPreviews { get; set; }
    public bool? ShowCalendarInNav { get; set; }
    public string Url { get; set; }
    public string Locale { get; set; }
    public string DefaultDateFormat { get; set; }
    public bool? UseAdvancedFeatures { get; set; }
    // Site admin settings, like UseAdvancedFeatures: kept here so backups cover every club field,
    // but neither written nor restored, so a backup can't turn a feature on.
    public string Features { get; set; }
    public DateTime? AdvancedFeaturesEnabledDate { get; set; }
    public string SubscriptionType { get; set; }
    public int? DefaultRaceDateOffset { get; set; }
    public string StatisticsDescription { get; set; }
    public WeatherSettingsBackup WeatherSettings { get; set; }
    public Guid? LogoFileId { get; set; }
    public bool EnableHandicapScoring { get; set; }
    public Guid? DefaultScoringSystemId { get; set; }
    public Guid? DefaultHandicapSystemId { get; set; }
    public bool? EnableAlternativeSailNumbers { get; set; }
    public bool EnableCustomCompetitorFields { get; set; }
    public Guid? DefaultSeriesResultsTemplateId { get; set; }
    public Guid? DefaultRegattaSeriesResultsTemplateId { get; set; }
    public Guid? DefaultSummarySeriesResultsTemplateId { get; set; }

    // Referenced data
    public IList<BoatClassBackup> BoatClasses { get; set; }
    public IList<SeasonBackup> Seasons { get; set; }
    public IList<FleetBackup> Fleets { get; set; }
    public IList<CompetitorBackup> Competitors { get; set; }
    public IList<ScoringSystemBackup> ScoringSystems { get; set; }
    public IList<HandicapSystemBackup> HandicapSystems { get; set; }
    public IList<CompetitorHandicapBackup> CompetitorHandicaps { get; set; }
    public IList<SeriesBackup> Series { get; set; }
    public IList<RaceSetBackup> RaceSets { get; set; }
    public IList<RaceBackup> Races { get; set; }
    public IList<RegattaBackup> Regattas { get; set; }
    public IList<TeamBackup> Teams { get; set; }
    public IList<TeamStageBackup> TeamStages { get; set; }
    public IList<AnnouncementBackup> Announcements { get; set; }
    public IList<DocumentBackup> Documents { get; set; }
    public IList<ClubSequenceBackup> ClubSequences { get; set; }
    public IList<CompetitorForwarderBackup> CompetitorForwarders { get; set; }
    public IList<RegattaForwarderBackup> RegattaForwarders { get; set; }
    public IList<SeriesForwarderBackup> SeriesForwarders { get; set; }
    public IList<FileBackup> Files { get; set; }
    public IList<SeriesChartResultsBackup> SeriesChartResults { get; set; }
    public IList<HistoricalResultsBackup> HistoricalResults { get; set; }
    public IList<ChangeTypeBackup> ChangeTypes { get; set; }
    public IList<CompetitorChangeBackup> CompetitorChanges { get; set; }

    // Null in a backup made before these were backed up. Restoring one then leaves the club's
    // custom field definitions and results templates as they are.
    public IList<ClassHandicapBackup> ClassHandicaps { get; set; }
    public IList<CompetitorFieldDefinitionBackup> CompetitorFieldDefinitions { get; set; }
    public IList<CompetitorFieldValueBackup> CompetitorFieldValues { get; set; }
    public IList<SeriesResultsTemplateBackup> SeriesResultsTemplates { get; set; }

    // Default scoring system name for reference
    public string DefaultScoringSystemName { get; set; }

    // Default handicap system name for reference
    public string DefaultHandicapSystemName { get; set; }
}
