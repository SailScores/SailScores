namespace SailScores.Web.Models.SailScores;

// A printable card for the event's notice board: the regatta's name and a QR code for its page.
public class RegattaQrCardViewModel
{
    public string RegattaName { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string Url { get; set; }
    public string QrCodeSvg { get; set; }
}
