using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class SupporterMappings
{
    public static SupporterViewModel ToViewModel(this Model.Supporter source)
    {
        if (source == null)
        {
            return null;
        }

        return new SupporterViewModel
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
            CreatedBy = source.CreatedBy
        };
    }

    /// <summary>ClubOptions and LogoFile are left for the caller.</summary>
    public static SupporterWithOptionsViewModel ToWithOptionsViewModel(this Model.Supporter source)
    {
        if (source == null)
        {
            return null;
        }

        return new SupporterWithOptionsViewModel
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

    public static Model.Supporter ToModel(this SupporterWithOptionsViewModel source)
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
}
