using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;

namespace SailScores.Core.Scoring.RacePoints;

// Appendix A low point: a boat's points are its place (first 1, second 2...), or with
// Appendix A's alternatives, a different value for first. Tied boats share the average of
// the places they cover.
//
// The place is the boat's place in the whole race, or, when places are recalculated within a
// fleet, one more than the boats ahead of it that don't have a code which moves others up.
// Ties: boats with the same place, or a run of boats where each after the first has a TIE
// code.
public sealed class LowPointPlaces : IRacePointsRule
{
    public static readonly LowPointPlaces AppendixA = new(firstPlace: 1m, tiedFirstPlace: 1m);
    // Low point averages count the boats ahead, except in a fleet series that uses full race
    // scores, where they take the whole-race place as Appendix A does.
    public static readonly LowPointPlaces LowPointAverage =
        new(firstPlace: 1m, tiedFirstPlace: 1m, wholeRacePlaceOnlyForFullRaceScores: true);
    public static readonly LowPointPlaces FirstIsZero = new(firstPlace: 0m, tiedFirstPlace: 0m);
    public static readonly LowPointPlaces FirstIsPoint7 = new(firstPlace: 0.7m, tiedFirstPlace: 0.7m);
    public static readonly LowPointPlaces FirstIsPoint75 = new(firstPlace: 0.75m, tiedFirstPlace: 0.75m);
    // Team racing always counts the boats ahead, so a boat scored as retired after finishing
    // moves the boats behind her up a place (RRS D3.1(e)), whatever the series' fleet.
    public static readonly LowPointPlaces TeamRacing =
        new(firstPlace: 1m, tiedFirstPlace: 1m, alwaysCountBoatsAhead: true);

    private readonly decimal _firstPlace;
    private readonly decimal _tiedFirstPlace;
    private readonly bool _wholeRacePlaceOnlyForFullRaceScores;
    private readonly bool _alwaysCountBoatsAhead;

    // firstPlace: the points for first. tiedFirstPlace: what first counts as when it is
    // averaged into a tie. The boat's place in the whole race is used when the workspace says
    // to (no fleet, or full race scores); with wholeRacePlaceOnlyForFullRaceScores, only in a
    // fleet series with full race scores; with alwaysCountBoatsAhead, never. Otherwise the
    // boats ahead are counted.
    private LowPointPlaces(decimal firstPlace, decimal tiedFirstPlace, bool wholeRacePlaceOnlyForFullRaceScores = false,
        bool alwaysCountBoatsAhead = false)
    {
        _firstPlace = firstPlace;
        _tiedFirstPlace = tiedFirstPlace;
        _wholeRacePlaceOnlyForFullRaceScores = wholeRacePlaceOnlyForFullRaceScores;
        _alwaysCountBoatsAhead = alwaysCountBoatsAhead;
    }

    public decimal? PerfectScore(ScoringWorkspace workspace, IEnumerable<Score> allScores, Score score) => 1;

    public decimal? Score(ScoringWorkspace workspace, IEnumerable<Score> allScores, Score score)
    {
        if (score == null)
        {
            throw new ArgumentNullException(nameof(score));
        }

        decimal? points;
        var useWholeRacePlace = !_alwaysCountBoatsAhead && (_wholeRacePlaceOnlyForFullRaceScores
            ? workspace.UseFullRaceScores
            : workspace.UseOriginalPlace);
        if (useWholeRacePlace && score.Place.HasValue && string.IsNullOrEmpty(score.Code))
        {
            points = Convert.ToDecimal(score.Place.Value);
        }
        else
        {
            points = Convert.ToDecimal(allScores.Count(s =>
                score.Place.HasValue
                && s.Race == score.Race
                && s.Place < score.Place
                && !workspace.Host.AdjustsOtherScores(s)) + 1);
        }

        // Checks the points, not the place, so it works when places are recalculated
        // within a fleet.
        if (points == 1)
        {
            points = _firstPlace;
        }

        return TiedScore(workspace.Host, allScores, score) ?? points;
    }

    // The average of the places a tie covers, or null when the boat isn't tied.
    private decimal? TiedScore(IScoringHost host, IEnumerable<Score> allScores, Score score)
    {
        // Other results with the same place are ties.
        int numTied = allScores.Count(s =>
            score.Place.HasValue
            && s.Race == score.Race
            && s.Place == score.Place
            && !host.AdjustsOtherScores(s));

        int tieBase = score.Place ?? 1;
        if (numTied == 1)
        {
            var tmpScore = score;
            bool tie;
            // A TIE code: look back through the boats ahead until one isn't a tie.
            if (TieFormula.IsTie(host.GetScoreCode(score?.Code)))
            {
                do
                {
                    numTied++;
                    var previousScore = PreviousScore(allScores, tmpScore);
                    tieBase = previousScore?.Place ?? tieBase;
                    tie = TieFormula.IsTie(host.GetScoreCode(previousScore?.Code));
                    tmpScore = previousScore;
                } while (tie);
            }

            // And forward through boats behind with a TIE code.
            tmpScore = score;
            do
            {
                var nextScore = NextScore(allScores, tmpScore);
                tie = TieFormula.IsTie(host.GetScoreCode(nextScore?.Code));
                if (tie)
                {
                    numTied++;
                }
                tmpScore = nextScore;
            } while (tie);
        }

        if (numTied > 1)
        {
            decimal total = 0;
            for (int i = 0; i < numTied; i++)
            {
                total += tieBase == 1 && i == 0 ? _tiedFirstPlace : tieBase + i;
            }
            return total / numTied;
        }

        return null;
    }

    private static Score NextScore(IEnumerable<Score> allScores, Score score) =>
        allScores.FirstOrDefault(s => s.Race == score.Race && s.Place == score.Place + 1);

    private static Score PreviousScore(IEnumerable<Score> allScores, Score score) =>
        allScores
            .Where(s => s.Race == score.Race && s.Place < score.Place)
            .OrderByDescending(s => s.Place)
            .FirstOrDefault();
}
