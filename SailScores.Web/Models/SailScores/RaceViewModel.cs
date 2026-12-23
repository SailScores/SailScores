using Microsoft.AspNetCore.Mvc.ModelBinding;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using System.ComponentModel.DataAnnotations;
using System.Text;

namespace SailScores.Web.Models.SailScores;

public class RaceViewModel
{

#pragma warning disable CA2227 // Collection properties should be read only
    public Guid Id { get; set; }

    public Guid ClubId { get; set; }
    [StringLength(200)]
    public String Name { get; set; }

    [DataType(DataType.Date)]
    [DisplayFormat(DataFormatString = "{0:D}")]
    public DateTime? Date { get; set; }

    // Typically the order of the race for a given date
    // used for display order after date.
    public int Order { get; set; }
    [StringLength(1000)]
    public String Description { get; set; }
    public String TrackingUrl { get; set; }

    public Fleet Fleet { get; set; }

    public IList<Series> Series { get; set; }

    public RegattaViewModel Regatta { get; set; }

    public Season Season { get; set; }

    public RaceState? State { get; set; }

    public WeatherViewModel Weather { get; set; }

    public DateTime? UpdatedDate { get; set; }
    public String UpdatedBy { get; set; }

    public decimal? CourseDistance { get; set; }

    [Display(Name = "B factor")]
    [Range(300, 1000)]
    public decimal? PhrfTotB { get; set; }

    // New timing fields
    public DateTime? StartTime { get; set; }
    public bool TrackTimes { get; set; }

    public bool ShowCorrectedTime { get; set; }

    // Set when the race is one start of a RaceSet (an HMS heat). Read from the database, never
    // from a posted form.
    [BindNever]
    public Guid? RaceSetId { get; set; }
    [BindNever]
    public string StartName { get; set; }
    [BindNever]
    public int? StartRank { get; set; }
    public string CorrectedTimeNote { get; set; }

    // The PHRF Time-on-Time B shown on the race page: the race's own, else its series' shared
    // default. Null when no B applies.
    public decimal? ShownPhrfTotB { get; set; }

    public string DisplayName
    {
        get
        {
            StringBuilder sb = new StringBuilder();

            if (!String.IsNullOrWhiteSpace(Name))
            {
                sb.Append(Name);
                sb.Append(" ");
            }
            var useParens = !String.IsNullOrWhiteSpace(Name) && Date.HasValue;

            if (useParens)
            {
                sb.Append("(");
            }
            switch (State)
            {
                case RaceState.Scheduled:
                    sb.Append("Scheduled for ");
                    break;
                case RaceState.Abandoned:
                    sb.Append("Abandoned. ");
                    break;
            }
            if (Date.HasValue)
            {
                sb.Append(Date.Value.ToString("D", CultureInfo.CurrentCulture));
            }
            if (Order > 0
                && State != RaceState.Scheduled)
            {
                sb.Append(" R");
                sb.Append(Order);
            }
            if (useParens)
            {
                sb.Append(")");
            }
            return sb.ToString();
        }
    }

    public IList<ScoreViewModel> Scores { get; set; }

    // No sailor names: this page isn't tied to a results view, so a club may hide them elsewhere.
    public string LinkPreviewDescription
    {
        get
        {
            var boatCount = Scores?.Count ?? 0;
            var heading = String.Join(" ", new[] { Regatta?.Name, Fleet?.Name }
                .Where(n => !String.IsNullOrWhiteSpace(n)));
            var results = String.IsNullOrWhiteSpace(heading) ? "Race results" : $"{heading} race results";
            return boatCount switch
            {
                0 => $"{results}.",
                1 => $"{results}: 1 boat.",
                _ => $"{results}: {boatCount} boats."
            };
        }
    }

#pragma warning restore CA2227 // Collection properties should be read only
}
