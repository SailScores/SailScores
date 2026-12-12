using Microsoft.Extensions.Localization;
using SailScores.Core.Services;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// The conditions, when every race has wind recorded and they were out of the ordinary:
// "6 races sailed in light air, none over 5 kt", "8 races sailed in a breeze, none under
// 17 kt", "Gusts to 28 kt over 8 races". Speeds are in the club's units.
public class WindCheck : IShareStoryCheck
{
    public const int Strength = 55;
    public const int GustStrength = 50;

    // About 6 mph, 16 knots and 25 knots.
    private const decimal LightAirMetersPerSecond = 2.7m;
    private const decimal BreezeMetersPerSecond = 8.2m;
    private const decimal StrongGustMetersPerSecond = 12.9m;
    private const int MinimumRaces = 2;

    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly IConversionService _converter;

    public WindCheck(IStringLocalizer<SharedResource> localizer, IConversionService converter)
    {
        _localizer = localizer;
        _converter = converter;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var races = context.SailedRaces;
        if (races.Count < MinimumRaces || races.Any(r => !r.WindSpeedMeterPerSecond.HasValue))
        {
            return null;
        }

        var text = new WindSpeedText(_converter, races);
        var speeds = races.Select(r => r.WindSpeedMeterPerSecond.Value).ToList();

        // All zero is more likely nothing recorded than a flat calm.
        if (speeds.Max() > 0 && speeds.Max() < LightAirMetersPerSecond)
        {
            var max = text.Format(speeds.Max(), Math.Ceiling);
            return max == null ? null : new ShareStory(nameof(WindCheck), Strength,
                _localizer["{0} races sailed in light air, none over {1}", races.Count, max]);
        }
        if (speeds.Min() >= BreezeMetersPerSecond)
        {
            var min = text.Format(speeds.Min(), Math.Floor);
            return min == null ? null : new ShareStory(nameof(WindCheck), Strength,
                _localizer["{0} races sailed in a breeze, none under {1}", races.Count, min]);
        }

        var maxGust = races.Max(r => r.WindGustMeterPerSecond);
        if (maxGust >= StrongGustMetersPerSecond)
        {
            var gust = text.Format(maxGust.Value, Math.Floor);
            return gust == null ? null : new ShareStory(nameof(WindCheck), GustStrength,
                _localizer["Gusts to {0} over {1} races", gust, races.Count]);
        }
        return null;
    }
}
