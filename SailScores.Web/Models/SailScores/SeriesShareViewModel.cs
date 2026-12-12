namespace SailScores.Web.Models.SailScores;

// What the Share menu below a series results table offers.
public class SeriesShareViewModel
{
    public string PageUrl { get; set; }
    public string Title { get; set; }

    // The text to post with the image or link. The link is added in the browser.
    public string Caption { get; set; }

    // Null when the club has turned generated images off: the menu then offers only the link.
    public string ImageUrl { get; set; }
    public string ImageFileName { get; set; }
}
