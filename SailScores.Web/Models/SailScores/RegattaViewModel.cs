using Microsoft.CodeAnalysis.CSharp.Syntax;
using SailScores.Core.Model;
using System.Text;

namespace SailScores.Web.Models.SailScores;

public class RegattaViewModel : Core.Model.Regatta
{
    private Guid _seasonId;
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

    /// <summary>
    /// The regatta's default view template for displaying custom fields in competitor lists.
    /// Determined by the club's DefaultRegattaSeriesResultsTemplate.
    /// </summary>
    public SeriesResultsTemplate RegattaResultsTemplate { get; set; }

    // Clubs often name a regatta "2026 Fall Regatta", so neither word is repeated.
    public string FullRegattaName => GetFullRegattaName(this);

    public static string GetFullRegattaName(Core.Model.Regatta regatta)
    {
        var fullName = regatta.Season.PrefixName(regatta.Name);
        return (fullName ?? string.Empty).Contains("Regatta", StringComparison.OrdinalIgnoreCase)
            ? fullName
            : $"{fullName} Regatta";
    }
}
