using SailScores.Core.Model;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring
{
    // The A and B of PHRF Time-on-Time: corrected = elapsed × A / (B + rating).
    // A scales every corrected time equally, so it never changes the order; clubs set it so
    // corrected times match their own sheets. B sets how much time slower boats get, and race
    // committees vary it with conditions.
    public sealed record PhrfTotFactors(decimal A, decimal B)
    {
        public const decimal DefaultValue = 600m;

        public static PhrfTotFactors Default { get; } = new(DefaultValue, DefaultValue);

        // A comes from the handicap system only. B is the race's own, else the system's
        // default. Either falls back to 600. Shared systems keep both null, so the series'
        // own system is the only one to read.
        public static PhrfTotFactors For(HandicapSystem handicapSystem, decimal? raceB)
        {
            var a = handicapSystem?.PhrfTotA ?? DefaultValue;
            var b = raceB ?? handicapSystem?.PhrfTotB ?? DefaultValue;
            return new PhrfTotFactors(a, b);
        }

        // The B a race gets when it sets none: the default B the systems share, when every
        // one of them is PHRF Time-on-Time. Null when there are none, another type is among
        // them, or their defaults differ.
        public static decimal? CommonDefaultB(IEnumerable<HandicapSystem> handicapSystems)
        {
            var systems = handicapSystems?.Where(s => s != null).ToList() ?? new List<HandicapSystem>();
            if (systems.Count == 0 || systems.Any(s => s.SystemType != HandicapSystemType.PhrfToT))
            {
                return null;
            }

            var defaults = systems.Select(s => s.PhrfTotB ?? DefaultValue).Distinct().ToList();
            return defaults.Count == 1 ? defaults[0] : null;
        }

        // The B to show for a race: its own B when one of its systems is PHRF Time-on-Time,
        // else the default its systems share.
        public static decimal? ShownB(decimal? raceB, IEnumerable<HandicapSystem> handicapSystems)
        {
            if (raceB.HasValue
                && handicapSystems?.Any(s => s?.SystemType == HandicapSystemType.PhrfToT) == true)
            {
                return raceB;
            }

            return CommonDefaultB(handicapSystems);
        }
    }
}
