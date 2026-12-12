using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Localization;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Resources;
using SailScores.Web.Services;
using Xunit;

namespace SailScores.Test.Unit.Web.Services;

public class SeriesShareImageModelTests
{
    private readonly SeriesShareService _service;
    private readonly Club _club = new() { Id = Guid.NewGuid(), Name = "Lake Sailing Club" };

    public SeriesShareImageModelTests()
    {
        var localizer = new Mock<IStringLocalizer<SharedResource>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns((string key, object[] args) => new LocalizedString(key, string.Format(key, args)));
        _service = new SeriesShareService(localizer.Object, ShareStories.StoryTestUtilities.MakeStoryService());
    }

    private static Series MakeSeries(int boats, SeriesResultsTemplate template = null, int races = 6)
    {
        var competitors = Enumerable.Range(1, boats)
            .Select(i => new FlatCompetitor
            {
                Id = Guid.NewGuid(),
                Name = $"Name {i}",
                SailNumber = $"Sail {i}",
                BoatName = $"Boat {i}",
                AlternativeSailNumber = $"Alt {i}"
            })
            .ToList();
        return new Series
        {
            Name = "ILCA 4",
            Season = new Season { Name = "2026" },
            SeriesResultsTemplate = template,
            FlatResults = new FlatResults
            {
                NumberOfSailedRaces = races,
                Competitors = competitors,
                CalculatedScores = competitors
                    .Select((c, i) => new FlatSeriesScore { CompetitorId = c.Id, Rank = i + 1, TotalScore = (i + 1) * 2.5m })
                    .ToList()
            }
        };
    }

    private SeriesShareImageModel GetWide(Series series) =>
        _service.GetImageModel(series, _club, SeriesShareImageVariant.Wide);

    private SeriesShareImageModel GetTall(Series series) =>
        _service.GetImageModel(series, _club, SeriesShareImageVariant.Tall);

    private static IEnumerable<string> AllText(SeriesShareImageModel model) =>
        model.Rows.SelectMany(r => new[] { r.Name, r.Detail }).Where(t => t != null);

    [Fact]
    public void GetImageModel_ClubSettingOff_ReturnsNull()
    {
        _club.ShowResultsInLinkPreviews = false;

        Assert.Null(GetWide(MakeSeries(3)));
        Assert.Null(GetTall(MakeSeries(3)));
    }

    [Fact]
    public void GetLinkPreview_ClubSettingOff_HasNoImageVersion()
    {
        _club.ShowResultsInLinkPreviews = false;

        Assert.Null(_service.GetLinkPreview(MakeSeries(3), _club).ImageVersion);
    }

    [Fact]
    public void GetImageModel_Wide_ShowsTopFiveAndSaysItIsCutOff()
    {
        var model = GetWide(MakeSeries(8));

        Assert.Equal(new[] { "1", "2", "3", "4", "5" }, model.Rows.Select(r => r.Rank));
        Assert.Equal("Top 5 of 8. See all at SailScores.", model.CutOffText);
    }

    [Fact]
    public void GetImageModel_Tall_ShowsTwentyFiveAndSaysItIsCutOff()
    {
        var model = GetTall(MakeSeries(30));

        Assert.Equal(25, model.Rows.Count);
        Assert.Equal("Top 25 of 30. See all at SailScores.", model.CutOffText);
    }

    [Fact]
    public void GetImageModel_AllBoatsFit_HasNoCutOffText()
    {
        Assert.Null(GetWide(MakeSeries(5)).CutOffText);
        Assert.Null(GetTall(MakeSeries(25)).CutOffText);
    }

