using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class ClubRequestMappings
{
    public static ClubRequestViewModel ToViewModel(this Model.ClubRequest source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new ClubRequestViewModel();
        source.CopyTo(target);
        return target;
    }

    /// <summary>ClubOptions is left for the caller.</summary>
    public static ClubRequestWithOptionsViewModel ToWithOptionsViewModel(this Model.ClubRequest source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new ClubRequestWithOptionsViewModel();
        source.CopyTo(target);
        return target;
    }

    /// <summary>
    /// For a request from either form (the account form's view model inherits this one).
    /// Complete is left empty.
    /// </summary>
    public static Model.ClubRequest ToModel(this ClubRequestViewModel source)
    {
        if (source == null)
        {
            return null;
        }

        return new Model.ClubRequest
        {
            Id = source.Id,
            ClubName = source.ClubName,
            ClubInitials = source.ClubInitials,
            ClubLocation = source.ClubLocation,
            ClubWebsite = source.ClubWebsite,
            ContactName = source.ContactName,
            ContactEmail = source.ContactEmail,
            Hide = source.Hide,
            ForTesting = source.ForTesting,
            Classes = source.Classes,
            TypicalDiscardRules = source.TypicalDiscardRules,
            Comments = source.Comments,
            RequestSubmitted = source.RequestSubmitted,
            RequestApproved = source.RequestApproved,
            AdminNotes = source.AdminNotes,
            TestClubId = source.TestClubId,
            VisibleClubId = source.VisibleClubId
        };
    }

    private static void CopyTo(this Model.ClubRequest source, ClubRequestViewModel target)
    {
        target.Id = source.Id;
        target.ClubName = source.ClubName;
        target.ClubInitials = source.ClubInitials;
        target.ClubLocation = source.ClubLocation;
        target.ClubWebsite = source.ClubWebsite;
        target.ContactName = source.ContactName;
        target.ContactEmail = source.ContactEmail;
        target.Hide = source.Hide;
        target.ForTesting = source.ForTesting;
        target.Classes = source.Classes;
        target.TypicalDiscardRules = source.TypicalDiscardRules;
        target.Comments = source.Comments;
        target.RequestSubmitted = source.RequestSubmitted;
        target.RequestApproved = source.RequestApproved;
        target.AdminNotes = source.AdminNotes;
        target.TestClubId = source.TestClubId;
        target.VisibleClubId = source.VisibleClubId;
    }
}
