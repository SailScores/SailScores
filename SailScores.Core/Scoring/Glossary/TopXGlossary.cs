using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Glossary;

// Top X, Linear High Point and VARC 2026: codes that didn't come to the start score nothing
// (saying whether they count as participation). VARC 2026 scores a code fixed at 0 one behind the
// last starter, and shows it so.
public sealed class TopXGlossary(bool fixedAtZeroIsOneBehindLast = false) : ICodeGlossary
{
    public string Formula(ScoringWorkspace workspace, ScoreCode code)
    {
        string formula;
        if (GlossaryText.CountsAsParticipation(code) && !GlossaryText.CameToStart(code))
        {
            formula = "Participation but not scored.";
        }
        else if (!GlossaryText.CameToStart(code))
        {
            formula = "No participation, no score.";
        }
        else
        {
            formula = GlossaryText.Formula(workspace.Formulas, code);
        }
        return fixedAtZeroIsOneBehindLast ? GlossaryText.FixedAtZeroAsOneBehindLast(formula) : formula;
    }
}
