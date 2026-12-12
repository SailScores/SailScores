using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.RacePoints;
using SailScores.Core.Scoring.Tiebreaks;
using SailScores.Core.Scoring.Totals;

namespace SailScores.Core.Scoring.Systems;

// Team racing, RRS Appendix D (docs/Features-EventFormats-Teams.md). This recipe scores each
// boat's points in each race (D3.1): her finishing place, or the number of boats entitled to
// race, plus the code's added points (the TR+ formula). The team step (Scoring/TeamRacing)
// adds each side's points to decide each race (D3.4) and ranks the teams (D4.3, D4.4).
//
// The boats' series totals that this recipe produces aren't a team racing result: a boat has
// no score for races it didn't sail (scored as the default code) and nothing is discarded.
public static class TeamRacingAppendixD
{
    // A 3v3 when the system doesn't say.
    public const int DefaultBoatsPerTeam = 3;

    public static int BoatsPerTeam(ScoringSystem system) =>
        system?.EffectiveSettings?.BoatsPerTeam is int boats && boats > 0 ? boats : DefaultBoatsPerTeam;

    public static ScoringRecipe Create(ScoringSystem system) => new()
    {
        Name = "Team Racing (Appendix D)",
        RacePoints = LowPointPlaces.TeamRacing,
        Formulas = FormulaSet.Standard.With(new TeamRacePlusFormula(2 * BoatsPerTeam(system))),
        Adjustments = [],
        Discards = [],
        Total = new SumOfScores(),
        Eligibility = [],
        Ranking = Ranking.By(new LowestTotal(zeroTotalRanksLast: true))
    };
}
