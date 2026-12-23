using System;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Formulas;

// PLC+ for low point systems: the place plus the points the scorer entered (nothing if none),
// no more than the DNF score. A discretionary penalty (DPI), whose size the protest committee
// decides.
public sealed class PlacePlusEnteredFormula : IDnfLimitedFormula
{
    public const string FormulaName = "PLC+";

    public string Name => FormulaName;
    public FormulaStep Step => FormulaStep.Race;

    public decimal? Evaluate(FormulaContext context)
    {
        var total = PlacePoints(context) + (context.Score.RawScore?.CodePoints ?? 0m);
        return context.Host.DnfScore(context.Race, context.Series) is decimal dnfScore
            ? Math.Min(dnfScore, total)
            : total;
    }

    // The points for the boat's place. In a RaceSet (heats), its place in its heat's order of
    // finishing places: the race's own points treat equal places in separate heats as ties.
    private static decimal PlacePoints(FormulaContext context)
    {
        var competitorId = context.Score.RawScore?.CompetitorId ?? Guid.Empty;
        if (context.Race is RaceSets.RaceSetColumn column
            && column.ScoredResult(competitorId)?.PlacePoints is decimal heatPoints)
        {
            return heatPoints;
        }
        return context.Score.ScoreValue ?? context.Score.RawScore?.Place ?? 0;
    }

    // One more than the boats that came to the start, as RRS A5.3.
    public decimal DnfScoreWhenDnfUsesThis(IFormulaHost host, Race race, SeriesResults series) =>
        host.RaceScores(race, series).Count(host.CameToStart) + 1;

    public string Describe(ScoreCode code) => Description;

    internal const string Description = "Place + penalty points entered";

    // Codes whose results take points entered by the scorer.
    public static bool TakesEnteredPoints(ScoreCode code) =>
        string.Equals(code?.Formula, FormulaName, StringComparison.OrdinalIgnoreCase);
}

// PLC+ for high point systems: the points less the points the scorer entered (nothing if
// none), no less than the DNF score.
public sealed class HighPointPlacePlusEnteredFormula : IDnfLimitedFormula
{
    public string Name => PlacePlusEnteredFormula.FormulaName;
    public FormulaStep Step => FormulaStep.Race;

    public decimal? Evaluate(FormulaContext context)
    {
        var dnfScore = context.Host.DnfScore(context.Race, context.Series) ?? 0;
        return Math.Max(dnfScore, (context.Score.ScoreValue ?? 0) - (context.Score.RawScore?.CodePoints ?? 0m));
    }

    // The worst score in a high point system.
    public decimal DnfScoreWhenDnfUsesThis(IFormulaHost host, Race race, SeriesResults series) => 0m;

    public string Describe(ScoreCode code) => "Points less penalty points entered";
}
