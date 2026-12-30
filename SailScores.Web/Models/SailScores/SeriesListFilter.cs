namespace SailScores.Web.Models.SailScores;

// Which of a season's series to list. Clubs' websites have these names in their embed code
// (?show=summary), so don't rename them.
public enum SeriesListFilter
{
    All,
    NoRegattas,
    Summary,
    Top
}
