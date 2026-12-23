using SailScores.Core.Model;

namespace SailScores.Core.Scoring.Formulas;

// A penalty that can't score worse than DNF (PLC%, PLC+), so it needs the DNF score. A DNF code
// scored with one of these would need its own score, so the pipeline uses this DNF score
// instead (ScoringPipeline.GetDnfScore).
public interface IDnfLimitedFormula : IScoreCodeFormula
{
    decimal DnfScoreWhenDnfUsesThis(IFormulaHost host, Race race, SeriesResults series);
}
