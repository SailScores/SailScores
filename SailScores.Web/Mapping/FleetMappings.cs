using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class FleetMappings
{
    /// <summary>IsDeletable, PreventDeleteReason and IsRegattaFleet are left for the caller.</summary>
    public static FleetDeleteViewModel ToDeleteViewModel(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new FleetDeleteViewModel();
        source.CopyTo(target);
        return target;
    }

    /// <summary>RegattaIds is left empty for the caller.</summary>
    public static FleetColumn ToFleetColumn(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new FleetColumn
        {
            Id = source.Id,
            Name = source.Name,
            ShortName = source.ShortName,
            IsActive = source.IsActive
        };
    }

    /// <summary>Series is left null.</summary>
    public static FleetSummary ToSummary(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new FleetSummary
        {
            Id = source.Id,
            ShortName = source.ShortName,
            Name = source.Name,
            Description = source.Description,
            IsActive = source.IsActive
        };
    }

    /// <summary>
    /// The option lists, SuggestedFullName, IsTeamRacing and IsShrs are left for the
    /// caller. BoatClasses and Competitors are new lists of the same objects.
    /// </summary>
    public static FleetWithOptionsViewModel ToWithOptionsViewModel(this Model.Fleet source)
    {
        if (source == null)
        {
            return null;
        }

        return new FleetWithOptionsViewModel
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            NickName = source.NickName,
            Description = source.Description,
            IsActive = source.IsActive,
            FleetType = source.FleetType,
            BoatClasses = source.BoatClasses.MapList(x => x),
            Competitors = source.Competitors.MapList(x => x),
            BoatClassIds = source.BoatClasses.MapList(x => x.Id),
            CompetitorIds = source.Competitors.MapList(x => x.Id),
            Regatta = source.Regatta.ToSummaryViewModel(),
            RegattaId = source.RegattaId
        };
    }

    /// <summary>
    /// The fleet as the form has it. Regatta is left null (AutoMapper had no map back from
    /// the regatta summary and was never given one); RegattaId is copied. The id lists are
    /// not converted: the service reads them itself.
    /// </summary>
    public static Model.Fleet ToModel(this FleetWithOptionsViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Fleet
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ShortName = source.ShortName,
            Name = source.Name,
            NickName = source.NickName,
            Description = source.Description,
            IsActive = source.IsActive,
            FleetType = source.FleetType,
            BoatClasses = source.BoatClasses.MapList(x => x),
            Competitors = source.Competitors.MapList(x => x),
            RegattaId = source.RegattaId
        };
    }
}
