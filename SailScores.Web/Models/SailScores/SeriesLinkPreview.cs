namespace SailScores.Web.Models.SailScores;

public class SeriesLinkPreview
{
    public SeriesLinkPreview()
    {
    }

    public SeriesLinkPreview(string title, string description, string metaDescription)
    {
        Title = title;
        Description = description;
        MetaDescription = metaDescription;
    }

    public string Title { get; set; }
    public string Description { get; set; }
    public string MetaDescription { get; set; }

    // Null when the club has turned generated images off.
    public string ImageVersion { get; set; }
    public string ImageAlt { get; set; }
    public string ImageFileName { get; set; }

    // The text the Share menu posts with the image or link.
    public string Caption => $"{Title}\n{Description}";
}
