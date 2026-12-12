namespace SailScores.Web.Models.SailScores;

public enum SeriesShareImageVariant
{
    // 1200x630, top five, for link previews.
    Wide,
    // Portrait, up to 25 boats, for phone feeds.
    Tall
}

// Everything a results image shows. The image's version is a hash of this, so anything that
// changes the picture must be in here.
public class SeriesShareImageModel
{
    public SeriesShareImageVariant Variant { get; set; }
    public string ClubName { get; set; }
    public string SeriesName { get; set; }
    public string Summary { get; set; }
    public string PreliminaryText { get; set; }
    public string PlaceHeader { get; set; }
    public string TotalHeader { get; set; }
    public IList<SeriesShareImageRow> Rows { get; set; } = new List<SeriesShareImageRow>();

    // Says the list stops short of the full results; null when every boat fits.
    public string CutOffText { get; set; }

    // Shown in place of the rows when there are no results.
    public string EmptyText { get; set; }

    // Set only when the club may show its logo here.
    public Guid? LogoFileId { get; set; }
}

public class SeriesShareImageRow
{
    public string Rank { get; set; }
    public string Name { get; set; }
    public string Detail { get; set; }
    public string Total { get; set; }
    public bool TotalIsMuted { get; set; }
}
