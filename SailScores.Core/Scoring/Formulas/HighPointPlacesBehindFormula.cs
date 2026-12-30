using System;
using System.Linq;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Formulas;

// FIN+, CTS+, STR+ and SER+ for high point systems: the points for a place Formula Value
// places behind the last of the boats counted. A count of boats, as low point systems score,
// could beat the winner. FIN+ 1 scores one place behind the last finisher.
//
// At least one boat is counted, so when nobody finishes FIN+ 1 scores as second place.
public sealed class HighPointPlacesBehindFormula : IScoreCodeFormula
{
    private readonly string _last;
    private readonly Func<FormulaContext, int> _lastPlace;
    private readonly Func<FormulaContext, decimal, decimal> _pointsForPlace;

    private HighPointPlacesBehindFormula(string name, FormulaStep step, string last,
        Func<FormulaContext, int> lastPlace, Func<FormulaContext, decimal, decimal> pointsForPlace)
    {
        Name = name;
        Step = step;
        _last = last;
        _lastPlace = lastPlace;
        _pointsForPlace = pointsForPlace;
    }

    // High point percentage: first scores the boats that came to the start, each later place
    // one less, no less than 0. Finishers score by the boats ahead, so gaps in the places
    // entered don't matter.
    public static IScoreCodeFormula[] ForPercentage() =>
        All((_, count) => count, (context, place) => Math.Max(0m, BoatsAtStart(context) - place + 1));

    // Linear high point: first scores 100, each later place the step less. Finishers score by
    // the place entered, so the last place is never ahead of the last finisher's.
    public static IScoreCodeFormula[] ForLinear(decimal step) =>
        All((context, count) => context.Host.PlacesAreAsEntered ? Math.Max(count, LastPlaceEntered(context)) : count,
            (_, place) => 100m - ((place - 1) * step));

    // Top X: first scores 100, each later place one less, less one for each starter short of
    // five (TopXPoints).
    public static IScoreCodeFormula[] ForTopX() =>
        All((_, count) => count,
            (context, place) => 101m - Math.Max(0, 5 - Starters(context)) - place);

    private static IScoreCodeFormula[] All(Func<FormulaContext, int, int> lastPlace,
        Func<FormulaContext, decimal, decimal> pointsForPlace)
    {
        HighPointPlacesBehindFormula Create(string name, FormulaStep step, string last, Func<FormulaContext, int> count) =>
            new(name, step, last, context => lastPlace(context, count(context)), pointsForPlace);

        return
        [
            Create(FinishersPlusFormula.FormulaName, FormulaStep.Race, "the last finisher", Finishers),
            Create(CameToStartPlusFormula.FormulaName, FormulaStep.Race,
                "last place of the boats that came to starting area", BoatsAtStart),
            Create(StartersPlusFormula.FormulaName, FormulaStep.Race, "last place of the boats that started", Starters),
            // Never fewer than the boats at the start: with full race scores, the race can have
            // more boats than the series.
            Create(SeriesCompetitorsPlusFormula.FormulaName, FormulaStep.Series,
                "last place of the boats entered in series",
                context => Math.Max(context.Series.Competitors.Count, BoatsAtStart(context)))
        ];
    }

    public string Name { get; }
    public FormulaStep Step { get; }

    public decimal? Evaluate(FormulaContext context) =>
        _pointsForPlace(context, Math.Max(1, _lastPlace(context)) + (context.Code.FormulaValue ?? 0m));

    public string Describe(ScoreCode code)
    {
        var value = code.FormulaValue ?? 0m;
        if (value == 0m)
        {
            return $"Same as {_last}";
        }
        var places = value == 1m ? "place" : "places";
        return $"{value:0.###} {places} behind {_last}";
    }

    // A finisher is a boat with a place whose code doesn't adjust other scores, as the race
    // points rules count the boats ahead. RET and DSQ can be marked Finished.
    private static bool IsFinisher(FormulaContext context, Score score) =>
        score.Place > 0 && !context.Host.AdjustsOtherScores(score);

    private static int Finishers(FormulaContext context) =>
        context.Host.RaceScores(context.Race, context.Series).Count(s => IsFinisher(context, s));

    private static int LastPlaceEntered(FormulaContext context) =>
        context.Host.RaceScores(context.Race, context.Series)
            .Where(s => IsFinisher(context, s))
            .Max(s => s.Place) ?? 0;

    private static int Starters(FormulaContext context) =>
        context.Host.RaceScores(context.Race, context.Series).Count(context.Host.CountsAsStarted);

    private static int BoatsAtStart(FormulaContext context) =>
        context.Host.RaceScores(context.Race, context.Series).Count(context.Host.CameToStart);
}
