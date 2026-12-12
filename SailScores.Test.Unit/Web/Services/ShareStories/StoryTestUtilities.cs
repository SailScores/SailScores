using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Web.Resources;
using SailScores.Web.Services.ShareStories;

namespace SailScores.Test.Unit.Web.Services.ShareStories;

internal static class StoryTestUtilities
{
    public static readonly DateOnly Today = new(2026, 11, 3);

    // Fills in format arguments, so tests read the English text.
    public static IStringLocalizer<SharedResource> MakeLocalizer()
    {
        var localizer = new Mock<IStringLocalizer<SharedResource>>();
        localizer.Setup(l => l[It.IsAny<string>()])
            .Returns((string key) => new LocalizedString(key, key));
        localizer.Setup(l => l[It.IsAny<string>(), It.IsAny<object[]>()])
            .Returns((string key, object[] args) => new LocalizedString(key, string.Format(key, args)));
        return localizer.Object;
    }

    // The story service with every registered check, as the app builds it.
    public static IShareStoryService MakeStoryService(DateOnly? today = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton(MakeLocalizer());
        services.AddSingleton<IConversionService>(new ConversionService(NullLogger<ConversionService>.Instance));
        services.AddSingleton<TimeProvider>(new FixedTimeProvider(today ?? Today));
        services.AddSingleton<ILogger<ShareStoryService>>(NullLogger<ShareStoryService>.Instance);
        services.AddShareStories();
        return services.BuildServiceProvider().GetRequiredService<IShareStoryService>();
    }

    private class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTimeProvider(DateOnly today)
        {
            _now = new DateTimeOffset(today.ToDateTime(new TimeOnly(12, 0)), TimeSpan.Zero);
        }

        public override DateTimeOffset GetUtcNow() => _now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}

// Builds a low-point series from finishing orders, such as
// new StorySeries("A", "B", "C").Race("A B C").Race("B A C:DNF").Build().
// Totals add up places (a code scores boats + 1) and ranks follow totals, sharing ties,
// unless Standing sets them.
internal class StorySeries
{
    private readonly List<FlatCompetitor> _competitors;
    private readonly List<(FlatRace Race, string Order)> _races = new();
    private readonly Dictionary<string, (int? Rank, decimal? Total)> _standings = new();
    private readonly Dictionary<string, int> _trends = new();
    private readonly Dictionary<string, decimal> _allRaceTotals = new();
    private DateTime _nextDate = new(2026, 11, 1);

    public StorySeries(params string[] names)
    {
        _competitors = names
            .Select((n, i) => new FlatCompetitor { Id = Guid.NewGuid(), Name = n, SailNumber = (101 + i).ToString() })
            .ToList();
    }

    public bool IsPercentSystem { get; set; }

    public StorySeries Race(
        string order,
        decimal? wind = null,
        decimal? gust = null,
        DateTime? date = null,
        decimal? direction = null)
    {
        var race = new FlatRace
        {
            Id = Guid.NewGuid(),
            Date = date ?? _nextDate,
            Order = _races.Count + 1,
            State = RaceState.Raced,
            WindSpeedMeterPerSecond = wind,
            WindGustMeterPerSecond = gust,
            WindDirectionDegrees = direction
        };
        _races.Add((race, order));
        return this;
    }

    public StorySeries Standing(string name, int? rank, decimal? total)
    {
        _standings[name] = (rank, total);
        return this;
    }

    public StorySeries Trend(string name, int trend)
    {
        _trends[name] = trend;
        return this;
    }

    // The total counting discarded races too.
    public StorySeries AllRacesTotal(string name, decimal total)
    {
        _allRaceTotals[name] = total;
        return this;
    }

    public FlatCompetitor Competitor(string name) => _competitors.Single(c => c.Name == name);

    public Series Build()
    {
        var scores = _competitors.ToDictionary(c => c.Name, c => new List<FlatCalculatedScore>());
        foreach (var (race, order) in _races)
        {
            var place = 0;
            foreach (var entry in order.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = entry.Split(':');
                var code = parts.Length > 1 ? parts[1] : null;
                if (code == null)
                {
                    place++;
                }
                scores[parts[0]].Add(new FlatCalculatedScore
                {
                    RaceId = race.Id,
                    Place = code == null ? place : null,
                    Code = code,
                    ScoreValue = code == null ? place : _competitors.Count + 1
                });
            }
        }

        var totals = _competitors.ToDictionary(
            c => c.Name,
            c => _standings.TryGetValue(c.Name, out var s) ? s.Total : scores[c.Name].Sum(x => x.ScoreValue));
        var ranks = _competitors.ToDictionary(
            c => c.Name,
            c => _standings.TryGetValue(c.Name, out var s)
                ? s.Rank
                : 1 + totals.Values.Count(t => t < totals[c.Name]));
        var ordered = _competitors.OrderBy(c => ranks[c.Name] ?? int.MaxValue).ToList();

        return new Series
        {
            Name = "ILCA 7",
            Season = new Season { Name = "2026" },
            FlatResults = new FlatResults
            {
                NumberOfSailedRaces = _races.Count,
                LowerScoreWins = true,
                IsPercentSystem = IsPercentSystem,
                Races = _races.Select(r => r.Race).ToList(),
                Competitors = ordered,
                CalculatedScores = ordered.Select(c => new FlatSeriesScore
                {
                    CompetitorId = c.Id,
                    Rank = ranks[c.Name],
                    TotalScore = totals[c.Name],
                    TotalScoreIncludingDiscards = _allRaceTotals.TryGetValue(c.Name, out var all) ? all : totals[c.Name],
                    Trend = _trends.TryGetValue(c.Name, out var t) ? t : null,
                    Scores = scores[c.Name]
                }).ToList()
            }
        };
    }

    // Dates races a day apart, ending on the given date, so the last race can be made recent.
    public StorySeries EndingOn(DateOnly lastRace)
    {
        for (var i = 0; i < _races.Count; i++)
        {
            _races[i].Race.Date = lastRace.ToDateTime(TimeOnly.MinValue).AddDays(i - (_races.Count - 1));
        }
        return this;
    }
}
