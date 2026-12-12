using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;

namespace SailScores.Web.Services.Interfaces;

public interface IRegattaShareService
{
    // Uses only the regatta and club it's given, so it adds no queries to a page load. The
    // regatta needs its season, fleets with competitors, and series with results.
    RegattaLinkPreview GetLinkPreview(Regatta regatta, Club club);
}
