using System.Globalization;
using SailScores.Core.FlatModel;
using SailScores.Core.Services;

namespace SailScores.Web.Services.ShareStories;

// Wind speeds as stories give them: whole numbers in the club's units, such as "5 kt".
public class WindSpeedText
{
    // As SeriesService assumes for clubs that never chose units.
    private const string DefaultUnits = "knots";

    private readonly IConversionService _converter;
    private readonly string _units;

    public WindSpeedText(IConversionService converter, IEnumerable<FlatRace> races)
    {
        _converter = converter;
        _units = races.Select(r => r.WindSpeedUnits).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u))
            ?? DefaultUnits;
    }

    // Null for units the converter doesn't know.
    public decimal? Convert(decimal metersPerSecond, Func<decimal, decimal> round)
    {
        try
        {
            return round(_converter.Convert(metersPerSecond, _converter.MeterPerSecond, _units));
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public string Number(decimal speed) => speed.ToString("0", CultureInfo.CurrentCulture);

    public string Format(decimal metersPerSecond, Func<decimal, decimal> round)
    {
        var speed = Convert(metersPerSecond, round);
        return speed == null ? null : $"{Number(speed.Value)} {ShortUnits}";
    }

    public string ShortUnits =>
        _units.ToUpperInvariant() switch
        {
            "MPH" => "mph",
            "KM/H" or "KPH" or "KMPH" => "km/h",
            var u when u == "KNOTS" || u.StartsWith("KNT") => "kt",
            var u when u == "M/S" || u.StartsWith("METER") => "m/s",
            _ => _units
        };
}
