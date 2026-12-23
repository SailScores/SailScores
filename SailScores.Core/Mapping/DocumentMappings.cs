using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class DocumentMappings
{
    public static Model.Document ToModel(this Db.Document source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Document
        {
            Id = source.Id,
            ClubId = source.ClubId,
            RegattaId = source.RegattaId,
            Name = source.Name,
            ContentType = source.ContentType,
            FileContents = source.FileContents,
            CreatedDate = source.CreatedDate,
            CreatedLocalDate = source.CreatedLocalDate,
            CreatedBy = source.CreatedBy,
            PreviousVersion = source.PreviousVersion
        };
    }

    public static Db.Document ToDb(this Model.Document source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Document
        {
            Id = source.Id,
            ClubId = source.ClubId,
            RegattaId = source.RegattaId,
            Name = source.Name,
            ContentType = source.ContentType,
            FileContents = source.FileContents,
            CreatedDate = source.CreatedDate,
            CreatedLocalDate = source.CreatedLocalDate,
            CreatedBy = source.CreatedBy,
            PreviousVersion = source.PreviousVersion
        };
    }

    /// <summary>
    /// Copies every property onto another Document, such as a view model that inherits
    /// from it. FileContents is the same array.
    /// </summary>
    public static void CopyTo(this Model.Document source, Model.Document target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.ClubId = source.ClubId;
        target.RegattaId = source.RegattaId;
        target.Name = source.Name;
        target.ContentType = source.ContentType;
        target.FileContents = source.FileContents;
        target.CreatedDate = source.CreatedDate;
        target.CreatedLocalDate = source.CreatedLocalDate;
        target.CreatedBy = source.CreatedBy;
        target.PreviousVersion = source.PreviousVersion;
    }
}
