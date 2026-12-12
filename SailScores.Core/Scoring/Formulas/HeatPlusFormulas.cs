using System.Linq;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Scoring.Formulas;

// The RaceSet formulas: boat counts from the heat a score is in, plus the Formula Value. Each
// is defined both for heats scored separately and for heats run on (docs/ScoringSystems/
// Hms2022.md, "RaceSet formulas"):
//
//   Formula    Scored separately   Run on, not lowest   Run on, lowest   HMS codes
//   HEAT+      largest heat        heat's last          heat's last      DNF NSC RET OCS DNS
//   HEAT+ LOW  largest heat        heat's last          event            DNC
//   EVT+       largest heat        event                event            UFD BFD DSQ WDN DNE
//
// A race that isn't in a RaceSet counts as a RaceSet of one heat scored separately, so all three
// give the boats in the race plus the Formula Value. In both, a boat in the event with no result
// counts as a boat in the race (or the lowest heat): it wasn't withdrawn, so it scores DNC there.
public abstract class HeatCountFormula : CompetitorCountFormula
{
    public override FormulaStep Step => FormulaStep.Race;

    protected sealed override int Count(FormulaContext context)
    {
        var heat = context.Heat;
        if (heat == null)
        {
            return BoatsInRace(context);
        }
        return heat.Scoring == HeatScoring.Separately ? heat.LargestHeat : RunOnCount(heat);
    }

    protected abstract int RunOnCount(HeatCounts heat);

    // The race's recorded boats, and the series' boats with no result in it: they score DNC,
    // so they count as boats in the race, as in a RaceSet's lowest heat.
    private static int BoatsInRace(FormulaContext context)
    {
        var recorded = context.Host.RaceScores(context.Race, context.Series)
            .Select(s => s.CompetitorId)
            .ToHashSet();
        int unrecorded = context.Series?.Competitors?.Count(c => !recorded.Contains(c.Id)) ?? 0;
        return recorded.Count + unrecorded;
    }
}

// HEAT+: the heat's last place plus the Formula Value (HMS 3.4(a), (b)); the largest heat when
// heats are scored separately (HMS 2.4).
public sealed class HeatPlusFormula : HeatCountFormula
{
    public const string FormulaName = "HEAT+";

    public override string Name => FormulaName;
    protected override string CountDescription => "Last place in heat";

    protected override int RunOnCount(HeatCounts heat) => heat.HeatLast;
}

// HEAT+ LOW: as HEAT+, but the boats in the event in the lowest heat (HMS 3.4(a), (d): DNC).
public sealed class HeatPlusLowFormula : HeatCountFormula
{
    public const string FormulaName = "HEAT+ LOW";

    public override string Name => FormulaName;
    protected override string CountDescription => "Last place in heat (boats in event in lowest heat)";

    protected override int RunOnCount(HeatCounts heat) =>
        heat.IsLowestHeat ? heat.EventBoats : heat.HeatLast;
}

// EVT+: the boats in the event plus the Formula Value (HMS 3.4(d)); the largest heat when heats
// are scored separately (HMS 2.4).
public sealed class EventPlusFormula : HeatCountFormula
{
    public const string FormulaName = "EVT+";

    public override string Name => FormulaName;
    protected override string CountDescription => "Number of boats in event";

    protected override int RunOnCount(HeatCounts heat) => heat.EventBoats;
}
