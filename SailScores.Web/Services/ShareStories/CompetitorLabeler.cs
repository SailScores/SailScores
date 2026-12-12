using Microsoft.Extensions.Localization;
using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;
using SailScores.Web.Models.SailScores;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories;

// How a story may refer to a boat. With names allowed, that's the label the results page
// shows. Without, it's only the sail number, and only when the page shows sail numbers:
// classes that care about privacy tend to leave them blank. Null when there's no safe label.
public class CompetitorLabeler
{
    private readonly ResultsTableViewModel _table;
    private readonly IStringLocalizer<SharedResource> _localizer;

    public CompetitorLabeler(
        ResultsTableViewModel table,
        bool namesHidden,
        IStringLocalizer<SharedResource> localizer)
    {
        _table = table;
        NamesHidden = namesHidden;
        _localizer = localizer;
    }

    public bool NamesHidden { get; }

    public string Label(FlatCompetitor competitor)
    {
        if (competitor == null)
        {
            return null;
        }
        if (!NamesHidden)
        {
            return Clean(_table.GetCompetitorLabel(competitor));
        }
        if (_table.SailNumberVisibility == ColumnVisibility.Hidden)
        {
            return null;
        }
        var sailNumber = Clean(_table.GetSailNumber(competitor));
        return sailNumber == null ? null : _localizer["#{0}", sailNumber];
    }

    // "A", "A and B", "A, B and C"; null if any of them has no safe label.
    public string Join(IEnumerable<FlatCompetitor> competitors)
    {
        var labels = competitors.Select(Label).ToList();
        if (labels.Count == 0 || labels.Any(l => l == null))
        {
            return null;
        }
        // Some clubs enter "Last, First", where commas can't also separate the boats.
        var separator = labels.Any(l => l.Contains(',')) ? "; " : ", ";
        return labels.Count == 1
            ? labels[0]
            : _localizer["{0} and {1}", string.Join(separator, labels.Take(labels.Count - 1)), labels[^1]];
    }

    private static string Clean(string label) =>
        string.IsNullOrWhiteSpace(label) ? null : label.Trim();
}
