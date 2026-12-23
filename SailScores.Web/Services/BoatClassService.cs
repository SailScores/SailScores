using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Services.Interfaces;
using SailScores.Web.Mapping;

namespace SailScores.Web.Services;

public class BoatClassService : IBoatClassService
{
    private readonly Core.Services.IBoatClassService _coreBoatClassService;

    public BoatClassService(
        Core.Services.IBoatClassService coreBoatClassService)
    {
        _coreBoatClassService = coreBoatClassService;
    }

    public Task Delete(Guid boatClassId)
    {
        return _coreBoatClassService.Delete(boatClassId);
    }

    public Task<BoatClass> GetClass(Guid boatClassId)
    {
        return _coreBoatClassService.GetClass(boatClassId);
    }

    public async Task<BoatClassDeleteViewModel> GetClassDeleteViewModel(Guid id)
    {
        var boatClass = await GetClass(id);
        var vm = boatClass.ToDeleteViewModel();
        var deletableInfo = await _coreBoatClassService.GetDeletableInfo(id);
        vm.IsDeletable = deletableInfo.IsDeletable;
        vm.PreventDeleteReason = deletableInfo.Reason;

        return vm;
    }

    public Task SaveNew(BoatClass boatClass)
    {
        return _coreBoatClassService.SaveNew(boatClass);
    }

    public Task Update(BoatClass boatClass)
    {
        return _coreBoatClassService.Update(boatClass);
    }
}