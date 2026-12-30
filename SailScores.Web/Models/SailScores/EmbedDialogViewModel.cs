namespace SailScores.Web.Models.SailScores;

// The dialog that writes the HTML for showing a results page on a club's own website.
public class EmbedDialogViewModel
{
    public const string Id = "embed-dialog";
    public const string Target = "#" + Id;

    // Absolute addresses, without embed mode.
    public string BaseUrl { get; set; }
    public string PageUrl { get; set; }
    public string PageTitle { get; set; }

    // Offers a list of the current season's series too, when set.
    public string SeriesListUrl { get; set; }
    public string SeriesListTitle { get; set; }
    public IList<FleetSummary> Fleets { get; set; }
    public Guid? SelectedFleetId { get; set; }
}
