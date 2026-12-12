using SailScores.Core.Model;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Web.Models.SailScores;

public class SeriesWithOptionsViewModel : Core.Model.Series
{
    public IEnumerable<Season> SeasonOptions { get; set; }

    public IList<ScoringSystem> ScoringSystemOptions { get; set; }

    // The scorer has seen that the new scoring system scores the heats as separate races.
    public bool ConfirmHeatsAsRaces { get; set; }

    public IList<SeriesSummary> SeriesOptions { get; set; }

    public IList<SeriesSummary> SummarySeriesOptions { get; set; }

    public IList<Fleet> FleetOptions { get; set; }

    public IList<Core.Model.HandicapSystem> HandicapSystemOptions { get; set; }

    public IList<SeriesResultsTemplate> TemplateOptions { get; set; }

    private Guid _seasonId;

    [Required]
    public Guid SeasonId
    {
        get
        {
            if (this.Season != null)
            {
                return this.Season.Id;
            }
            return _seasonId;
        }
        set
        {
            _seasonId = value;
        }

    }

}
