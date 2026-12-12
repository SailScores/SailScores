using SailScores.Api.Enumerations;
using System;

namespace SailScores.Core.FlatModel
{
    public class FlatRace
    {
        public Guid Id { get; set; }

        public String Name { get; set; }
        public DateTime? Date { get; set; }
        public int Order { get; set; }
        public String Description { get; set; }

        public bool? IsSeries { get; set; }
        public DateOnly? StartDate { get; set; }
        public DateOnly? EndDate { get; set; }
        public int? TotalChildRaceCount { get; set; } = 0;
        public string seriesUrlName { get; set; }

        // Summary series: the child series this column comes from (a child race or the child
        // series itself). Null for other series and for results saved before this was added.
        public Guid? ChildSeriesId { get; set; }

        // The child series of this column; results saved before ChildSeriesId fall back to
        // the id of a child-series column.
        public Guid? GetChildSeriesId() => ChildSeriesId ?? (IsSeries == true ? Id : null);

        public RaceState? State { get; set; }

        // A RaceSet column (HMS race): the RaceSet's id (also Id) and Number. Its heats are
        // races of their own. Null for other columns and results saved before this existed.
        public Guid? RaceSetId { get; set; }
        public int? RaceSetNumber { get; set; }
        // An SHRS RaceSet's stage: "Qualifying" or "Final". Null when the RaceSet has none.
        public string Stage { get; set; }
        // The RaceSet's starts (HMS heats), top start first.
        public System.Collections.Generic.IList<FlatRaceStart> Starts { get; set; }

        public DateTime? UpdatedDate { get; set; }
        public String UpdatedBy { get; set; }

        public Decimal? WindSpeedMeterPerSecond { get; set; }
        public Decimal? WindGustMeterPerSecond { get; set; }
        public Decimal? WindDirectionDegrees { get; set; }
        public String WeatherIcon { get; set; }

        public bool TrackTimes { get; set; }

        public string WindSpeed { get; internal set; }
        public string WindGust { get; internal set; }
        public string WindSpeedUnits { get; internal set; }


    }
}
