using System;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Scoring.Tiebreaks;

// HMS 1.5(a), first part: the most first places, then the most second places and so on.
// A place is the boat's place in the order of finishing places (in a RaceSet, its RaceSet
// place; tied boats share the first of their places). A code counts as the place its points
// stand for (a DNC scoring 9 is a 9th); points that aren't a whole number (redress such as
// RDG 2.5) aren't a place. Discards are included. Race 1, when scored in separate heats, is
// left out (1.5(c)). This differs from the MYA workbook, which compares scores sorted best to
// worst (decided 2026-11-21).
public sealed class HmsMostPlaces : ITieBreak
{
    public int Compare(ScoringWorkspace workspace, SeriesCompetitorResults x, SeriesCompetitorResults y)
    {
        var xPlaces = PlacesBestFirst(workspace, x);
        var yPlaces = PlacesBestFirst(workspace, y);
        // Comparing the sorted places counts firsts, then seconds: at the first difference the
        // lower place wins, and a boat with no more places loses to one that has another.
        for (int i = 0; i < Math.Max(xPlaces.Length, yPlaces.Length); i++)
        {
            var xPlace = i < xPlaces.Length ? xPlaces[i] : int.MaxValue;
            var yPlace = i < yPlaces.Length ? yPlaces[i] : int.MaxValue;
            if (xPlace != yPlace)
            {
                return xPlace < yPlace ? -1 : 1;
            }
        }
        return 0;
    }

    private static int[] PlacesBestFirst(ScoringWorkspace workspace, SeriesCompetitorResults results)
    {
        var races = results.CalculatedScores.Keys.ToList();
        return results.CalculatedScores
            .Where(kv => !RaceSetColumn.IsLeftOut(kv.Key, races))
            .Select(kv => kv.Value)
            .Select(score => ScoredByPlace(workspace, score.RawScore?.Code)
                ? EnteredPlace(score.RawScore)
                : PlaceOfPoints(score.ScoreValue))
            .Where(p => p.HasValue)
            .Select(p => p.Value)
            .OrderBy(p => p)
            .ToArray();
    }

    private static int? EnteredPlace(Score score) => score?.Place > 0 ? score.Place : null;

    // The place a code's points stand for: whole points, 9 for a 9th. Null for none or a fraction.
    public static int? PlaceOfPoints(decimal? points) =>
        points > 0 && points.Value == Decimal.Truncate(points.Value) ? (int)points.Value : null;

    // No code, or a code that keeps the place's points (TIE).
    private static bool ScoredByPlace(ScoringWorkspace workspace, string code) =>
        String.IsNullOrWhiteSpace(code)
        || (workspace.Host.FormulaFor(code)?.Step ?? FormulaStep.None) == FormulaStep.None;
}
