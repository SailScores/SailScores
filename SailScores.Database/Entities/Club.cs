using System;
using System.Collections.Generic;

namespace SailScores.Database.Entities;

public class Club
{
    public Guid Id { get; set; }

    [Required]
    [StringLength(200)]
    public String Name { get; set; }
    [StringLength(10)]
    public String Initials { get; set; }
    public String Description { get; set; }
    public String HomePageDescription { get; set; }
    public Guid? LogoFileId { get; set; }
    public bool IsHidden { get; set; }
    public bool? ShowClubInResults { get; set; }
    // Off keeps sailor names out of link previews and turns off generated results images.
    public bool ShowResultsInLinkPreviews { get; set; } = true;

    [StringLength(150)]
    public String Url { get; set; }

    [StringLength(30)]
    public String Locale { get; set; }
    [StringLength(30)]
    public String DefaultDateFormat { get; set; }

    public bool? UseAdvancedFeatures { get; set; }
    // Features being piloted with this club: ClubFeature keys, comma-separated
    // (SailScores.Core/Model/ClubFeature.cs). Set by a site admin; unknown keys are ignored.
    [StringLength(400)]
    public String Features { get; set; }
    public DateTime? AdvancedFeaturesEnabledDate { get; set; }
    [StringLength(20)]
    public String SubscriptionType { get; set; }
    public bool? ShowCalendarInNav { get; set; }

    public String StatisticsDescription { get; set; }
    public WeatherSettings WeatherSettings { get; set; }

    public IList<Fleet> Fleets { get; set; }
    public IList<Competitor> Competitors { get; set; }
    public IList<BoatClass> BoatClasses { get; set; }
    public IList<Season> Seasons { get; set; }
    public IList<Series> Series { get; set; }
    public IList<Race> Races { get; set; }
    public IList<Regatta> Regattas { get; set; }
    public IList<CompetitorFieldDefinition> CompetitorFieldDefinitions { get; set; }

    public ScoringSystem DefaultScoringSystem { get; set; }
    public Guid? DefaultScoringSystemId { get; set; }
    public int? DefaultRaceDateOffset { get; set; }
    public IList<ScoringSystem> ScoringSystems { get; set; }

    public HandicapSystem DefaultHandicapSystem { get; set; }
    public Guid? DefaultHandicapSystemId { get; set; }

    public bool EnableHandicapScoring { get; set; }

    public bool? EnableAlternativeSailNumbers { get; set; }
    public bool EnableCustomCompetitorFields { get; set; }

    public Guid? DefaultSeriesResultsTemplateId { get; set; }
    public Guid? DefaultRegattaSeriesResultsTemplateId { get; set; }
    // Null uses the standard series default.
    public Guid? DefaultSummarySeriesResultsTemplateId { get; set; }

    public IList<ClubSequence> ClubSequences { get; set; }

    public IList<SeriesResultsTemplate> SeriesResultsTemplates { get; set; }

}
