using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class DocumentMappings
{
    /// <summary>File and TimeOffset are left for the form.</summary>
    public static DocumentWithOptions ToWithOptions(this Model.Document source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new DocumentWithOptions();
        source.CopyTo(target);
        return target;
    }
}
