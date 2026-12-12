using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using SailScores.Core.Model;
using SailScores.Web.Services.ShareStories;
using Xunit;
using static SailScores.Test.Unit.Web.Services.ShareStories.StoryTestUtilities;

namespace SailScores.Test.Unit.Web.Services.ShareStories;

public class ShareStoryServiceTests
{
    private readonly Club _club = new() { Name = "Lake Sailing Club", ShowResultsInLinkPreviews = true };

    private class FixedCheck : IShareStoryCheck
    {
        private readonly ShareStory _story;
        public FixedCheck(string name, int strength) => _story = new ShareStory(name, strength, name);
        public ShareStory Check(ShareStoryContext context) => _story;
    }

    private class BrokenCheck : IShareStoryCheck
    {
        public ShareStory Check(ShareStoryContext context) => throw new InvalidOperationException();
    }

    private static ShareStoryService MakeService(params IShareStoryCheck[] checks) =>
        new(checks, MakeLocalizer(), TimeProvider.System, NullLogger<ShareStoryService>.Instance);

    private static Series AnySeries() => new StorySeries("Ana", "Ben").Race("Ana Ben").Build();

    [Fact]
    public void GetStory_SeveralStories_PicksStrongest()
    {
        var service = MakeService(new FixedCheck("weak", 10), new FixedCheck("strong", 70), new FixedCheck("middle", 40));

        Assert.Equal("strong", service.GetStory(AnySeries(), _club, ShareStoryKind.Series).Text);
    }

    [Fact]
    public void GetStory_EquallyStrong_PicksFirstRegistered()
    {
        var service = MakeService(new FixedCheck("first", 50), new FixedCheck("second", 50));

        Assert.Equal("first", service.GetStory(AnySeries(), _club, ShareStoryKind.Series).Text);
    }

    [Fact]
    public void GetStory_CheckThrows_UsesTheOthers()
    {
        var service = MakeService(new BrokenCheck(), new FixedCheck("fine", 20));

        Assert.Equal("fine", service.GetStory(AnySeries(), _club, ShareStoryKind.Series).Text);
    }

    [Fact]
    public void GetStory_NoRacesSailed_IsNull()
    {
        var series = new StorySeries("Ana", "Ben").Build();

        Assert.Null(MakeService(new FixedCheck("any", 50)).GetStory(series, _club, ShareStoryKind.Series));
    }

    [Fact]
    public void GetStory_ClubHidesNames_ChecksGetSailNumbers()
    {
        _club.ShowResultsInLinkPreviews = false;
        var series = new StorySeries("Ana", "Ben").Race("Ana Ben").Race("Ana Ben").Race("Ana Ben").Build();

        Assert.Equal("#101 won all 3 races", MakeStoryService().GetStory(series, _club, ShareStoryKind.Series).Text);
    }

    [Fact]
    public void GetStory_SameResultsTwice_SameStory()
    {
        var series = new StorySeries("Ana", "Ben", "Cy").Race("Ana Ben Cy").Race("Ben Ana Cy").Build();
        var service = MakeStoryService();

        Assert.Equal(
            service.GetStory(series, _club, ShareStoryKind.Series),
            service.GetStory(series, _club, ShareStoryKind.Series));
    }

    // Sites keep the text they first read, so no story may say what's happening now.
    [Fact]
    public void GetStory_EveryCheck_StaysTrueAfterRacingEnds()
    {
        var service = MakeStoryService();
        var stories = new List<ShareStory>();
        foreach (var series in StoryScenarios())
        {
            foreach (var namesShown in new[] { true, false })
            {
                _club.ShowResultsInLinkPreviews = namesShown;
                stories.Add(service.GetStory(series, _club, ShareStoryKind.Series));
                stories.Add(service.GetStory(series, _club, ShareStoryKind.Regatta));
            }
        }

        var texts = stories.Where(s => s != null).Select(s => s.Text).Distinct().ToList();
        Assert.NotEmpty(texts);
        Assert.All(texts, text => Assert.DoesNotMatch(
            new Regex(@"\b(lead|leads|leading|now|currently|this week|this weekend|today|yesterday)\b", RegexOptions.IgnoreCase),
            text));
    }

    // At least one series for each check.
    private static IEnumerable<Series> StoryScenarios()
    {
        yield return new StorySeries("Ana", "Ben").Race("Ana Ben").Race("Ana Ben").Race("Ana Ben").Build();
        yield return new StorySeries("Ana", "Ben", "Cy", "Di", "Ed").Race("Ana Ben Cy Di Ed").Race("Ben Ana Cy Di Ed").Build();
        yield return new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy").Standing("Ana", 1, 5).Standing("Ben", 2, 5).Build();
        yield return new StorySeries("Ana", "Ben", "Cy").Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy").Build();
        yield return new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Cy Ana").Race("Ben Cy Ana").Trend("Ben", 1).EndingOn(Today).Build();
        yield return new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ana Ben Cy Di").Race("Ben Ana Cy Di").Race("Cy Ana Ben Di").Race("Di Ana Ben Cy").Race("Ana Cy Ben Di")
            .Build();
        yield return new StorySeries("Ana", "Ben").Race("Ana Ben", 1.5m).Race("Ana Ben", 2m).Race("Ben Ana", 2m).Build();
        yield return new StorySeries("Ana", "Ben").Race("Ana Ben", 9m).Race("Ben Ana", 10m).Build();
        yield return new StorySeries("Ana", "Ben").Race("Ana Ben", 5m, 14m).Race("Ben Ana", 5m, 14m).Build();
        yield return new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Ben Cy")
            .Standing("Ana", 1, 5).Standing("Ben", 2, 6).AllRacesTotal("Ana", 9).AllRacesTotal("Ben", 7).Build();
        yield return new StorySeries("Ana", "Ben", "Cy")
            .Race("Ana Ben Cy").Race("Ben Ana Cy").Race("Ana Cy Ben").Race("Cy Ana Ben").Race("Ana Ben Cy").Build();
        yield return new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ben Ana Cy Di").Race("Ana Ben Cy Di").Race("Ana Cy Ben Di").Race("Ana Ben Di Cy")
            .Race("Cy Ana Ben Di").Race("Ana Ben Cy Di").Race("Ana Di Ben Cy").Race("Ana Ben Cy Di")
            .Build();
        yield return new StorySeries("Ana", "Ben", "Cy", "Di")
            .Race("Ben Ana Cy Di").Race("Cy Ana Di Ben").Race("Di Ana Ben Cy").Race("Ben Ana Cy Di").Race("Cy Ana Di Ben")
            .Build();
        yield return new StorySeries("Ana", "Ben")
            .Race("Ana Ben", 2.5m, date: new DateTime(2026, 10, 30), direction: 300m)
            .Race("Ben Ana", 9m, date: new DateTime(2026, 10, 31), direction: 120m)
            .Race("Ana Ben", 5m, date: new DateTime(2026, 10, 31), direction: 30m)
            .Build();
    }
}
