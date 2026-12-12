using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Localization;
using Moq;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Web.Resources;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class RegattaShareServiceTests
{
    private readonly RegattaShareService _service;
    private readonly Club _club = new()
    {
        Id = Guid.NewGuid(),
        Name = "Lake Sailing Club",
        DefaultDateFormat = "yyyy-MM-dd"
    };

    public RegattaShareServiceTests()
    {
        var localizer = new Mock<IStringLocalizer<SharedResource>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns((string key, object[] args) => new LocalizedString(key, string.Format(key, args)));
        var stories = ShareStories.StoryTestUtilities.MakeStoryService();
        _service = new RegattaShareService(localizer.Object, new SeriesShareService(localizer.Object, stories), stories);
    }

    private static Regatta MakeRegatta(params (string Fleet, int RaceCount, string[] Names)[] fleets)
    {
        var season = new Season { Name = "2026", UrlName = "2026" };
        var regatta = new Regatta
        {
            Name = "Spring Regatta",
            Season = season,
            StartDate = new DateTime(2026, 5, 1),
            EndDate = new DateTime(2026, 5, 2),
            Fleets = new List<Fleet>(),
            Series = new List<Series>()
        };
        foreach (var (fleetName, raceCount, names) in fleets)
        {
            var competitors = names.Select(n => new Competitor { Id = Guid.NewGuid(), Name = n }).ToList();
            var fleet = new Fleet { Id = Guid.NewGuid(), Name = fleetName, Competitors = competitors };
            regatta.Fleets.Add(fleet);

            var flat = competitors.Select(c => new FlatCompetitor { Id = c.Id, Name = c.Name }).ToList();
            regatta.Series.Add(new Series
            {
                Name = $"Spring Regatta {fleetName}",
                UrlName = fleetName.ToLowerInvariant().Replace(' ', '-'),
                FleetId = fleet.Id,
                FlatResults = new FlatResults
                {
                    NumberOfSailedRaces = raceCount,
                    Competitors = flat,
                    CalculatedScores = flat
                        .Select((c, i) => new FlatSeriesScore { CompetitorId = c.Id, Rank = i + 1 })
                        .ToList()
                }
            });
        }
        return regatta;
    }

    private static Regatta ThreeFleets() => MakeRegatta(
        ("ILCA 7", 6, new[] { "Jane Doe", "Sam Lee", "Wei Li" }),
        ("Opti", 5, new[] { "Ana Ruiz", "Pat Moe" }),
        ("420", 6, new[] { "Lee Park", "Kim Ito", "Al Bo", "Cy Do" }));

    [Fact]
    public void GetLinkPreview_ThreeFleets_TitleIsRegattaAndClub()
    {
        Assert.Equal("2026 Spring Regatta - Lake Sailing Club", _service.GetLinkPreview(ThreeFleets(), _club).Title);
    }

    [Fact]
    public void GetLinkPreview_ThreeFleets_GivesDatesBoatsAndEachFleetsFirstPlaceBiggestFirst()
    {
        var preview = _service.GetLinkPreview(ThreeFleets(), _club);

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 9 boats in 3 fleets. "
                + "First: Lee Park (420); Jane Doe (ILCA 7); Ana Ruiz (Opti).",
            preview.Description);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOff_ListsFleetsWithoutNamesOrImage()
    {
        _club.ShowResultsInLinkPreviews = false;

        var preview = _service.GetLinkPreview(ThreeFleets(), _club);

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 9 boats in 3 fleets: 420, ILCA 7 and Opti.",
            preview.Description);
        Assert.Null(preview.ImageVersion);
    }

    [Fact]
    public void GetLinkPreview_OneFleet_NamesTopThreeAfterRaces()
    {
        var regatta = MakeRegatta(("ILCA 7", 4, new[] { "Jane Doe", "Sam Lee", "Wei Li", "Al Bo" }));

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 4 boats. After 4 races: 1. Jane Doe, 2. Sam Lee, 3. Wei Li.",
            _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_NoRacesSailed_GivesDatesAndFleets()
    {
        var regatta = MakeRegatta(("ILCA 7", 0, new[] { "Jane Doe" }), ("Opti", 0, new[] { "Ana Ruiz" }));

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 2 boats in 2 fleets: ILCA 7 and Opti.",
            _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_OneDay_GivesOneDate()
    {
        var regatta = ThreeFleets();
        regatta.EndDate = regatta.StartDate;

        Assert.StartsWith("2026-05-01 · ", _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_NoRegattaDates_UsesRaceDates()
    {
        var regatta = ThreeFleets();
        regatta.StartDate = null;
        regatta.EndDate = null;
        regatta.Series[0].FlatResults.Races = new[]
        {
            new FlatRace { Date = new DateTime(2026, 5, 3) },
            new FlatRace { Date = new DateTime(2026, 5, 4) }
        };

        Assert.StartsWith("2026-05-03 – 2026-05-04 · ", _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_NoDatesOrBoats_SaysResultsAtClub()
    {
        var regatta = MakeRegatta();
        regatta.StartDate = null;
        regatta.EndDate = null;

        Assert.Equal(
            "2026 Spring Regatta results at Lake Sailing Club.",
            _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_BoatInTwoFleets_CountsItOnce()
    {
        var regatta = ThreeFleets();
        regatta.Fleets[1].Competitors.Add(regatta.Fleets[0].Competitors[0]);

        Assert.Contains("9 boats in 3 fleets", _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_LeadersTooLong_KeepsOnlyWholeLeadersThatFit()
    {
        var longName = new string('x', 50);
        var regatta = MakeRegatta(
            ("A", 3, new[] { longName + "1", "b" }),
            ("B", 3, new[] { longName + "2", "b" }),
            ("C", 3, new[] { longName + "3", "b" }));

        var description = _service.GetLinkPreview(regatta, _club).Description;

        Assert.True(description.Length <= 200);
        Assert.Contains(longName + "2 (B).", description);
        Assert.DoesNotContain(longName + "3", description);
    }

    [Fact]
    public void GetLinkPreview_MetaDescription_GivesCountsWithoutNames()
    {
        var meta = _service.GetLinkPreview(ThreeFleets(), _club).MetaDescription;

        Assert.Equal(
            "2026 Spring Regatta results at Lake Sailing Club: 2026-05-01 – 2026-05-02 · 9 boats in 3 fleets. "
                + "See full standings and scores.",
            meta);
        Assert.True(meta.Length <= 160);
    }

    [Fact]
    public void GetLinkPreview_WithResults_PicturesBiggestFleetWithResults()
    {
        var regatta = ThreeFleets();
        regatta.Series[2].FlatResults.NumberOfSailedRaces = 0;

        var preview = _service.GetLinkPreview(regatta, _club);

        Assert.Equal("ilca-7", preview.ImageSeriesUrlName);
        Assert.Equal("2026", preview.ImageSeasonUrlName);
        Assert.NotNull(preview.ImageVersion);
        Assert.Contains("ILCA 7", preview.ImageAlt);
    }

    [Theory]
    [InlineData("Fall Regatta - Gold Fleet", "Fall Regatta - Silver Fleet", "Gold and Silver")]
    [InlineData("2026 Jr Champs - Optis", "2026 Jr Champs - 420s", "420s and Optis")]
    [InlineData("U15 Boys Fin Miami", "U17 Boys Foil Miami", "U15 Boys Fin and U17 Boys Foil")]
    [InlineData("ILCA 4s", "C420s", "C420s and ILCA 4s")]
    [InlineData("MC Scow", "MC Scow Juniors", "MC Scow and MC Scow Juniors")]
    public void GetLinkPreview_FleetNamesShareWords_DropsTheSharedWords(string first, string second, string expected)
    {
        _club.ShowResultsInLinkPreviews = false;
        var regatta = MakeRegatta((first, 0, new[] { "Jane Doe" }), (second, 0, new[] { "Ana Ruiz" }));

        Assert.EndsWith($"2 fleets: {expected}.", _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_FleetHasNickName_UsesIt()
    {
        _club.ShowResultsInLinkPreviews = false;
        var regatta = ThreeFleets();
        regatta.Fleets[1].NickName = "Optimist";

        Assert.EndsWith(": 420, ILCA 7 and Optimist.", _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_FleetHasStory_TellsItByFleetThenOtherFleetsFirstPlaces()
    {
        var regatta = ThreeFleets();
        var sweep = new ShareStories.StorySeries("Ana", "Pat").Race("Ana Pat").Race("Ana Pat").Race("Ana Pat").Build();
        regatta.Series[1].FlatResults = sweep.FlatResults;

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 9 boats in 3 fleets. Opti: Ana won all 3 races. "
                + "First: Lee Park (420); Jane Doe (ILCA 7).",
            _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_NamesHiddenWithStory_ListsFleetsThenStoryBySailNumber()
    {
        _club.ShowResultsInLinkPreviews = false;
        var regatta = ThreeFleets();
        regatta.Series[1].FlatResults = new ShareStories.StorySeries("Ana", "Pat")
            .Race("Ana Pat").Race("Ana Pat").Race("Ana Pat").Build().FlatResults;

        Assert.Equal(
            "2026-05-01 – 2026-05-02 · 9 boats in 3 fleets: 420, ILCA 7 and Opti. Opti: #101 won all 3 races.",
            _service.GetLinkPreview(regatta, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_PlaceChangeInFleet_IsNotTold()
    {
        var regatta = MakeRegatta(("ILCA 7", 3, new[] { "Ana", "Ben", "Cy" }));
        regatta.Series[0].FlatResults = new ShareStories.StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Cy Ana").Race("Ben Cy Ana")
            .Trend("Ben", 1)
            .EndingOn(ShareStories.StoryTestUtilities.Today)
            .Build().FlatResults;

        Assert.DoesNotContain("up to first", _service.GetLinkPreview(regatta, _club).Description);
    }
}
