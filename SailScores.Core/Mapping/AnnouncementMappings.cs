using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class AnnouncementMappings
{
    public static Model.Announcement ToModel(this Db.Announcement source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Announcement
        {
            Id = source.Id,
            ClubId = source.ClubId,
            RegattaId = source.RegattaId,
            Content = source.Content,
            CreatedDate = source.CreatedDate,
            CreatedLocalDate = source.CreatedLocalDate,
            CreatedBy = source.CreatedBy,
            UpdatedDate = source.UpdatedDate,
            UpdatedLocalDate = source.UpdatedLocalDate,
            UpdatedBy = source.UpdatedBy,
            ArchiveAfter = source.ArchiveAfter,
            PreviousVersion = source.PreviousVersion,
            IsDeleted = source.IsDeleted
        };
    }

    public static Db.Announcement ToDb(this Model.Announcement source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.Announcement
        {
            Id = source.Id,
            ClubId = source.ClubId,
            RegattaId = source.RegattaId,
            Content = source.Content,
            CreatedDate = source.CreatedDate,
            CreatedLocalDate = source.CreatedLocalDate,
            CreatedBy = source.CreatedBy,
            UpdatedDate = source.UpdatedDate,
            UpdatedLocalDate = source.UpdatedLocalDate,
            UpdatedBy = source.UpdatedBy,
            ArchiveAfter = source.ArchiveAfter,
            PreviousVersion = source.PreviousVersion,
            IsDeleted = source.IsDeleted
        };
    }
}
