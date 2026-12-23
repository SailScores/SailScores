using System.Collections.Generic;
using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Formulas;

// What a formula is evaluating: one competitor's score in one race.
public sealed class FormulaContext
{
    public IFormulaHost Host { get; init; }

    public CalculatedScore Score { get; init; }

    // The score's code definition.
    public ScoreCode Code { get; init; }

    public Race Race { get; init; }

    // Null when a code's value is worked out outside a series run (the DNF score for a
    // penalty can be).
    public SeriesResults Series { get; init; }

    // The competitor's results so far. Set for Series and Average formulas.
    public SeriesCompetitorResults Competitor { get; init; }

    // The boat counts of the heat the score is in, when the race is a heat of a RaceSet
    // (HEAT+, HEAT+ LOW, EVT+). Null for a race that isn't in a RaceSet.
    public RaceSets.HeatCounts Heat { get; init; }
}

// What a formula can ask of the calculator scoring the series. The answers depend on the
// calculator's score codes and on whether places are recalculated within a fleet.
public interface IFormulaHost
{
    // The formula for a score code name, following the calculator's lookup (an unknown code
    // is scored as the default code, DNC). Null for a blank code.
    IScoreCodeFormula FormulaFor(string codeName);

    bool CountsAsFinished(Score score);

    bool CameToStart(Score score);

    // A place with no code, or a code that counts as started.
    bool CountsAsStarted(Score score);

    // A code that moves the boats behind up a place (DSQ, DNF...): not counted as ahead.
    bool AdjustsOtherScores(Score score);

    // True when places are used as entered for the whole race; false when they are
    // recalculated within a fleet.
    bool PlacesAreAsEntered { get; }

    // The race's scores that count for boat numbers: every score, or only the fleet's when
    // places are recalculated within a fleet.
    IEnumerable<Score> RaceScores(Race race, SeriesResults series);

    decimal? DnfScore(Race race, SeriesResults series);

    // Discards the competitor is expected to have, for averages of non-discarded races.
    int ExpectedDiscards(SeriesCompetitorResults competitor);

    // True when scores of 0 count in averages (ScoringRecipe.ZeroIsAScore).
    bool AveragesCountZeroScores { get; }
}
