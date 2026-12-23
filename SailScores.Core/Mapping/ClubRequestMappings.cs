using Db = SailScores.Database.Entities;

namespace SailScores.Core.Mapping;

public static class ClubRequestMappings
{
    public static Model.ClubRequest ToModel(this Db.ClubRequest source)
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
            VisibleClubId = source.VisibleClubId,
            Complete = source.Complete
        };
    }

    public static Db.ClubRequest ToDb(this Model.ClubRequest source)
    {
        if (source == null)
        {
            return null;
        }

        return new Db.ClubRequest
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
            VisibleClubId = source.VisibleClubId,
            Complete = source.Complete
        };
    }
}
