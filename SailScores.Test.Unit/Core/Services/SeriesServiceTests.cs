using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SailScores.Core.FlatModel;
using SailScores.Core.Mapping;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;
using SailScores.Core.Services;
using SailScores.Database;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Core.Services;

public class SeriesServiceTests
{
    private readonly Series _fakeSeries;
    private readonly DbObjectBuilder _dbObjectBuilder;
    private readonly SeriesService _service;
    private readonly Mock<IScoringCalculator> _mockCalculator;
    private readonly Mock<IScoringCalculatorFactory> _mockScoringCalculatorFactory;
    private readonly ISailScoresContext _context;
    private readonly string _clubInitials;
    private readonly string _seriesUrlName;
    private readonly Mock<IScoringService> _mockScoringService;
    private readonly Mock<IForwarderService> _mockForwarderService;
    private readonly Mock<IConversionService> _mockConversionService;
    private readonly Mock<IIndexNowService> _mockIndexNowService;
    private readonly Mock<IHandicapService> _mockHandicapService;
    private readonly IMemoryCache _realCache;

    public SeriesServiceTests()
    {
        _mockCalculator = new Mock<IScoringCalculator>();
        _mockCalculator.Setup(c => c.CalculateResults(It.IsAny<Series>())).Returns(new SeriesResults
        {
            Results = new Dictionary<Competitor, SeriesCompetitorResults>()
        });
        _mockScoringCalculatorFactory = new Mock<IScoringCalculatorFactory>();
        _mockScoringCalculatorFactory.Setup(f => f.CreateScoringCalculatorAsync(It.IsAny<SailScores.Core.Model.ScoringSystem>()))
            .ReturnsAsync(_mockCalculator.Object);
        _mockScoringService = new Mock<IScoringService>();
        _mockForwarderService = new Mock<IForwarderService>();
        _mockConversionService = new Mock<IConversionService>();
        _mockIndexNowService = new Mock<IIndexNowService>();
        _mockHandicapService = new Mock<IHandicapService>();
        _realCache = new MemoryCache(new MemoryCacheOptions());

        _context = Utilities.InMemoryContextBuilder.GetContext();
        _clubInitials = _context.Clubs.First().Initials;

        var _clubId = _context.Clubs.First().Id;



        _fakeSeries = _context.Series.Where(s => s.ClubId == _clubId).First().ToModelGraph();

        _seriesUrlName = _fakeSeries.UrlName;

        //yep, this means we are testing the real DbObjectBuilder as well:
        _dbObjectBuilder = new DbObjectBuilder(
            _context
            );
        _service = new SailScores.Core.Services.SeriesService(
            _mockScoringCalculatorFactory.Object,
            _mockScoringService.Object,
            _mockHandicapService.Object,
            _mockForwarderService.Object,
            _mockConversionService.Object,
            _dbObjectBuilder,
            _context,
            _realCache,
            _mockIndexNowService.Object
            );

    }

    [Theory]
    [InlineData(true, new[] { "Regatta Series", "Series One" })]
    [InlineData(false, new[] { "Series One" })]
    public async Task GetSeriesInSeasonAsync_IncludeRegatta_AddsRegattaSeries(bool includeRegatta, string[] expected)
    {
        var club = _context.Clubs.First();
        var season = _context.Seasons.First();

        var result = await _service.GetSeriesInSeasonAsync(club.Id, season.Id, includeRegatta);

        Assert.Equal(expected, result.Select(s => s.Name));
        Assert.Single(result.Single(s => s.Name == "Series One").Races);
    }

    [Fact]
    public async Task GetSeriesInSeasonAsync_OtherSeason_IsEmpty()
    {
        Assert.Empty(await _service.GetSeriesInSeasonAsync(_context.Clubs.First().Id, Guid.NewGuid(), true));
    }

    [Fact]
    public async Task SaveSeries_Unlocked_CalculatesScores()
    {
        var seriesToUpdate = _fakeSeries;
        seriesToUpdate.Competitors = new List<Competitor> { };
        seriesToUpdate.ResultsLocked = false;
        await _service.Update(seriesToUpdate);

        _mockScoringCalculatorFactory.Verify(cf =>
            cf.CreateScoringCalculatorAsync(It.IsAny<ScoringSystem>()),
            Times.Once);
    }

    [Fact]
    public async Task SaveSeries_Locked_DoesNotCalculateScores()
    {
        var seriesToUpdate = _fakeSeries;
        seriesToUpdate.ResultsLocked = true;
        await _service.Update(seriesToUpdate);

        _mockScoringCalculatorFactory.Verify(cf =>
            cf.CreateScoringCalculatorAsync(It.IsAny<ScoringSystem>()),
            Times.Never);
    }

    [Fact]
    public async Task Update_ScoringSystemCachedForSeries_ForgetsIt()
    {
        var key = SailScores.Core.Services.ScoringService.SeriesSystemCacheKey(_fakeSeries.Id);
        _realCache.Set(key, new ScoringSystem { Name = "Before the edit" });
        _fakeSeries.ResultsLocked = true;

        await _service.Update(_fakeSeries);

        Assert.False(_realCache.TryGetValue(key, out _));
    }

