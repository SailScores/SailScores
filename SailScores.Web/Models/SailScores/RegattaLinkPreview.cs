namespace SailScores.Web.Models.SailScores;

public class RegattaLinkPreview
{
    public string Title { get; set; }
    public string Description { get; set; }
    public string MetaDescription { get; set; }

    // The results image of one fleet's series; null when there's none to show.
    public string ImageSeasonUrlName { get; set; }
    public string ImageSeriesUrlName { get; set; }
    public string ImageVersion { get; set; }
    public string ImageAlt { get; set; }
}
