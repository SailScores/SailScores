using Db = SailScores.Database.Entities;
using Dto = SailScores.Api.Dtos;

namespace SailScores.Core.Mapping;

public static class BoatClassMappings
{
    /// <summary>Club is left null.</summary>
    public static Model.BoatClass ToModel(this Db.BoatClass source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.BoatClass
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Description = source.Description
        };
    }

    public static Db.BoatClass ToDb(this Model.BoatClass source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.BoatClass
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Description = source.Description
        };
    }

    public static Dto.BoatClassDto ToDto(this Model.BoatClass source)
    {
        if (source == null)
        {
            return null;
        }

        return new Dto.BoatClassDto
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Description = source.Description
        };
    }

    /// <summary>Club is left null.</summary>
    public static Model.BoatClass ToModel(this Dto.BoatClassDto source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.BoatClass
        {
            Id = source.Id,
            ClubId = source.ClubId,
            Name = source.Name,
            Description = source.Description
        };
    }

    /// <summary>
    /// Copies every property onto another BoatClass, such as a view model that inherits
    /// from it. Club is the same object, not a copy.
    /// </summary>
    public static void CopyTo(this Model.BoatClass source, Model.BoatClass target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.Club = source.Club;
        target.Name = source.Name;
        target.Description = source.Description;
    }
}
