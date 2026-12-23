using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Formulas;

namespace SailScores.Core.Scoring;

// PLC% and PLC+ can't score worse than DNF, so DNF can't be scored with them.
public static class DnfFormulaCheck
{
    private const string Dnf = "DNF";

    // True when saving this code would leave the system's DNF scored with PLC% or PLC+, itself
    // or through the codes it scores like. False when a code other than this one causes it.
    public static bool MakesDnfDependOnItself(ScoringSystem system, ScoreCode saved)
    {
        ScoreCode Find(string name)
        {
            if (NamesMatch(saved.Name, name))
            {
                return saved;
            }
            return (system.ScoreCodes ?? [])
                .Where(c => saved.Id == Guid.Empty || c.Id != saved.Id)
                .Concat(system.InheritedScoreCodes ?? [])
                .FirstOrDefault(c => NamesMatch(c.Name, name));
        }

        var usesSaved = false;
        var seen = new HashSet<ScoreCode>(ReferenceEqualityComparer.Instance);
        var code = Find(Dnf);
        while (code != null && seen.Add(code))
        {
            usesSaved |= ReferenceEquals(code, saved);
            var formula = FormulaSet.Standard.Find(code);
            if (formula is not ScoreLikeFormula)
            {
                return usesSaved && formula is IDnfLimitedFormula;
            }
            code = Find(code.ScoreLike);
        }
        return false;
    }

    private static bool NamesMatch(string a, string b) =>
        string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
