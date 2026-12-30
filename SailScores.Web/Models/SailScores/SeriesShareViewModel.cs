namespace SailScores.Web.Models.SailScores;

// What the Share menu below a series results table, or at the foot of a regatta page, offers.
public class SeriesShareViewModel
{
    public string PageUrl { get; set; }
    public string Title { get; set; }

    // The text Share… posts with the image or link. The link is added in the browser.
    public string Caption { get; set; }

    // Null when the club has turned generated images off: the menu then offers only the link.
    public string ImageUrl { get; set; }
    public string ImageFileName { get; set; }

    // The QR code dialog the menu opens (a selector, such as "#regatta-qr"); null for none.
    public string QrDialogTarget { get; set; }

    // The embed code dialog the menu opens (a selector, such as "#embed-dialog"); null for none.
    public string EmbedDialogTarget { get; set; }
}