    [Fact]
    public void GetImageModel_NameHiddenByResultsView_NeverShowsName()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Always,
            BoatNameVisibility = ColumnVisibility.Hidden
        };

        foreach (var model in new[] { GetWide(MakeSeries(3, template)), GetTall(MakeSeries(3, template)) })
        {
            Assert.Equal("Sail 1", model.Rows[0].Name);
            Assert.DoesNotContain(AllText(model), t => t.StartsWith("Name") || t.StartsWith("Boat"));
        }
    }

    [Fact]
    public void GetImageModel_AllCompetitorColumnsHidden_ShowsOnlyPlaceAndTotal()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Hidden,
            BoatNameVisibility = ColumnVisibility.Hidden,
            AlternativeSailNumberVisibility = ColumnVisibility.Hidden
        };

        var row = GetWide(MakeSeries(3, template)).Rows[0];

        Assert.Null(row.Name);
        Assert.Null(row.Detail);
        Assert.Equal("1", row.Rank);
        Assert.Equal("2.5", row.Total);
    }

    [Fact]
    public void GetImageModel_ColumnOnLargerScreens_ShowsOnWideButNotTall()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.OnLargerScreens,
            SailNumberVisibility = ColumnVisibility.Always,
            BoatNameVisibility = ColumnVisibility.Hidden
        };
        var series = MakeSeries(3, template);

        Assert.Equal("Name 1", GetWide(series).Rows[0].Name);
        Assert.Equal("Sail 1", GetWide(series).Rows[0].Detail);
        Assert.Equal("Sail 1", GetTall(series).Rows[0].Name);
        Assert.DoesNotContain(AllText(GetTall(series)), t => t.StartsWith("Name"));
    }

    [Fact]
    public void GetImageModel_TallWithSailNumberAlwaysShown_ShowsSailNumberBesideName()
    {
        var row = GetTall(MakeSeries(3)).Rows[0];

        Assert.Equal("Name 1", row.Name);
        Assert.Equal("Sail 1", row.Detail);
    }

    [Fact]
    public void GetImageModel_TallWithSailNumberOnLargerScreens_ShowsOnlyName()
    {
        var template = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Always,
            SailNumberVisibility = ColumnVisibility.OnLargerScreens,
            BoatNameVisibility = ColumnVisibility.OnLargerScreens
        };

        var row = GetTall(MakeSeries(3, template)).Rows[0];

        Assert.Equal("Name 1", row.Name);
        Assert.Null(row.Detail);
    }

    [Fact]
    public void GetImageModel_TiedCompetitors_ShowRanksFromResults()
    {
        var series = MakeSeries(3);
        var scores = series.FlatResults.CalculatedScores.ToList();
        scores[1].Rank = 1;

        Assert.Equal(new[] { "1", "1", "3" }, GetWide(series).Rows.Select(r => r.Rank));
    }

    [Fact]
    public void GetImageModel_UnscoredCompetitors_ShowBlankPlaceAndTotal()
    {
        var series = MakeSeries(2);
        foreach (var score in series.FlatResults.CalculatedScores)
        {
            score.Rank = null;
            score.TotalScore = null;
        }

        var model = GetWide(series);

        Assert.Equal(2, model.Rows.Count);
        Assert.All(model.Rows, r => Assert.Null(r.Rank));
        Assert.All(model.Rows, r => Assert.Equal(string.Empty, r.Total));
    }

    [Fact]
    public void GetImageModel_PercentSystemUnranked_ShowsMutedAverageLikeThePage()
    {
        var series = MakeSeries(1);
        series.FlatResults.IsPercentSystem = true;
        var score = series.FlatResults.CalculatedScores.Single();
        score.TotalScore = null;
        score.Average = 71.25m;

        var row = GetWide(series).Rows.Single();

        Assert.Equal("71.25", row.Total);
        Assert.True(row.TotalIsMuted);
    }

    [Fact]
    public void GetImageModel_NoCompetitors_SaysNoResultsYet()
    {
        var model = GetWide(MakeSeries(0));

        Assert.Equal("No results yet", model.EmptyText);
        Assert.Empty(model.Rows);
    }

    [Fact]
    public void GetImageModel_NoRacesSailed_SaysNoResultsYet()
    {
        Assert.Equal("No results yet", GetWide(MakeSeries(3, races: 0)).EmptyText);
    }

    [Fact]
    public void GetImageModel_SeriesNeverScored_SaysNoResultsYet()
    {
        var series = new Series { Name = "ILCA 4", Season = new Season { Name = "2026" } };

        Assert.Equal("No results yet", GetWide(series).EmptyText);
    }

    [Fact]
    public void GetImageModel_PreliminaryResults_SaysSo()
    {
        var series = MakeSeries(2);
        series.FlatResults.IsPreliminary = true;

        Assert.Equal("Preliminary", GetWide(series).PreliminaryText);
    }

    [Fact]
    public void GetImageModel_ResultsViewRenamesTotal_UsesPageHeader()
    {
        var template = new SeriesResultsTemplate { TotalHeader = "Net" };

        Assert.Equal("Net", GetWide(MakeSeries(2, template)).TotalHeader);
    }

    [Fact]
    public void GetImageModel_Summary_GivesRacesAndDatesSailed()
    {
        var series = MakeSeries(2, races: 12);
        series.FlatResults.Races = new[]
        {
            new FlatRace { Date = new DateTime(2026, 6, 1), State = RaceState.Raced },
            new FlatRace { Date = new DateTime(2026, 6, 14), State = RaceState.Raced },
            new FlatRace { Date = new DateTime(2026, 7, 1), State = RaceState.Scheduled }
        };

        var summary = GetWide(series).Summary;

        Assert.Equal(
            $"After 12 races · {new DateTime(2026, 6, 1):d} – {new DateTime(2026, 6, 14):d}",
            summary);
    }

    [Fact]
    public void GetImageModel_ClubDateFormat_SummaryUsesIt()
    {
        _club.DefaultDateFormat = "yyyy-MM-dd";
        var series = MakeSeries(2, races: 1);
        series.FlatResults.Races = new[] { new FlatRace { Date = new DateTime(2026, 6, 1), State = RaceState.Raced } };

        Assert.Equal("After 1 race · 2026-06-01", GetWide(series).Summary);
    }

    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public void GetImageModel_ClubLogo_NeedsSupporterAndViewAndLogo(
        bool isSupporter, bool viewShowsLogo, bool hasLogo, bool expectLogo)
    {
        var logoId = Guid.NewGuid();
        _club.UseAdvancedFeatures = isSupporter;
        _club.LogoFileId = hasLogo ? logoId : null;
        var template = new SeriesResultsTemplate { ShowClubLogo = viewShowsLogo };

        var model = GetWide(MakeSeries(2, template));

        Assert.Equal(expectLogo ? logoId : null, model.LogoFileId);
    }

    [Fact]
    public void GetLinkPreview_SameResults_KeepsImageVersion()
    {
        Assert.Equal(
            _service.GetLinkPreview(MakeSameSeries(), _club).ImageVersion,
            _service.GetLinkPreview(MakeSameSeries(), _club).ImageVersion);
    }

    private static Series MakeSameSeries() => MakeSeries(3);

    [Fact]
    public void GetLinkPreview_ResultsChange_ChangesImageVersion()
    {
        var series = MakeSeries(3);
        var before = _service.GetLinkPreview(series, _club).ImageVersion;

        series.FlatResults.CalculatedScores.First().TotalScore = 99;

        Assert.NotEqual(before, _service.GetLinkPreview(series, _club).ImageVersion);
    }

    [Fact]
    public void GetLinkPreview_ResultsViewHidesName_ChangesImageVersion()
    {
        var series = MakeSeries(3);
        var before = _service.GetLinkPreview(series, _club).ImageVersion;

        series.SeriesResultsTemplate = new SeriesResultsTemplate
        {
            CompetitorNameVisibility = ColumnVisibility.Hidden,
            SailNumberVisibility = ColumnVisibility.Always
        };

        Assert.NotEqual(before, _service.GetLinkPreview(series, _club).ImageVersion);
    }

    [Fact]
    public void GetLinkPreview_ChangeOnlyInTallRows_ChangesImageVersion()
    {
        var series = MakeSeries(10);
        var before = _service.GetLinkPreview(series, _club).ImageVersion;

        series.FlatResults.Competitors.Last().Name = "Changed";

        Assert.NotEqual(before, _service.GetLinkPreview(series, _club).ImageVersion);
    }

    [Fact]
    public void GetLinkPreview_ImageAlt_NamesSeriesWithoutCompetitors()
    {
        var alt = _service.GetLinkPreview(MakeSeries(3), _club).ImageAlt;

        Assert.Equal("2026 ILCA 4 standings at Lake Sailing Club after 6 races.", alt);
    }

    [Fact]
    public void GetLinkPreview_ImageAltOneRace_UsesSingular()
    {
        var alt = _service.GetLinkPreview(MakeSeries(3, races: 1), _club).ImageAlt;

        Assert.EndsWith("after 1 race.", alt);
    }

    [Fact]
    public void GetLinkPreview_ImageAltNoResults_SaysSo()
    {
        var alt = _service.GetLinkPreview(MakeSeries(0), _club).ImageAlt;

        Assert.EndsWith("no results yet.", alt);
    }
}
