using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Formulas;

// TR+ for team racing (RRS Appendix D3.1): a boat that finished and keeps her place (a code
// marked Preserve Result, with a place) scores her place; any other boat scores the number of
// boats entitled to race. Then the Formula Value is added: OCS 10 (D3.1(b)), not sailing the
// course 6 (D3.1(c)), a protest committee's penalty 6 (D3.3(b)).
//
// Places come from the race's place scoring (LowPointPlaces.TeamRacing), so a boat scored as
// retired after finishing (a code marked Adjust Other Scores) moves the boats behind her up a
// place (D3.1(e)). Codes that keep a place (OCS, NSC, PEN) don't adjust other scores.
public sealed class TeamRacePlusFormula : IScoreCodeFormula
{
    public const string FormulaName = "TR+";

    private readonly int? _boatsEntitled;

    // boatsEntitled: two teams' boats (6 in a 3v3). Null counts the race's scores.
    public TeamRacePlusFormula(int? boatsEntitled)
    {
        _boatsEntitled = boatsEntitled;
    }

    public string Name => FormulaName;
    public FormulaStep Step => FormulaStep.Race;

    public decimal? Evaluate(FormulaContext context)
    {
        var value = context.Code?.FormulaValue ?? 0m;
        var place = context.Score.ScoreValue ?? context.Score.RawScore?.Place;
        if ((context.Code?.PreserveResult ?? false) && place > 0)
        {
            return place.Value + value;
        }
        return BoatsEntitled(context) + value;
    }

    private int BoatsEntitled(FormulaContext context)
    {
        if (_boatsEntitled > 0)
        {
            return _boatsEntitled.Value;
        }
        var count = 0;
        foreach (var _ in context.Host.RaceScores(context.Race, context.Series))
        {
            count++;
        }
        return count;
    }

    public string Describe(ScoreCode code) =>
        (code.PreserveResult ?? false ? "Place (boats entitled to race if not finished)" : "Boats entitled to race")
        + ((code.FormulaValue ?? 0m) == 0m ? "" : $" + {code.FormulaValue?.ToString("0.###")}");
}
