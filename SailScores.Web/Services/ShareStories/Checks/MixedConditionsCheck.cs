using Microsoft.Extensions.Localization;
using SailScores.Core.FlatModel;
using SailScores.Core.Services;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// Two or three days of racing that tested the sailors in different conditions:
// "Mixed conditions over 3 days: 7 races in 5 to 18 kt, wind from NW to SE". Speeds are in
// the club's units. Longer series see every kind of weather, so it isn't news there.
public class MixedConditionsCheck : IShareStoryCheck
{
    public const int SpeedAndDirectionStrength = 60;
    public const int SpeedStrength = 55;
    public const int DirectionStrength = 50;

    private const int MinimumRaces = 3;
    private const int MinimumDays = 2;
    private const int MaximumDays = 3;

    // About 8 knots between the lightest and windiest race, with the windiest at 12 knots or
    // more, so a range within light air doesn't count.
    private const decimal MinimumSpeedRangeMetersPerSecond = 4.1m;
    private const decimal MinimumTopSpeedMetersPerSecond = 6.2m;
    private const decimal MinimumDirectionRangeDegrees = 90m;

    private static readonly string[] CompassPoints = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IConversionService _converter;

    public MixedConditionsCheck(IStringLocalizer<SharedResource> localizer, IConversionService converter)
    {
        _localizer = localizer;
        _converter = converter;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var races = context.SailedRaces;
        if (races.Count < MinimumRaces || races.Any(r => !r.Date.HasValue))
        {
            return null;
        }
        var days = races.Select(r => r.Date.Value.Date).Distinct().Count();
        if (days < MinimumDays || days > MaximumDays)
        {
            return null;
        }

        var speeds = SpeedRange(races);
        var directions = DirectionRange(races);
        if (speeds != null && directions != null)
        {
            return new ShareStory(nameof(MixedConditionsCheck), SpeedAndDirectionStrength, _localizer[
                "Mixed conditions over {0} days: {1} races in {2}, wind from {3} to {4}",
                days, races.Count, speeds, directions.Value.From, directions.Value.To]);
        }
        if (speeds != null)
        {
            return new ShareStory(nameof(MixedConditionsCheck), SpeedStrength, _localizer[
                "Mixed conditions over {0} days: {1} races in {2}", days, races.Count, speeds]);
        }
        if (directions != null)
        {
            return new ShareStory(nameof(MixedConditionsCheck), DirectionStrength, _localizer[
                "Mixed conditions over {0} days: {1} races, wind from {2} to {3}",
                days, races.Count, directions.Value.From, directions.Value.To]);
        }
        return null;
    }

    // Such as "5 to 18 kt"; null when the speeds were similar or some weren't recorded.
    private string SpeedRange(IReadOnlyList<FlatRace> races)
    {
        if (races.Any(r => !r.WindSpeedMeterPerSecond.HasValue))
        {
            return null;
        }
        var min = races.Min(r => r.WindSpeedMeterPerSecond.Value);
        var max = races.Max(r => r.WindSpeedMeterPerSecond.Value);
        if (max < MinimumTopSpeedMetersPerSecond || max - min < MinimumSpeedRangeMetersPerSecond)
        {
            return null;
        }

        var text = new WindSpeedText(_converter, races);
        var low = text.Convert(min, Math.Floor);
        var high = text.Convert(max, Math.Ceiling);
        return low == null || high == null
            ? null
            : _localizer["{0} to {1} {2}", text.Number(low.Value), text.Number(high.Value), text.ShortUnits];
    }

    // The compass points at each end of the narrowest arc holding every race's wind
    // direction, clockwise; null when that arc is narrow or some weren't recorded.
    private (string From, string To)? DirectionRange(IReadOnlyList<FlatRace> races)
    {
        if (races.Any(r => !r.WindDirectionDegrees.HasValue))
        {
            return null;
        }
        var angles = races
            .Select(r => ((r.WindDirectionDegrees.Value % 360m) + 360m) % 360m)
            .Distinct()
            .OrderBy(a => a)
            .ToList();
        if (angles.Count < 2)
        {
            return null;
        }

        // The arc is everything outside the widest gap between neighboring directions.
        var widestGap = 0m;
        var arcStart = angles[0];
        for (var i = 0; i < angles.Count; i++)
        {
            var next = angles[(i + 1) % angles.Count];
            var gap = (next - angles[i] + 360m) % 360m;
            if (gap > widestGap)
            {
                widestGap = gap;
                arcStart = next;
            }
        }
        if (360m - widestGap < MinimumDirectionRangeDegrees)
        {
            return null;
        }
        var arcEnd = (arcStart + 360m - widestGap) % 360m;
        return (Compass(arcStart), Compass(arcEnd));
    }

    private string Compass(decimal degrees)
    {
        var index = (int)Math.Round(degrees / 45m, MidpointRounding.AwayFromZero) % CompassPoints.Length;
        return _localizer[CompassPoints[index]];
    }
}
