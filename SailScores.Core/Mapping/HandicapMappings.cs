using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

/// <summary>
/// Handicap systems and the ratings that use them. ToDb never sets navigation
/// properties (Competitor, BoatClass, HandicapSystem), only their ids: a filled-in
/// navigation would make EF insert a duplicate row.
/// </summary>
public static class HandicapMappings
{
    public static Model.HandicapSystem ToModel(this Db.HandicapSystem source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.HandicapSystem
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ParentSystemId = source.ParentSystemId,
            Name = source.Name,
            SystemType = (Model.HandicapSystemType)source.SystemType,
            Description = source.Description,
            PhrfTotA = source.PhrfTotA,
            PhrfTotB = source.PhrfTotB
        };
    }

    public static Db.HandicapSystem ToDb(this Model.HandicapSystem source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.HandicapSystem
        {
            Id = source.Id,
            ClubId = source.ClubId,
            ParentSystemId = source.ParentSystemId,
            Name = source.Name,
            SystemType = (Db.HandicapSystemType)source.SystemType,
            Description = source.Description,
            PhrfTotA = source.PhrfTotA,
            PhrfTotB = source.PhrfTotB
        };
    }

    /// <summary>Competitor is left null.</summary>
    public static Model.CompetitorHandicap ToModel(this Db.CompetitorHandicap source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.CompetitorHandicap
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            HandicapSystemId = source.HandicapSystemId,
            HandicapSystem = source.HandicapSystem.ToModel(),
            Value = source.Value,
            EffectiveFrom = source.EffectiveFrom,
            EffectiveTo = source.EffectiveTo,
            Notes = source.Notes
        };
    }

    public static Db.CompetitorHandicap ToDb(this Model.CompetitorHandicap source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.CompetitorHandicap
        {
            Id = source.Id,
            CompetitorId = source.CompetitorId,
            HandicapSystemId = source.HandicapSystemId,
            Value = source.Value,
            EffectiveFrom = source.EffectiveFrom,
            EffectiveTo = source.EffectiveTo,
            Notes = source.Notes
        };
    }

    /// <summary>BoatClass is left null.</summary>
    public static Model.ClassHandicap ToModel(this Db.ClassHandicap source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.ClassHandicap
        {
            Id = source.Id,
            BoatClassId = source.BoatClassId,
            HandicapSystemId = source.HandicapSystemId,
            HandicapSystem = source.HandicapSystem.ToModel(),
            Value = source.Value,
            EffectiveFrom = source.EffectiveFrom,
            EffectiveTo = source.EffectiveTo,
            Notes = source.Notes
        };
    }

    public static Db.ClassHandicap ToDb(this Model.ClassHandicap source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.ClassHandicap
        {
            Id = source.Id,
            BoatClassId = source.BoatClassId,
            HandicapSystemId = source.HandicapSystemId,
            Value = source.Value,
            EffectiveFrom = source.EffectiveFrom,
            EffectiveTo = source.EffectiveTo,
            Notes = source.Notes
        };
    }
}
