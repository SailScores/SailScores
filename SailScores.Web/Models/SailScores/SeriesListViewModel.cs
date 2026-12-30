namespace SailScores.Web.Models.SailScores;

// The series list: all of a club's series, or one season's when a club embeds it on its website.
public class SeriesListViewModel : ClubCollectionViewModel<SeriesSummary>
{
    // One season's (and perhaps one fleet's) series, already in order: the page shows no
    // grouping or sorting.
    public bool IsFiltered { get; set; }
    public string SeasonName { get; set; }
    public string FleetName { get; set; }
}
