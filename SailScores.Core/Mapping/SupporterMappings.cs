using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class SupporterMappings
{
    public static Model.Supporter ToModel(this Db.Supporter source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.Supporter
        {
            Id = source.Id,
            Name = source.Name,
            LogoFileId = source.LogoFileId,
            LogoUrl = source.LogoUrl,
            WebsiteUrl = source.WebsiteUrl,
            Note = source.Note,
            ClubInitials = source.ClubInitials,
            ClubId = source.ClubId,
            ExpirationDate = source.ExpirationDate,
            IsVisible = source.IsVisible,
            CreatedDate = source.CreatedDate,
            CreatedBy = source.CreatedBy,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy
        };
    }

    public static Db.Supporter ToDb(this Model.Supporter source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new Db.Supporter();
        source.CopyTo(target);
        return target;
    }

    /// <summary>Copies every value, Id included.</summary>
    public static void CopyTo(this Model.Supporter source, Db.Supporter target)
    {
        if (source == null)
        {
            return;
        }

        target.Id = source.Id;
        target.Name = source.Name;
        target.LogoFileId = source.LogoFileId;
        target.LogoUrl = source.LogoUrl;
        target.WebsiteUrl = source.WebsiteUrl;
        target.Note = source.Note;
        target.ClubInitials = source.ClubInitials;
        target.ClubId = source.ClubId;
        target.ExpirationDate = source.ExpirationDate;
        target.IsVisible = source.IsVisible;
        target.CreatedDate = source.CreatedDate;
        target.CreatedBy = source.CreatedBy;
        target.UpdatedDate = source.UpdatedDate;
        target.UpdatedBy = source.UpdatedBy;
    }
}
