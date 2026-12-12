using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Localization;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Web.Resources;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class SeriesShareServiceTests
{
    private readonly SeriesShareService _service;
    private readonly Club _club = new() { Id = Guid.NewGuid(), Name = "Lake Sailing Club" };

    public SeriesShareServiceTests()
    {
        var localizer = new Mock<IStringLocalizer<SharedResource>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns((string key, object[] args) => new LocalizedString(key, string.Format(key, args)));
        _service = new SeriesShareService(localizer.Object, ShareStories.StoryTestUtilities.MakeStoryService());
    }

    private static Series MakeSeries(
        int raceCount,
        SeriesResultsTemplate template,
        params (int? Rank, string Name, string Sail, string Boat)[] competitors)
    {
        var flat = competitors
            .Select(c => new FlatCompetitor
            {
                Id = Guid.NewGuid(),
                Name = c.Name,
                SailNumber = c.Sail,
                BoatName = c.Boat
            })
            .ToList();
        return new Series
        {
            Name = "ILCA 4",
            Season = new Season { Name = "2026" },
            SeriesResultsTemplate = template,
            FlatResults = new FlatResults
            {
                NumberOfSailedRaces = raceCount,
                Competitors = flat,
                CalculatedScores = flat
                    .Select((c, i) => new FlatSeriesScore { CompetitorId = c.Id, Rank = competitors[i].Rank })
                    .ToList()
            }
        };
    }

    private static (int? Rank, string Name, string Sail, string Boat)[] FourBoats() =>
        new (int?, string, string, string)[]
        {
            (1, "Jane Smith", "101", "Blue"),
            (2, "Sam Jones", "102", "Red"),
            (3, "Wei Li", "103", "Green"),
            (4, "Pat Fourth", "104", "White")
        };

    [Fact]
    public void GetLinkPreview_WithResults_NamesTopThreeAndRaceCount()
    {
        var preview = _service.GetLinkPreview(MakeSeries(12, null, FourBoats()), _club);

        Assert.Equal("2026 ILCA 4 - Lake Sailing Club", preview.Title);
        Assert.Equal("After 12 races: 1. Jane Smith, 2. Sam Jones, 3. Wei Li.", preview.Description);
    }

    [Fact]
    public void GetLinkPreview_WithResults_CaptionHasTitleThenLeaders()
    {
        var preview = _service.GetLinkPreview(MakeSeries(12, null, FourBoats()), _club);

        Assert.Equal(
            "2026 ILCA 4 - Lake Sailing Club\nAfter 12 races: 1. Jane Smith, 2. Sam Jones, 3. Wei Li.",
            preview.Caption);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOff_CaptionNamesNoOneAndHasNoImageFileName()
    {
        _club.ShowResultsInLinkPreviews = false;

        var preview = _service.GetLinkPreview(MakeSeries(5, null, FourBoats()), _club);

        Assert.DoesNotContain("Jane Smith", preview.Caption);
        Assert.Null(preview.ImageFileName);
    }

    [Fact]
    public void GetLinkPreview_UrlNamesWithSymbols_FileNameKeepsLettersDigitsAndDashes()
    {
        _club.Initials = "LSC";
        var series = MakeSeries(3, null, FourBoats());
        series.UrlName = "ilca 4/radial";
        series.Season.UrlName = "2026";

        Assert.Equal("LSC-2026-ilca-4-radial-results.png", _service.GetLinkPreview(series, _club).ImageFileName);
    }

    [Fact]
    public void GetLinkPreview_SeriesNameIncludesSeason_DoesNotRepeatSeason()
    {
        var series = MakeSeries(1, null, FourBoats());
        series.Name = "2026 ILCA 4";

        Assert.StartsWith("2026 ILCA 4 - ", _service.GetLinkPreview(series, _club).Title);
    }

    [Fact]
    public void GetLinkPreview_OneRace_UsesSingular()
    {
        var preview = _service.GetLinkPreview(MakeSeries(1, null, FourBoats()), _club);

        Assert.StartsWith("After 1 race:", preview.Description);
    }

    [Fact]
    public void GetLinkPreview_TiedLeaders_TellsTheTieThenShowsRanksFromResults()
    {
        var series = MakeSeries(3, null,
            (1, "Jane Smith", "101", null),
            (1, "Sam Jones", "102", null),
            (3, "Wei Li", "103", null));

        Assert.Equal(
            "Jane Smith and Sam Jones tied for first after 3 races. 1. Jane Smith, 1. Sam Jones, 3. Wei Li.",
            _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_StoryAndRaceDates_GivesDatesThenStory()
    {
        _club.DefaultDateFormat = "yyyy-MM-dd";
        var series = new ShareStories.StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy", date: new DateTime(2026, 10, 4))
            .Race("Ana Cy Ben", date: new DateTime(2026, 10, 11))
            .Race("Ana Ben Cy", date: new DateTime(2026, 10, 18))
            .Build();

        Assert.Equal(
            "2026-10-04 – 2026-10-18 · Ana won all 3 races. 1. Ana, 2. Ben, 3. Cy.",
            _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_StoryAndNamesHidden_TellsStoryWithSailNumbersAndListsNoOne()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = new ShareStories.StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ana Cy Ben").Race("Ana Ben Cy")
            .Build();

        var description = _service.GetLinkPreview(series, _club).Description;

        Assert.EndsWith("#101 won all 3 races.", description);
        Assert.DoesNotContain("Ana", description);
        Assert.DoesNotContain("Ben", description);
    }

    [Fact]
    public void GetLinkPreview_RaceDates_MetaDescriptionGivesThem()
    {
        _club.DefaultDateFormat = "yyyy-MM-dd";
        var series = new ShareStories.StorySeries("Ana", "Ben")
            .Race("Ana Ben", date: new DateTime(2026, 10, 4))
            .Race("Ben Ana", date: new DateTime(2026, 10, 11))
            .Build();

        Assert.StartsWith(
            "2026 ILCA 7 (2026-10-04 – 2026-10-11) sailing results at Lake Sailing Club",
            _service.GetLinkPreview(series, _club).MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_CompetitorNameHidden_UsesSailNumberAndNeverTheName()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Always,
            BoatNameVisibility = ColumnVisibility.Hidden
        };

        var description = _service.GetLinkPreview(MakeSeries(5, template, FourBoats()), _club).Description;

        Assert.Equal("After 5 races: 1. 101, 2. 102, 3. 103.", description);
        Assert.DoesNotContain("Smith", description);
    }

    [Fact]
    public void GetLinkPreview_NameAndSailHidden_UsesVisibleBoatName()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Hidden,
            BoatNameVisibility = ColumnVisibility.OnLargerScreens
        };

        var description = _service.GetLinkPreview(MakeSeries(5, template, FourBoats()), _club).Description;

        Assert.Equal("After 5 races: 1. Blue, 2. Red, 3. Green.", description);
    }

    [Fact]
    public void GetLinkPreview_AllCompetitorColumnsHidden_ListsNoLeaders()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Hidden,
            BoatNameVisibility = ColumnVisibility.Hidden,
            AlternativeSailNumberVisibility = ColumnVisibility.Hidden
        };

        var description = _service.GetLinkPreview(MakeSeries(5, template, FourBoats()), _club).Description;

        Assert.Equal("5 races, 4 competitors.", description);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOff_ListsNoLeaders()
    {
        _club.ShowResultsInLinkPreviews = false;

        var description = _service.GetLinkPreview(MakeSeries(5, null, FourBoats()), _club).Description;

        Assert.Equal("5 races, 4 competitors.", description);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOffWithDiscards_GivesCounts()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = MakeSeries(55, null, FourBoats());
        series.FlatResults.NumberOfDiscards = 11;

        Assert.Equal("55 races, 11 discards, 4 competitors.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOffOneOfEach_UsesSingular()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = MakeSeries(1, null, (1, "Jane Smith", "101", null));
        series.FlatResults.NumberOfDiscards = 1;

        Assert.Equal("1 race, 1 discard, 1 competitor.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_DiscardsKeptFromChildSeries_SaysUpTo()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = MakeSeries(9, null, FourBoats());
        series.FlatResults.NumberOfDiscards = 3;
        series.FlatResults.DiscardMethod = DiscardMethod.PreserveChildSeriesDiscards;

        Assert.Equal("9 races, up to 3 discards, 4 competitors.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOffPreliminary_SaysSo()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = MakeSeries(4, null, FourBoats());
        series.FlatResults.IsPreliminary = true;

        Assert.Equal("4 races (preliminary), 4 competitors.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_NoRacesSailed_GivesSeriesAndClubOnly()
    {
        var preview = _service.GetLinkPreview(MakeSeries(0, null, FourBoats()), _club);

        Assert.Equal("2026 ILCA 4 results at Lake Sailing Club.", preview.Description);
    }

    [Fact]
    public void GetLinkPreview_EmptySeries_GivesSeriesAndClubOnly()
    {
        var series = new Series { Name = "ILCA 4", Season = new Season { Name = "2026" } };

        var preview = _service.GetLinkPreview(series, _club);

        Assert.Equal("2026 ILCA 4 results at Lake Sailing Club.", preview.Description);
    }

    [Fact]
    public void GetLinkPreview_NoRankedCompetitors_ListsNoLeaders()
    {
        var series = MakeSeries(2, null, (null, "Jane Smith", "101", null), (null, "Sam Jones", "102", null));

        Assert.Equal("2 races, 2 competitors.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_UnrankedCompetitorsAfterLeader_AreLeftOut()
    {
        var series = MakeSeries(2, null, (1, "Jane Smith", "101", null), (null, "Sam Jones", "102", null));

        Assert.Equal("After 2 races: 1. Jane Smith.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_PreliminaryResults_SaysSo()
    {
        var series = MakeSeries(4, null, FourBoats());
        series.FlatResults.IsPreliminary = true;

        var description = _service.GetLinkPreview(series, _club).Description;

        Assert.StartsWith("After 4 races (preliminary): 1. Jane Smith", description);
    }

    [Fact]
    public void GetLinkPreview_PrefersAlternativeSailNumbers_UsesPageSailNumber()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Always,
            AlternativeSailNumberVisibility = ColumnVisibility.Hidden
        };
        var series = MakeSeries(1, template, (1, "Jane Smith", "101", null));
        series.FlatResults.Competitors.Single().AlternativeSailNumber = "ALT7";
        series.PreferAlternativeSailNumbers = true;

        Assert.Equal("After 1 race: 1. ALT7.", _service.GetLinkPreview(series, _club).Description);
    }

    [Fact]
    public void GetLinkPreview_LongNames_KeepsWholeLeadersThatFit()
    {
        var longName = new string('x', 80);
        var series = MakeSeries(5, null,
            (1, longName, "101", null),
            (2, longName, "102", null),
            (3, longName, "103", null));

        var description = _service.GetLinkPreview(series, _club).Description;

        Assert.Equal($"After 5 races: 1. {longName}, 2. {longName}.", description);
    }

    [Fact]
    public void GetLinkPreview_FirstNameTooLong_CutsWithoutSplittingCharacters()
    {
        var longName = string.Concat(Enumerable.Repeat("👩🏽‍⛵", 60));
        var series = MakeSeries(5, null, (1, longName, "101", null));

        var description = _service.GetLinkPreview(series, _club).Description;

        Assert.True(description.Length <= 200);
        Assert.EndsWith("…", description);
        var kept = description[..^1];
        Assert.Equal(0, (kept.Length - "After 5 races: 1. ".Length) % "👩🏽‍⛵".Length);
    }

    [Fact]
    public void GetLinkPreview_NamesContainCommas_SeparatesLeadersWithSemicolons()
    {
        var series = MakeSeries(5, null, (1, "Grosch, Ryan", "101", null), (2, "Wei Li", "102", null));

        var description = _service.GetLinkPreview(series, _club).Description;

        Assert.Equal("After 5 races: 1. Grosch, Ryan; 2. Wei Li.", description);
    }

    [Fact]
    public void GetLinkPreview_WithResults_MetaDescriptionGivesCountsWithoutNames()
    {
        var preview = _service.GetLinkPreview(MakeSeries(12, null, FourBoats()), _club);

        Assert.Equal(
            "2026 ILCA 4 sailing results at Lake Sailing Club: 12 races sailed, 4 competitors. "
                + "See full standings and scores.",
            preview.MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_OneRaceOneCompetitor_MetaDescriptionUsesSingular()
    {
        var series = MakeSeries(1, null, (1, "Jane Smith", "101", null));

        Assert.Contains(": 1 race sailed, 1 competitor.", _service.GetLinkPreview(series, _club).MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_SeriesNamedSeries_MetaDescriptionDoesNotRepeatTheWord()
    {
        var series = MakeSeries(3, null, FourBoats());
        series.Name = "Summer Series";

        Assert.StartsWith(
            "2026 Summer Series sailing results at ",
            _service.GetLinkPreview(series, _club).MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_SeriesNameIncludesSeason_MetaDescriptionDoesNotRepeatSeason()
    {
        var series = MakeSeries(3, null, FourBoats());
        series.Name = "2026 ILCA 4";

        Assert.StartsWith("2026 ILCA 4 sailing results", _service.GetLinkPreview(series, _club).MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_NoRacesSailed_MetaDescriptionSaysSo()
    {
        var series = new Series { Name = "ILCA 4", Season = new Season { Name = "2026" } };

        Assert.Equal(
            "2026 ILCA 4 sailing results at Lake Sailing Club. No races sailed yet.",
            _service.GetLinkPreview(series, _club).MetaDescription);
    }

    [Fact]
    public void GetLinkPreview_VeryLongSeriesName_MetaDescriptionIsCutToSearchLength()
    {
        var series = MakeSeries(3, null, FourBoats());
        series.Name = new string('x', 300);

        var metaDescription = _service.GetLinkPreview(series, _club).MetaDescription;

        Assert.True(metaDescription.Length <= 160);
        Assert.EndsWith("…", metaDescription);
    }

    [Fact]
    public void GetLinkPreview_ChineseNames_AreKept()
    {
        var series = MakeSeries(5, null, (1, "张继琸", "101", null), (2, "计项腾", "102", null));

        Assert.Equal("After 5 races: 1. 张继琸, 2. 计项腾.", _service.GetLinkPreview(series, _club).Description);
    }
}
