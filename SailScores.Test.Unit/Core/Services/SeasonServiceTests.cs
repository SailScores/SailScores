using SailScores.Core.Model;
using SailScores.Core.Services;
using SailScores.Database;
using SailScores.Test.Unit.Utilities;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace SailScores.Test.Unit.Core.Services;

public class SeasonServiceTests
{
    private const string EndBeforeStartError = "The season must end on or after the day it starts.";

    private readonly ISailScoresContext _context;
    private readonly SeasonService _service;
    private readonly Guid _clubId;

    public SeasonServiceTests()
    {
        _context = InMemoryContextBuilder.GetContext();
        _clubId = _context.Clubs.First().Id;
        _service = new SeasonService(_context, MapperBuilder.GetSailScoresMapper());
    }

    private Season MakeSeason(DateTime start, DateTime end) => new()
    {
        ClubId = _clubId,
        Name = "2030",
        Start = start,
        End = end
    };

    [Fact]
    public async Task GetSavingSeasonErrors_EndBeforeStart_ReturnsError()
    {
        var season = MakeSeason(new DateTime(2030, 12, 31), new DateTime(2030, 1, 1));

        var errors = await _service.GetSavingSeasonErrors(season);

        Assert.Contains(EndBeforeStartError, errors);
    }

    [Fact]
    public async Task GetSavingSeasonErrors_EndSameDayAsStart_ReturnsNoErrors()
    {
        var day = new DateTime(2030, 6, 1);
        var season = MakeSeason(day, day);

        var errors = await _service.GetSavingSeasonErrors(season);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task GetSavingSeasonErrors_EndAfterStart_ReturnsNoErrors()
    {
        var season = MakeSeason(new DateTime(2030, 1, 1), new DateTime(2030, 12, 31));

        var errors = await _service.GetSavingSeasonErrors(season);

        Assert.Empty(errors);
    }

    [Fact]
    public async Task GetSavingSeasonErrors_ExistingSeasonEditedToEndBeforeStart_ReturnsError()
    {
        var existing = _context.Seasons.First(s => s.ClubId == _clubId);
        var season = MakeSeason(existing.End, existing.Start);
        season.Id = existing.Id;
        season.Name = existing.Name;

        var errors = await _service.GetSavingSeasonErrors(season);

        Assert.Contains(EndBeforeStartError, errors);
    }
}
