namespace SailScores.Web.Models.SailScores;

public abstract class ClubBaseViewModel
{
    public string ClubInitials { get; set; }

    public string ClubName;

    public Guid? ClubLogoFileId { get; set; }

    public bool CanEdit { get; set; }

    public bool CanEditSeries { get; set; }

    public bool IsClubAdmin { get; set; }

    public string WindSpeedUnits { get; set; }

    public bool UseAlternativeSailNumbers { get; set; }
}