    [Fact]
    public async Task Update_HideDncDiscardsSetOnSeries_KeepsIt()
    {
        // Results views now hide discarded DNCs; the series flag is kept for the previous release.
        _context.Series.Single(s => s.Id == _fakeSeries.Id).HideDncDiscards = true;
        _context.SaveChanges();
        var seriesToUpdate = _fakeSeries;
        seriesToUpdate.ResultsLocked = true;
        seriesToUpdate.HideDncDiscards = false;

        await _service.Update(seriesToUpdate);

        Assert.True(_context.Series.Single(s => s.Id == _fakeSeries.Id).HideDncDiscards);
    }

    [Fact]
    public async Task GetSeriesDetailAsync_ReturnsFromDb()
    {
        // Arrange
        var season = await _context.Seasons.FirstAsync(TestContext.Current.CancellationToken);

        // Act
        var result = await _service.GetSeriesDetailsAsync(
            _clubInitials,
            season.UrlName,
            _seriesUrlName);


        // Assert
        Assert.NotNull(result);
    }

    [Theory]
    [InlineData(true, "Summary")]
    [InlineData(false, "Standard")]
    public async Task GetOneSeriesAsync_SummaryWithoutTemplate_UsesSummaryDefaultOrElseStandard(
        bool hasSummaryDefault, string expectedTemplate)
    {
        var club = _context.Clubs.First();
        var standard = new Database.Entities.SeriesResultsTemplate
        {
            Id = Guid.NewGuid(), ClubId = club.Id, Name = "Standard"
        };
        var summaryTemplate = new Database.Entities.SeriesResultsTemplate
        {
            Id = Guid.NewGuid(), ClubId = club.Id, Name = "Summary"
        };
        _context.SeriesResultsTemplates.AddRange(standard, summaryTemplate);
        club.DefaultSeriesResultsTemplateId = standard.Id;
        club.DefaultSummarySeriesResultsTemplateId = hasSummaryDefault ? summaryTemplate.Id : null;
        var series = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = club.Id, Name = "Season Summary", UrlName = "season-summary",
            Season = _context.Seasons.First(), Type = Database.Entities.SeriesType.Summary,
            RaceSeries = new List<Database.Entities.SeriesRace>()
        };
        _context.Series.Add(series);
        _context.HistoricalResults.Add(new Database.Entities.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = series.Id, IsCurrent = true, Created = DateTime.UtcNow,
            Results = Newtonsoft.Json.JsonConvert.SerializeObject(new FlatResults { Races = new List<FlatRace>() })
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await _service.GetOneSeriesAsync(series.Id);

        Assert.Equal(expectedTemplate, result.SeriesResultsTemplate.Name);
    }

    [Fact]
    public async Task UpdateSeriesResultsAsync_SavesHistoricalResults()
    {
        var historicalResultCount = _context.HistoricalResults.Count();

        await _service.UpdateSeriesResults(_fakeSeries.Id, String.Empty);

        Assert.True(_context.HistoricalResults.Count() > historicalResultCount);
    }

    [Fact]
    public async Task GetAllSeriesAsync_WithDateRestriction_FiltersCorrectly()
    {
        // Arrange
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var testDate = season.Start.AddDays(5);

        // Create a date-restricted series
        var restrictedSeries = new Database.Entities.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Date Restricted Series",
            UrlName = "date-restricted-series",
            Season = season,
            Type = Database.Entities.SeriesType.Standard,
            DateRestricted = true,
            EnforcedStartDate = DateOnly.FromDateTime(testDate.AddDays(-2)),
            EnforcedEndDate = DateOnly.FromDateTime(testDate.AddDays(2))
        };

