using Microsoft.AspNetCore.Mvc.ModelBinding;
using SailScores.Core.Model;
using System.ComponentModel.DataAnnotations;

namespace SailScores.Web.Models.SailScores;

#pragma warning disable CA2227 // Collection properties should be read only
public class RaceWithOptionsViewModel : RaceViewModel
{
    internal bool ClubHasCompetitors;

    public string ClubInitials { get; set; }
    public bool UseAdvancedFeatures { get; set; }
    public bool EnableHandicapScoring { get; set; }

    // Set when the club has a PHRF Time-on-Time system: the form then asks for a B factor.
    [BindNever]
    public bool ShowPhrfTotB { get; set; }

    // The B a race gets when it sets none, if the club's PHRF Time-on-Time systems share one.
    [BindNever]
    public decimal? DefaultPhrfTotB { get; set; }
    public bool EnableAlternativeSailNumbers { get; set; }
    public IList<Fleet> FleetOptions { get; set; }
    public IList<Series> SeriesOptions { get; set; }
    public IList<ScoreCode> ScoreCodeOptions { get; set; }
    public IList<Competitor> CompetitorOptions { get; set; }
    public IOrderedEnumerable<BoatClass> CompetitorBoatClassOptions { get; set; }

    public IList<KeyValuePair<string, string>> WeatherIconOptions { get; set; }

    [Required]
    public Guid FleetId { get; set; }
    public IList<Guid> SeriesIds { get; set; }

    public int? InitialOrder { get; set; }

    public new RegattaSummaryViewModel Regatta { get; set; }

    public Guid? RegattaId { get; set; }

    // Loaded on the server for races outside a regatta; never accepted from the client.
    [BindNever]
    public IList<RegattaDateOption> RegattaDateOptions { get; set; }

    public IList<AdminToDoViewModel> Tips { get; set; }
    // help the client keep track of whether they might need to change the date.
    public bool? NeedsLocalDate { get; set; }
    public int? DefaultRaceDateOffset { get; set; }

    // Set when this form was opened by "Create & Add Another".
    public Guid? PreviousRaceId { get; set; }

    // Loaded on the server from PreviousRaceId, never accepted from the client.
    [BindNever]
    public Guid? PreviousRaceFleetId { get; set; }

    // Set when the race is a heat: its RaceSet, the heats around it and the boats moving up.
    [BindNever]
    public HeatEntryViewModel Heat { get; set; }

    // Set when the race is in a team racing regatta: its teams, for choosing the two sides.
    [BindNever]
    public TeamRaceEntryViewModel TeamRace { get; set; }

    // A team race's two teams and flight, posted from the team section.
    public Guid? PortTeamId { get; set; }
    public Guid? StarboardTeamId { get; set; }

    [Range(1, 999)]
    public int? Flight { get; set; }

    // A new race in a team racing regatta with several stages: the stage (series) it's in.
    public Guid? StageSeriesId { get; set; }

    // Inherits StartTime and TrackTimes from RaceViewModel

    // The fields in the race form's collapsed Optional Fields section. Weather covers all of
    // its sub-fields.
    private static readonly string[] OptionalFieldNames =
    {
        nameof(State), nameof(Name), nameof(Description), nameof(TrackingUrl), nameof(StartTime),
        nameof(TrackTimes), nameof(CourseDistance), nameof(PhrfTotB), nameof(Weather)
    };

    // The form opens Optional Fields when one of its fields failed validation, so the
    // message can be seen.
    public static bool HasOptionalFieldErrors(ModelStateDictionary modelState) =>
        modelState != null
        && modelState
            .Where(entry => entry.Value?.Errors.Count > 0)
            .Any(entry => OptionalFieldNames.Any(name =>
                entry.Key == name || entry.Key.StartsWith(name + ".", StringComparison.Ordinal)));
}
#pragma warning restore CA2227 // Collection properties should be read only
