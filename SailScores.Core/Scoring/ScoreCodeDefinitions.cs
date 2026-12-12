using SailScores.Core.Model;
using System;
using System.Linq;

namespace SailScores.Core.Scoring
{
    public static class ScoreCodeDefinitions
    {
        // False when scoring falls back to the default code because the system (and the
        // systems it inherits from) has no code by this name; the same lookup as
        // ScoringPipeline.FindScoreCode. NHC counts as defined: handicap scoring assigns it
        // and leaves it to the default code on purpose.
        public static bool IsDefined(ScoringSystem system, string code)
        {
            if (system == null || String.IsNullOrWhiteSpace(code)
                || code.Equals(HandicapScoringCalculator.NhcCode, StringComparison.InvariantCultureIgnoreCase))
            {
                return true;
            }
            return (system.ScoreCodes?.Any(c => Matches(c, code)) ?? false)
                || (system.InheritedScoreCodes?.Any(c => Matches(c, code)) ?? false);
        }

        // Whether the code ties its boat with the boat finishing ahead: its formula is TIE, found
        // as scoring finds it. Without the system, or a code it doesn't define, the code named TIE.
        public static bool IsTie(ScoringSystem system, string code)
        {
            if (String.IsNullOrWhiteSpace(code))
            {
                return false;
            }
            var scoreCode = system?.ScoreCodes?.FirstOrDefault(c => Matches(c, code.Trim()))
                ?? system?.InheritedScoreCodes?.FirstOrDefault(c => Matches(c, code.Trim()));
            return scoreCode != null
                ? Formulas.TieFormula.IsTie(scoreCode)
                : code.Trim().Equals(Formulas.TieFormula.FormulaName, StringComparison.InvariantCultureIgnoreCase);
        }

        private static bool Matches(ScoreCode scoreCode, string code) =>
            scoreCode.Name?.Equals(code, StringComparison.InvariantCultureIgnoreCase) ?? false;
    }
}