        // Create a non-restricted series
        var nonRestrictedSeries = new Database.Entities.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Non Restricted Series",
            UrlName = "non-restricted-series",
            Season = season,
            Type = Database.Entities.SeriesType.Standard,
            DateRestricted = false
        };

        _context.Series.Add(restrictedSeries);
        _context.Series.Add(nonRestrictedSeries);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act - query with date within restricted series range
        var seriesWithinRange = await _service.GetAllSeriesAsync(clubId, testDate, false, false);

        // Assert - both series should be returned (restricted is within range, non-restricted has no restriction)
        Assert.Contains(seriesWithinRange, s => s.Id == restrictedSeries.Id);
        Assert.Contains(seriesWithinRange, s => s.Id == nonRestrictedSeries.Id);

        // Act - query with date outside restricted series range
        var dateOutsideRange = testDate.AddDays(10);
        var seriesOutsideRange = await _service.GetAllSeriesAsync(clubId, dateOutsideRange, false, false);

        // Assert - only non-restricted series should be returned
        Assert.DoesNotContain(seriesOutsideRange, s => s.Id == restrictedSeries.Id);
        Assert.Contains(seriesOutsideRange, s => s.Id == nonRestrictedSeries.Id);
    }

    [Fact]
    public async Task GetAllSeriesAsync_WithNullDate_ReturnsAllSeries()
    {
        // Arrange
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();

        // Create a date-restricted series
        var restrictedSeries = new Database.Entities.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Restricted for Null Date Test",
            UrlName = "restricted-null-test",
            Season = season,
            Type = Database.Entities.SeriesType.Standard,
            DateRestricted = true,
            EnforcedStartDate = DateOnly.FromDateTime(season.Start),
            EnforcedEndDate = DateOnly.FromDateTime(season.End)
        };

        _context.Series.Add(restrictedSeries);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act - query with null date
        var allSeries = await _service.GetAllSeriesAsync(clubId, null, false, false);

        // Assert - restricted series should be included when date is null
        Assert.Contains(allSeries, s => s.Id == restrictedSeries.Id);
    }

    [Fact]
    public async Task FlattenResults_WithDateRangedCustomFieldValues_ResolvesMultipleOrSingleValue()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var competitor = new Competitor
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Comp With Dates",
            BoatName = "Boat",
            CustomFieldValues = new List<CompetitorFieldValue>()
        };

        var definition = new Database.Entities.CompetitorFieldDefinition
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Age",
            DisplayHeader = "Age",
            DataType = Database.Entities.CustomFieldDataType.Text,
            DisplayOrder = 1,
            IsActive = true
        };

        var firstValue = new CompetitorFieldValue
        {
            Id = Guid.NewGuid(),
            CompetitorId = competitor.Id,
            FieldDefinitionId = definition.Id,
            Value = "Junior",
            EffectiveFrom = new DateTime(2024, 1, 1),
            EffectiveTo = new DateTime(2024, 1, 10)
        };
        var secondValue = new CompetitorFieldValue
        {
            Id = Guid.NewGuid(),
            CompetitorId = competitor.Id,
            FieldDefinitionId = definition.Id,
            Value = "Senior",
            EffectiveFrom = new DateTime(2024, 1, 11),
            EffectiveTo = new DateTime(2024, 1, 20)
        };

        competitor.CustomFieldValues.Add(firstValue);
        competitor.CustomFieldValues.Add(secondValue);

        var raceOne = new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = new DateTime(2024, 1, 5),
            Name = "Race 1",
            Scores = new List<Score>
            {
                new Score
                {
                    CompetitorId = competitor.Id,
                    Place = 1
                }
            }
        };
        var raceTwo = new Race
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Date = new DateTime(2024, 1, 15),
            Name = "Race 2",
            Scores = new List<Score>
            {
                new Score
                {
                    CompetitorId = competitor.Id,
                    Place = 2
                }
            }
        };

        _context.CompetitorFieldDefinitions.Add(definition);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var mappedSeries = new SailScores.Core.Model.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Custom Field Series",
            UrlName = "custom-field-series",
            Season = season.ToModelGraph(),
            Type = SailScores.Core.Model.SeriesType.Standard,
            Competitors = new List<Competitor> { competitor },
            Races = new List<Race> { raceOne, raceTwo },
            Results = new SeriesResults
            {
                Results = new Dictionary<Competitor, SeriesCompetitorResults>()
            }
        };

        var method = typeof(SeriesService).GetMethod("FlattenResults", BindingFlags.Instance | BindingFlags.NonPublic);
        var flatResults = (FlatResults)method.Invoke(_service, new object[] { mappedSeries });

        var flatCompetitor = Assert.Single(flatResults.Competitors);
        Assert.Equal("-multiple-", flatCompetitor.CustomFieldValues[definition.Id]);
    }

    [Theory]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.LinearHighPoint, false, true)]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.LinearHighPoint, true, true)]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.VarcLinearHighPoint, false, true)]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.VarcLinearHighPoint, true, false)]
    [InlineData(SailScores.Api.Enumerations.ScoringCalculatorType.HighPointPercentage, false, false)]
    public void FlattenResults_CountingDnc_PersistsDisplayBehavior(
        SailScores.Api.Enumerations.ScoringCalculatorType calculator, bool boty, bool expected)
    {
        var series = new Series
        {
            Competitors = [],
            Races = [],
            ScoringSystem = new ScoringSystem
            {
                CalculatorType = calculator,
                EffectiveSettings = new ScoringSystemSettings { NormalizeDivisionChampionships = boty }
            },
            Results = new SeriesResults { Results = new Dictionary<Competitor, SeriesCompetitorResults>() }
        };
        var method = typeof(SeriesService).GetMethod("FlattenResults", BindingFlags.Instance | BindingFlags.NonPublic);

        var results = (FlatResults)method.Invoke(_service, [series]);

        Assert.Equal(expected, results.DncCountsWhenNotDiscarded);
    }

    [Fact]
    public async Task SaveNewSeries_SummaryWithChildren_PersistsChildLinks()
    {
        // Arrange
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();

        var child1 = new Database.Entities.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Child Series 1",
            UrlName = "child-series-1",
            Season = season,
            Type = Database.Entities.SeriesType.Standard,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };
        var child2 = new Database.Entities.Series
        {
            Id = Guid.NewGuid(),
            ClubId = clubId,
            Name = "Child Series 2",
            UrlName = "child-series-2",
            Season = season,
            Type = Database.Entities.SeriesType.Standard,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };

        _context.Series.Add(child1);
        _context.Series.Add(child2);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var summary = new Series
        {
            ClubId = clubId,
            Name = "My Summary",
            Season = season.ToModelGraph(),
            Type = SeriesType.Summary,
            ChildrenSeriesIds = new List<Guid> { child1.Id, child2.Id },
            UpdatedBy = "test"
        };

        // Act
        var summaryId = await _service.SaveNewSeries(summary);

        // Assert
        var dbSummary = await _context.Series
            .Include(s => s.ChildLinks)
            .SingleAsync(s => s.Id == summaryId, TestContext.Current.CancellationToken);

        Assert.NotNull(dbSummary.ChildLinks);
        Assert.Contains(dbSummary.ChildLinks, l => l.ChildSeriesId == child1.Id);
        Assert.Contains(dbSummary.ChildLinks, l => l.ChildSeriesId == child2.Id);
    }

    [Fact]
    public async Task Update_SummaryContainsItsAncestor_RejectsCycle()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var parent = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Parent", UrlName = "parent", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = [],
            ResultsLocked = true
        };
        var child = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Child", UrlName = "child", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = [],
            ResultsLocked = true
        };
        _context.Series.AddRange(parent, child);
        _context.SeriesToSeriesLinks.Add(new Database.Entities.SeriesToSeriesLink
        {
            ParentSeries = parent, ChildSeries = child
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var model = child.ToModel();
        model.ChildrenSeriesIds = [parent.Id];

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => _service.Update(model));

        Assert.Contains("cannot contain itself", error.Message);
    }

    [Fact]
    public async Task Update_SummaryParentNotPosted_PreservesParentLink()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var parent = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Parent", UrlName = "parent", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = [],
            ResultsLocked = true
        };
        var child = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Child", UrlName = "child", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = [],
            ResultsLocked = true
        };
        _context.Series.AddRange(parent, child);
        _context.SeriesToSeriesLinks.Add(new Database.Entities.SeriesToSeriesLink
        {
            ParentSeries = parent, ChildSeries = child
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var model = child.ToModel();
        model.ParentSeriesIds = null;

        await _service.Update(model);

        Assert.Contains(_context.SeriesToSeriesLinks,
            link => link.ParentSeriesId == parent.Id && link.ChildSeriesId == child.Id);
    }

    [Fact]
    public async Task UpdateSeriesResults_BotyWithSummaryDivision_SavesNormalizedScore()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var competitorId = _context.Competitors.First().Id;
        var division = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Division", UrlName = "division", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = []
        };
        var boty = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "BOTY", UrlName = "boty", Season = season,
            Type = Database.Entities.SeriesType.Summary, RaceSeries = [], ChildLinks = [], ParentLinks = [],
            SummaryRollupMode = Api.Enumerations.SummaryRollupMode.ChildScoreAsRace
        };
        _context.Series.AddRange(division, boty);
        _context.SeriesToSeriesLinks.Add(new Database.Entities.SeriesToSeriesLink
        {
            ParentSeries = boty, ChildSeries = division
        });
        var flat = new FlatResults
        {
            CalculatorType = Api.Enumerations.ScoringCalculatorType.LinearHighPoint,
            Races = [new FlatRace { Date = new DateTime(2026, 6, 6), State = Api.Enumerations.RaceState.Raced }],
            CalculatedScores = [new FlatSeriesScore
            {
                CompetitorId = competitorId, Rank = 1, TotalScore = 540m, PointsEarned = 540m,
                PointsPossible = 600m,
                ColumnValues = new Dictionary<string, ScoringColumnValue>
                {
                    [LinearBoatOfYearTotal.ParticipationKey] = new() { Value = 6m },
                    [LinearBoatOfYearTotal.PeakScoreKey] = new() { Value = 100m }
                }
            }]
        };
        _context.HistoricalResults.Add(new Database.Entities.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = division.Id, IsCurrent = true, Created = DateTime.UtcNow,
            Results = Newtonsoft.Json.JsonConvert.SerializeObject(flat)
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        ((DbContext)_context).ChangeTracker.Clear();
        var system = new ScoringSystem
        {
            CalculatorType = Api.Enumerations.ScoringCalculatorType.VarcLinearHighPoint,
            ScoreCodes = [new ScoreCode { Name = "DNC", Formula = "FIX", FormulaValue = 0m }],
            EffectiveSettings = new ScoringSystemSettings { NormalizeDivisionChampionships = true }
        };
        var recipe = new ScoringRecipe
        {
            Name = "BOTY",
            RacePoints = new TopXPoints(),
            Adjustments = [], Discards = [], Eligibility = [],
            Total = new LinearBoatOfYearTotal(),
            Ranking = Ranking.By(new HighestTotal()).Then(new LinearBoatOfYearTieBreak())
        };
        _mockScoringService.Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>())).ReturnsAsync(system);
        _mockScoringCalculatorFactory.Setup(f => f.CreateScoringCalculatorAsync(It.IsAny<ScoringSystem>()))
            .ReturnsAsync(new ScoringPipeline(system, recipe));

        await _service.UpdateSeriesResults(boty.Id, "test", calculateParents: false);

        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(
            _context.HistoricalResults.Single(r => r.SeriesId == boty.Id && r.IsCurrent).Results);
        var result = Assert.Single(saved.CalculatedScores);
        Assert.Equal("Percentage", saved.TotalHeader);
        Assert.Equal(90m, result.TotalScore);
        Assert.Equal(600m, result.PointsPossible);
        Assert.Equal(1, result.Rank);
    }

    [Fact]
    public async Task UpdateSeriesResults_SummaryKeepingChildDiscards_LoadsChildDiscardsOntoRaces()
    {
        // Arrange: a summary of two child series, each with one race; the first child
        // discarded the competitor's score.
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var fleet = _context.Fleets.First();
        var competitor = _context.Competitors.First();

        Database.Entities.Series MakeChild(string name)
        {
            var race = new Database.Entities.Race
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"{name} race", Fleet = fleet,
                Date = new DateTime(2026, 6, 6),
                Scores = new List<Database.Entities.Score>()
            };
            race.Scores.Add(new Database.Entities.Score
            {
                Id = Guid.NewGuid(), CompetitorId = competitor.Id, RaceId = race.Id, Place = 1
            });
            var child = new Database.Entities.Series
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = name, UrlName = name, Season = season,
                Type = Database.Entities.SeriesType.Standard,
                RaceSeries = new List<Database.Entities.SeriesRace>(),
                ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
                ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
            };
            child.RaceSeries.Add(new Database.Entities.SeriesRace { Race = race, Series = child });
            return child;
        }

        var child1 = MakeChild("child-1");
        var child2 = MakeChild("child-2");
        var child1RaceId = child1.RaceSeries.Single().Race.Id;
        var summary = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Summary", UrlName = "summary", Season = season,
            Type = Database.Entities.SeriesType.Summary,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };
        _context.Series.AddRange(child1, child2, summary);
        _context.SeriesToSeriesLinks.AddRange(
            new Database.Entities.SeriesToSeriesLink { ParentSeriesId = summary.Id, ChildSeriesId = child1.Id },
            new Database.Entities.SeriesToSeriesLink { ParentSeriesId = summary.Id, ChildSeriesId = child2.Id });
        var child1Results = new FlatResults
        {
            CalculatedScores = new[]
            {
                new FlatSeriesScore
                {
                    CompetitorId = competitor.Id,
                    Scores = new[] { new FlatCalculatedScore { RaceId = child1RaceId, Discard = true } }
                }
            }
        };
        _context.HistoricalResults.Add(new Database.Entities.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = child1.Id, IsCurrent = true, Created = DateTime.UtcNow,
            Results = Newtonsoft.Json.JsonConvert.SerializeObject(child1Results)
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        _mockScoringService
            .Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(new ScoringSystem
            {
                Id = Guid.NewGuid(),
                ScoreCodes = new List<ScoreCode>(),
                EffectiveDiscardMethod = Api.Enumerations.DiscardMethod.PreserveChildSeriesDiscards
            });
        Series scoredSeries = null;
        _mockCalculator
            .Setup(c => c.CalculateResults(It.Is<Series>(s => s.Id == summary.Id)))
            .Callback<Series>(s => scoredSeries = s)
            .Returns(new SeriesResults { Results = new Dictionary<Competitor, SeriesCompetitorResults>() });

        // Act
        await _service.UpdateSeriesResults(summary.Id, "test", calculateParents: false);

        // Assert
        Assert.NotNull(scoredSeries);
        var race1 = scoredSeries.Races.Single(r => r.Id == child1RaceId);
        var race2 = scoredSeries.Races.Single(r => r.Id != child1RaceId);
        Assert.Equal(child1.Id, race1.SourceChildSeriesId);
        Assert.Equal(child2.Id, race2.SourceChildSeriesId);
        Assert.Contains(competitor.Id, race1.CompetitorIdsDiscardedInChild);
        Assert.Empty(race2.CompetitorIdsDiscardedInChild);

        // The saved results record each column's child series, for column separators.
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(
            _context.HistoricalResults.Single(r => r.SeriesId == summary.Id && r.IsCurrent).Results);
        Assert.Equal(child1.Id, saved.Races.Single(r => r.Id == child1RaceId).ChildSeriesId);
        Assert.Equal(child2.Id, saved.Races.Single(r => r.Id != child1RaceId).ChildSeriesId);
    }

    // An HMS series: Race 1 in heats A and B. The saved results have one column for the RaceSet,
    // with its heats, and each score says which heat the boat was scored in.
    [Fact]
    public async Task UpdateSeriesResults_HmsSeries_SavesOneColumnPerRaceSetWithItsHeats()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var fleet = _context.Fleets.First();
        var boatClass = _context.BoatClasses.First();
        var competitors = Enumerable.Range(1, 4)
            .Select(i => new Database.Entities.Competitor
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"Hms{i}", SailNumber = $"H{i}",
                BoatClass = boatClass, IsActive = true
            })
            .ToList();
        _context.Competitors.AddRange(competitors);

        var series = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "HMS event", UrlName = "hms-event", Season = season,
            Type = Database.Entities.SeriesType.Regatta,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };
        var raceSet = new Database.Entities.RaceSet
        {
            Id = Guid.NewGuid(), ClubId = clubId, SeriesId = series.Id, Number = 1,
            Settings = "{\"HeatScoring\":\"Separately\"}"
        };
        Database.Entities.Race Heat(string name, int rank, params Database.Entities.Competitor[] finishers)
        {
            var race = new Database.Entities.Race
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"Race 1 Heat {name}", Fleet = fleet,
                Date = new DateTime(2026, 6, 6), Order = 3 - rank,
                RaceSetId = raceSet.Id, StartName = name, StartRank = rank,
                Scores = finishers.Select((c, i) => new Database.Entities.Score
                {
                    Id = Guid.NewGuid(), CompetitorId = c.Id, Place = i + 1
                }).ToList()
            };
            series.RaceSeries.Add(new Database.Entities.SeriesRace { Race = race, Series = series });
            return race;
        }
        var heatA = Heat("A", 1, competitors[0], competitors[1]);
        var heatB = Heat("B", 2, competitors[2], competitors[3]);
        _context.Series.Add(series);
        _context.RaceSets.Add(raceSet);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var hmsSystem = Scoring.Scenarios.SharedBaseSystems.Create(Api.Enumerations.ScoringCalculatorType.Hms2022);
        _mockScoringService
            .Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(hmsSystem);
        _mockScoringCalculatorFactory
            .Setup(f => f.CreateScoringCalculatorAsync(It.IsAny<ScoringSystem>()))
            .ReturnsAsync(ScoringCalculatorRegistry.CreateCalculator(
                Api.Enumerations.ScoringCalculatorType.Hms2022, hmsSystem));

        await _service.UpdateSeriesResults(series.Id, "test", calculateParents: false);

        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatResults>(
            _context.HistoricalResults.Single(r => r.SeriesId == series.Id && r.IsCurrent).Results);
        var column = Assert.Single(saved.Races);
        Assert.Equal(raceSet.Id, column.Id);
        Assert.Equal(raceSet.Id, column.RaceSetId);
        Assert.Equal(1, column.RaceSetNumber);
        Assert.Equal("Race 1", column.Name);
        Assert.Equal(new[] { heatA.Id, heatB.Id }, column.Starts.Select(s => s.Id));
        Assert.Equal(new[] { "A", "B" }, column.Starts.Select(s => s.StartName));
        var heatBWinner = saved.CalculatedScores.Single(s => s.CompetitorId == competitors[2].Id).Scores.Single();
        Assert.Equal(raceSet.Id, heatBWinner.RaceId);
        Assert.Equal("B", heatBWinner.StartName);
        Assert.Equal(1m, heatBWinner.ScoreValue);

        var chart = Newtonsoft.Json.JsonConvert.DeserializeObject<FlatChartData>(
            _context.SeriesChartResults.Single(r => r.SeriesId == series.Id && r.IsCurrent).Results);
        Assert.Equal(raceSet.Id, Assert.Single(chart.Races).Id);
        Assert.All(chart.Entries, e => Assert.Equal(raceSet.Id, e.RaceId));
    }

    // Competitor stats read Scores.RaceSetPlace for heats: the place in the RaceSet, on the score
    // the boat was scored on. Heats run on: B1 is promoted, so its heat B finish has none.
    [Fact]
    public async Task UpdateSeriesResults_HmsSeries_StoresEachBoatsRaceSetPlaceOnItsScoredHeat()
    {
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var fleet = _context.Fleets.First();
        var boatClass = _context.BoatClasses.First();
        var boats = new[] { "A1", "A2", "B1", "B2", "B3" }.ToDictionary(n => n, n => new Database.Entities.Competitor
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = n, SailNumber = n, BoatClass = boatClass, IsActive = true
        });
        _context.Competitors.AddRange(boats.Values);

        var series = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "HMS places", UrlName = "hms-places", Season = season,
            Type = Database.Entities.SeriesType.Regatta,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };
        var raceSet = new Database.Entities.RaceSet
        {
            Id = Guid.NewGuid(), ClubId = clubId, SeriesId = series.Id, Number = 2,
            Settings = "{\"HeatScoring\":\"RunOn\"}"
        };
        var scores = new Dictionary<string, Database.Entities.Score>();
        void Heat(string name, int rank, params (string Boat, int? Place, string Code)[] results)
        {
            var race = new Database.Entities.Race
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"Race 2 Heat {name}", Fleet = fleet,
                Date = new DateTime(2026, 6, 6), Order = 3 - rank,
                RaceSetId = raceSet.Id, StartName = name, StartRank = rank,
                Scores = results.Select(r => scores[$"{r.Boat} in {name}"] = new Database.Entities.Score
                {
                    Id = Guid.NewGuid(), CompetitorId = boats[r.Boat].Id, Place = r.Place, Code = r.Code,
                    RaceSetPlace = 99 // stale: every heat score is rewritten
                }).ToList()
            };
            series.RaceSeries.Add(new Database.Entities.SeriesRace { Race = race, Series = series });
        }
        Heat("B", 2, ("B1", 1, null), ("B2", 2, null), ("B3", null, "DNF"));
        Heat("A", 1, ("A1", 1, null), ("B1", 2, null), ("A2", 3, null));
        _context.Series.Add(series);
        _context.RaceSets.Add(raceSet);
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var hmsSystem = Scoring.Scenarios.SharedBaseSystems.Create(Api.Enumerations.ScoringCalculatorType.Hms2022);
        _mockScoringService
            .Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(hmsSystem);
        _mockScoringCalculatorFactory
            .Setup(f => f.CreateScoringCalculatorAsync(It.IsAny<ScoringSystem>()))
            .ReturnsAsync(ScoringCalculatorRegistry.CreateCalculator(
                Api.Enumerations.ScoringCalculatorType.Hms2022, hmsSystem));

        await _service.UpdateSeriesResults(series.Id, "test", calculateParents: false);

        int? Stored(string key) => _context.Scores.AsNoTracking().Single(s => s.Id == scores[key].Id).RaceSetPlace;
        Assert.Equal(1, Stored("A1 in A"));
        Assert.Equal(2, Stored("B1 in A"));
        Assert.Equal(3, Stored("A2 in A"));
        Assert.Null(Stored("B1 in B"));
        Assert.Equal(4, Stored("B2 in B"));
        Assert.Null(Stored("B3 in B"));
    }

    [Fact]
    public async Task UpdateSeriesResults_SummaryUsingChildScores_AddsMissedEveryRaceScoreForAbsentCompetitors()
    {
        // Arrange: a summary of two child series; each child has a different competitor.
        var clubId = _context.Clubs.First().Id;
        var season = _context.Seasons.First();
        var fleet = _context.Fleets.First();
        var competitorA = _context.Competitors.First();
        var competitorB = new Database.Entities.Competitor
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Second", SailNumber = "2", IsActive = true
        };
        _context.Competitors.Add(competitorB);

        Database.Entities.Series MakeChild(string name, Guid competitorId)
        {
            var race = new Database.Entities.Race
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = $"{name} race", Fleet = fleet,
                Date = new DateTime(2026, 6, 6),
                Scores = new List<Database.Entities.Score>()
            };
            race.Scores.Add(new Database.Entities.Score
            {
                Id = Guid.NewGuid(), CompetitorId = competitorId, RaceId = race.Id, Place = 1
            });
            var child = new Database.Entities.Series
            {
                Id = Guid.NewGuid(), ClubId = clubId, Name = name, UrlName = name, Season = season,
                Type = Database.Entities.SeriesType.Standard,
                RaceSeries = new List<Database.Entities.SeriesRace>(),
                ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
                ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
            };
            child.RaceSeries.Add(new Database.Entities.SeriesRace { Race = race, Series = child });
            _context.HistoricalResults.Add(new Database.Entities.HistoricalResults
            {
                Id = Guid.NewGuid(), SeriesId = child.Id, IsCurrent = true, Created = DateTime.UtcNow,
                Results = Newtonsoft.Json.JsonConvert.SerializeObject(new FlatResults
                {
                    CalculatedScores = new[]
                    {
                        new FlatSeriesScore { CompetitorId = competitorId, Rank = 1, TotalScore = 1m }
                    }
                })
            });
            return child;
        }

        var child1 = MakeChild("child-1", competitorA.Id);
        var child2 = MakeChild("child-2", competitorB.Id);
        var summary = new Database.Entities.Series
        {
            Id = Guid.NewGuid(), ClubId = clubId, Name = "Summary", UrlName = "summary", Season = season,
            Type = Database.Entities.SeriesType.Summary,
            SummaryRollupMode = Api.Enumerations.SummaryRollupMode.ChildScoreAsRace,
            RaceSeries = new List<Database.Entities.SeriesRace>(),
            ChildLinks = new List<Database.Entities.SeriesToSeriesLink>(),
            ParentLinks = new List<Database.Entities.SeriesToSeriesLink>()
        };
        _context.Series.AddRange(child1, child2, summary);
        _context.SeriesToSeriesLinks.AddRange(
            new Database.Entities.SeriesToSeriesLink { ParentSeriesId = summary.Id, ChildSeriesId = child1.Id },
            new Database.Entities.SeriesToSeriesLink { ParentSeriesId = summary.Id, ChildSeriesId = child2.Id });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var system = new ScoringSystem { Id = Guid.NewGuid(), ScoreCodes = new List<ScoreCode>() };
        _mockScoringService
            .Setup(s => s.GetScoringSystemFromCacheAsync(It.IsAny<Series>()))
            .ReturnsAsync(system);
        _mockScoringService
            .Setup(s => s.GetScoringSystemsFromCacheAsync(It.IsAny<IList<Series>>()))
            .ReturnsAsync((IList<Series> list) => list.ToDictionary(s => s.Id, _ => system));
        _mockCalculator
            .Setup(c => c.CalculateAbsentCompetitorScore(It.IsAny<Series>()))
            .Returns(5m);
        Series scoredSeries = null;
        _mockCalculator
            .Setup(c => c.CalculateResults(It.Is<Series>(s => s.Id == summary.Id)))
            .Callback<Series>(s => scoredSeries = s)
            .Returns(new SeriesResults { Results = new Dictionary<Competitor, SeriesCompetitorResults>() });

        // Act
        await _service.UpdateSeriesResults(summary.Id, "test", calculateParents: false);

        // Assert
        Assert.NotNull(scoredSeries);
        var race1 = scoredSeries.Races.Single(r => r.Id == child1.Id);
        var race2 = scoredSeries.Races.Single(r => r.Id == child2.Id);
        var absentInRace1 = race1.Scores.Single(s => s.CompetitorId == competitorB.Id);
        var absentInRace2 = race2.Scores.Single(s => s.CompetitorId == competitorA.Id);
        Assert.Equal("DNC", absentInRace1.Code);
        Assert.Equal(5m, absentInRace1.PresetScoreValue);
        Assert.Equal(5m, absentInRace2.PresetScoreValue);
        Assert.Equal(1m, race1.Scores.Single(s => s.CompetitorId == competitorA.Id).PresetScoreValue);
        _mockScoringService.Verify(
            s => s.GetScoringSystemsFromCacheAsync(It.Is<IList<Series>>(l => l.Count == 2)),
            Times.Once);
    }

    [Fact]
    public async Task GetHistoricalResults_ClubWithoutWindUnits_ConvertsWindToKnots()
    {
        var club = _context.Clubs.First();
        club.WeatherSettings = new Database.Entities.WeatherSettings();
        var seriesId = _context.Series.First(s => s.ClubId == club.Id).Id;
        _context.HistoricalResults.Add(new Database.Entities.HistoricalResults
        {
            Id = Guid.NewGuid(), SeriesId = seriesId, IsCurrent = true, Created = DateTime.UtcNow,
            Results = Newtonsoft.Json.JsonConvert.SerializeObject(new FlatResults
            {
                Races = new List<FlatRace>
                {
                    new() { Id = Guid.NewGuid(), WindSpeedMeterPerSecond = 5m, WindGustMeterPerSecond = 8m }
                }
            })
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);
        _mockConversionService.Setup(c => c.MeterPerSecond).Returns("MetersPerSecond");
        _mockConversionService
            .Setup(c => c.Convert(It.IsAny<decimal?>(), "MetersPerSecond", "knots"))
            .Returns((decimal? measure, string _, string _) => measure * 2);

        var results = await _service.GetHistoricalResults(club.Id, seriesId);

        var race = results.Races.Single();
        Assert.Equal("10", race.WindSpeed);
        Assert.Equal("16", race.WindGust);
        Assert.Equal("knots", race.WindSpeedUnits);
    }

    // A stage carrying results forward from the deleted one stops, and is scored again so its
    // saved results drop the carried races.
    [Fact]
    public async Task Delete_StageOthersCarryFrom_ClearsTheirPointerAndRescoresThem()
    {
        var carrying = _context.Series.First(s => s.Id != _fakeSeries.Id);
        _context.TeamStages.Add(new SailScores.Database.Entities.TeamStage
        {
            SeriesId = carrying.Id,
            CarryForwardFromSeriesId = _fakeSeries.Id
        });
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.Delete(_fakeSeries.Id);

        Assert.Null((await _context.TeamStages.SingleAsync(s => s.SeriesId == carrying.Id,
            TestContext.Current.CancellationToken)).CarryForwardFromSeriesId);
        Assert.NotNull((await _context.Series.SingleAsync(s => s.Id == carrying.Id,
            TestContext.Current.CancellationToken)).UpdatedDate);
    }

    [Fact]
    public async Task Delete_SeriesWithRaceSet_DeletesRaceSetAndKeepsRaceAsOrdinary()
    {
        var race = _context.Races.Single(r => r.SeriesRaces.Any(sr => sr.SeriesId == _fakeSeries.Id));
        var raceSet = new SailScores.Database.Entities.RaceSet
        {
            Id = Guid.NewGuid(),
            ClubId = _fakeSeries.ClubId,
            SeriesId = _fakeSeries.Id,
            Number = 1
        };
        _context.RaceSets.Add(raceSet);
        race.RaceSetId = raceSet.Id;
        race.StartName = "A";
        race.StartRank = 1;
        await _context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await _service.Delete(_fakeSeries.Id);

        Assert.False(await _context.RaceSets.AnyAsync(rs => rs.Id == raceSet.Id, TestContext.Current.CancellationToken));
        var kept = await _context.Races.SingleAsync(r => r.Id == race.Id, TestContext.Current.CancellationToken);
        Assert.Null(kept.RaceSetId);
        Assert.Null(kept.StartName);
        Assert.Null(kept.StartRank);
    }
}
