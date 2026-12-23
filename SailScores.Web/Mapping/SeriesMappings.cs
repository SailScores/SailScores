using SailScores.Core.Mapping;
using SailScores.Web.Models.SailScores;
using Model = SailScores.Core.Model;

namespace SailScores.Web.Mapping;

public static class SeriesMappings
{
    /// <summary>
    /// FleetName is the races' fleet when they share one, "Multiple Fleets" or
    /// "No Fleet"; null when Races wasn't loaded. Races is a new list of the same races.
    /// </summary>
    public static SeriesSummary ToSummary(this Model.Series source)
    {
        if (source == null)
        {
            return null;
        }

        return new SeriesSummary
        {
            Id = source.Id,
            Name = source.Name,
            UrlName = source.UrlName,
            Description = source.Description,
            Races = source.Races.MapList(x => x),
            RaceCount = source.RaceCount,
            StartDate = source.StartDate,
            EndDate = source.EndDate,
            Season = source.Season,
            FleetName = GetFleetsString(source.Races),
            Type = source.Type,
            IsImportantSeries = source.IsImportantSeries,
            ResultsLocked = source.ResultsLocked,
            UpdatedDate = source.UpdatedDate,
            UpdatedBy = source.UpdatedBy
        };
    }

    /// <summary>
    /// The series with its season's id (empty when Season isn't loaded). The option lists
    /// are left for the caller.
    /// </summary>
    public static SeriesWithOptionsViewModel ToWithOptionsViewModel(this Model.Series source)
    {
        if (source == null)
        {
            return null;
        }

        var target = new SeriesWithOptionsViewModel();
        source.CopyTo(target);
        target.SeasonId = source.Season?.Id ?? Guid.Empty;
        return target;
    }

    private static string GetFleetsString(IList<Model.Race> races)
    {
        if (races == null)
        {
            return null;
        }

        var fleetNames = races.Select(r => r.Fleet).Where(f => f != null)
            .Select(f => f.Name).Distinct().ToList();
        return fleetNames.Count switch
        {
            0 => "No Fleet",
            1 => fleetNames[0],
            _ => "Multiple Fleets"
        };
    }
}
