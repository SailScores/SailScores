using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Scoring.Formulas;

// An average formula that leaves out the RaceSet scored in separate heats (HMS Race 1) once the
// boat has other races: HMS 1.8(c), "Should it be necessary to calculate a boat's average
// score, her Race 1 score shall be excluded." A single-heat Race 1 counts like any race.
// Otherwise the same as the formula it wraps.
public sealed class SeparateHeatsLeftOutFormula : IScoreCodeFormula
{
    private readonly IScoreCodeFormula _average;

    public SeparateHeatsLeftOutFormula(IScoreCodeFormula average)
    {
        _average = average;
    }

    public string Name => _average.Name;
    public FormulaStep Step => _average.Step;

    public decimal? Evaluate(FormulaContext context)
    {
        var competitor = context.Competitor;
        if (competitor?.CalculatedScores == null)
        {
            return _average.Evaluate(context);
        }
        var races = competitor.CalculatedScores.Keys.ToList();
        if (!races.Any(r => RaceSetColumn.IsLeftOut(r, races)))
        {
            return _average.Evaluate(context);
        }

        var kept = new SeriesCompetitorResults
        {
            Competitor = competitor.Competitor,
            CalculatedScores = competitor.CalculatedScores
                .Where(kv => !RaceSetColumn.IsLeftOut(kv.Key, races))
                .ToDictionary(kv => kv.Key, kv => kv.Value)
        };
        return _average.Evaluate(new FormulaContext
        {
            Host = context.Host,
            Score = context.Score,
            Code = context.Code,
            Race = context.Race,
            Series = context.Series,
            Competitor = kept,
            Heat = context.Heat
        });
    }

    public string Describe(ScoreCode code) => _average.Describe(code) + ", Race 1 excluded";
}
