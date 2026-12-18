using AutoMapper;
using Microsoft.Extensions.Caching.Memory;
using Moq;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using CoreServices = SailScores.Core.Services;
using WebRegattaService = SailScores.Web.Services.RegattaService;

namespace SailScores.Test.Unit.Web.Services;

// A regatta's fleets are made for it from its page: the create and edit forms never
// put an existing club fleet into a regatta.
public class RegattaServiceFleetTests
{
    private readonly Mock<CoreServices.IRegattaService> _coreRegattaService = new();
    private readonly WebRegattaService _service;
    private readonly Guid _regattaId = Guid.NewGuid();
    private readonly Fleet _regattaFleet = new() { Id = Guid.NewGuid(), Name = "Regatta Lasers" };
    private readonly Fleet _otherRegattaFleet = new() { Id = Guid.NewGuid(), Name = "Regatta 420s" };
    private readonly Guid _clubFleetId = Guid.NewGuid();
    private Regatta _saved;

    public RegattaServiceFleetTests()
    {
        _coreRegattaService
            .Setup(s => s.GetRegattaAsync(_regattaId))
            .ReturnsAsync(new Regatta
            {
                Id = _regattaId,
                Fleets = new List<Fleet> { _regattaFleet, _otherRegattaFleet }
            });
        _coreRegattaService
            .Setup(s => s.SaveNewRegattaAsync(It.IsAny<Regatta>()))
            .Callback<Regatta>(r => _saved = r)
            .ReturnsAsync(_regattaId);
        _coreRegattaService
            .Setup(s => s.UpdateAsync(It.IsAny<Regatta>()))
            .Callback<Regatta>(r => _saved = r)
            .ReturnsAsync(_regattaId);

        _service = new WebRegattaService(
            Mock.Of<CoreServices.IClubService>(),
            _coreRegattaService.Object,
            Mock.Of<CoreServices.IScoringService>(),
            Mock.Of<CoreServices.ISeasonService>(),
            Mock.Of<ITeamPageService>(),
            new MemoryCache(new MemoryCacheOptions()),
            Mock.Of<IMapper>());
    }

    [Fact]
    public async Task SaveNewAsync_WithClubFleetIds_SavesRegattaWithoutFleets()
    {
        await _service.SaveNewAsync(new RegattaWithOptionsViewModel
        {
            FleetIds = new[] { _clubFleetId }
        });

        Assert.Empty(_saved.Fleets);
    }

    [Fact]
    public async Task UpdateAsync_WithClubFleetId_DoesNotAddIt()
    {
        await _service.UpdateAsync(new RegattaWithOptionsViewModel
        {
            Id = _regattaId,
            FleetIds = new[] { _regattaFleet.Id, _otherRegattaFleet.Id, _clubFleetId }
        });

        Assert.Equal(
            new[] { _regattaFleet.Id, _otherRegattaFleet.Id },
            _saved.Fleets.Select(f => f.Id));
    }

    [Fact]
    public async Task UpdateAsync_FleetDeselected_TakesItOut()
    {
        await _service.UpdateAsync(new RegattaWithOptionsViewModel
        {
            Id = _regattaId,
            FleetIds = new[] { _regattaFleet.Id }
        });

        Assert.Equal(new[] { _regattaFleet.Id }, _saved.Fleets.Select(f => f.Id));
    }
}
