using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// Cox-Sprague and Top X high point.
//
// Quirk: Cox-Sprague scores every coded result that came to the start (except TIE) as one place
// behind the last starter, so PLC% codes such as ZFP don't use the place or a penalty. See
// docs/Scoring-Quirks.md.
public class HighPointScenarioTests
{
    [Fact]
    public void CoxSprague_PlacePlusPercent_ScoresOneBehindLast()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Race("A:ZFP@1 B:2 C:3 D:4 E:5")
            .Score();

        // Five starters: 52, 46, 42, 38, 35, and 32 for a sixth place.
        ScenarioAssert.Scores(results, "A", "ZFP 32");
        ScenarioAssert.Scores(results, "B", "2:46");
    }

    [Fact]
    public void CoxSprague_Discard_DropsRaceThatLowersPercentMost()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Discards("0,0,1")
            .Race("A:1 B:2 C:3 D:4")
            .Race("A:1 B:2 C:3 D:4")
            .Race("A:4 B:1 C:2 D:3")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:43 1:43 (4:29)");
        ScenarioAssert.Scores(results, "B", "(2:37) 2:37 1:43");
        Assert.Equal(100m, results.For("A").TotalScore);
    }

    [Fact]
    public void CoxSprague_NoRaceAtStart_NothingToDiscard()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Discards("0,1")
            .Race("A:DNS B:1 C:2")
            .Race("A:DNS B:1 C:2")
            .Score();

        ScenarioAssert.Scores(results, "A", "DNS 0 DNS 0");
    }

    // Issue 413: averages are left unscored.
    [Fact]
    public void CoxSprague_Average_ScoresNothing()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Race("A:1 B:2 C:3")
            .Race("A:RDGAve B:1 C:2")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:31 RDGAve null");
    }

    [Fact]
    public void TopX_PlacePlusPercent_TakesPercentOfBoatsAtStartOffThePlace()
    {
        // 20% of 10 boats is 2 points, down to the DNF score (one behind 10 boats: 90).
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Race("A:ZFP@1 B:2 C:3 D:4 E:5 F:6 G:7 H:8 I:9 J:DNF")
            .Race("B:1 C:2 D:3 E:4 F:5 G:6 H:7 I:8 J:9 A:ZFP@10")
            .Score();

        ScenarioAssert.Scores(results, "A", "ZFP 98 ZFP 90");
        ScenarioAssert.Scores(results, "B", "2:99 1:100");
        ScenarioAssert.Scores(results, "J", "DNF 90 9:92");
    }

    [Theory]
    [InlineData("PLC%", 50, "XYZ@2", "XYZ 96")]
    [InlineData("PLC+", null, "XYZ@2=1", "XYZ 98")]
    [InlineData("FIX", 80, "XYZ", "XYZ 80")]
    [InlineData("MAN", null, "XYZ=91.5", "XYZ 91.5")]
    [InlineData("FIN+", 1, "XYZ", "XYZ 96")]
    [InlineData("STR+", 2, "XYZ", "XYZ 94")]
    public void TopX_CodeAtStart_ScoresByItsFormula(string formula, int? value, string result, string expected)
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Code(new ScoreCode
            {
                Name = "XYZ", Formula = formula, FormulaValue = value, CameToStart = true, Started = true,
                PreserveResult = true, AdjustOtherScores = !result.Contains('@'), Discardable = true
            })
            .Race(result.Contains('@') ? $"A:1 B:{result} C:3 D:4 E:5" : $"A:1 B:{result} C:2 D:3 E:4")
            .Score();

        ScenarioAssert.Scores(results, "B", expected);
    }

    // The shared system's codes that aren't penalties keep scoring one behind the boats at the start.
    [Theory]
    [InlineData("BFD")]
    [InlineData("DNE")]
    [InlineData("DNF")]
    [InlineData("DNS")]
    [InlineData("DSQ")]
    [InlineData("OCS")]
    [InlineData("RET")]
    [InlineData("UFD")]
    public void TopX_SharedCodeAtStart_ScoresOneBehindBoatsAtStart(string code)
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Race($"A:1 B:2 C:3 D:4 E:5 F:{code} G:DNC")
            .Score();

        ScenarioAssert.Scores(results, "F", $"{code} 94");
    }

    // A code that didn't come to the start used to score 101, more than the winner.
    [Theory]
    [InlineData("DNC", "FIX", 0)]
    [InlineData("DNC", "CTS+", 1)]
    [InlineData("DNC", "SER+", 1)]
    [InlineData("XYZ", "FIX", 0)]
    public void TopX_CodeNotAtStart_ScoresZero(string code, string formula, int value)
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Code(new ScoreCode { Name = code, Formula = formula, FormulaValue = value, CameToStart = false, Discardable = true })
            .Race($"A:1 B:2 C:3 D:4 E:5 F:{code}")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:100");
        ScenarioAssert.Scores(results, "F", $"{code} 0");
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 199)]
    [InlineData(null, 295)]
    public void TopX_ScoresToCount_TotalsTheBestScores(int? scoresToCount, int expected)
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Settings(s => s.ScoresToCount = scoresToCount)
            .Race("A:1 B:2 C:3 D:4 E:5")
            .Race("A:5 B:1 C:2 D:3 E:4")
            .Race("A:2 B:1 C:3 D:4 E:5")
            .Score();

        ScenarioAssert.Totals(results, ("A", expected));
    }

    [Fact]
    public void TopX_ScoresNotCounted_ShowAsDiscards()
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Settings(s => s.ScoresToCount = 2)
            .Race("A:1 B:2 C:3 D:4 E:5")
            .Race("A:5 B:1 C:2 D:3 E:4")
            .Race("A:2 B:1 C:3 D:4 E:5")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:100 (5:96) 2:99");
    }

    // Three starters: a win is 98.
    [Fact]
    public void TopX_SeriesCompetitorsPlusOne_ScoresBehindEveryBoatInSeries()
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Code(new ScoreCode { Name = "RET", Formula = "SER+", FormulaValue = 1, CameToStart = true, Started = true })
            .Race("A:1 B:2 C:RET D:DNC")
            .Score();

        ScenarioAssert.Scores(results, "A", "1:98");
        ScenarioAssert.Scores(results, "C", "RET 94");
        Assert.Equal(98m, results.Score("A", 1).PerfectScoreValue);
    }

    [Fact]
    public void TopX_ParticipationPercent_IsNotTheScoresToCount()
    {
        var results = Scenario.With(ScoringCalculatorType.TopXHighPoint)
            .Participation(1)
            .Race("A:1 B:2 C:3 D:4 E:5")
            .Race("A:1 B:2 C:3 D:4 E:5")
            .Score();

        ScenarioAssert.Totals(results, ("A", 200));
    }

    [Fact]
    public void TopX_Registration_RequiresScoresToCount()
    {
        var system = new ScoringSystem { CalculatorType = ScoringCalculatorType.TopXHighPoint };

        var errors = ScoringCalculatorRegistry.GetValidationErrors(new ScoringSystem(), system);

        Assert.Contains(errors, e => e.PropertyName == nameof(ScoringSystemSettings.ScoresToCount));
    }

    [Fact]
    public void CoxSprague_NonDiscardableCodeAtStart_IsKept()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Discards("0,1")
            .Code(new ScoreCode
            {
                Name = "NDQ", Formula = "FIX", FormulaValue = 0, CameToStart = true, Started = true,
                Finished = false, Discardable = false, PreserveResult = false
            })
            .Race("A:1 B:2 C:3")
            .Race("A:NDQ B:1 C:2")
            .Score();

        // NDQ came to the start, so scores one behind last (17 of 3 starters). It can't be
        // discarded, and dropping the win would lower A's percentage, so both count.
        ScenarioAssert.Scores(results, "A", "1:31 NDQ 17");
    }

    [Fact]
    public void CoxSprague_NonDiscardableCodeAtStart_NextWorstRaceDiscarded()
    {
        var results = Scenario.With(ScoringCalculatorType.CoxSprague)
            .Discards("0,0,1")
            .Code(new ScoreCode
            {
                Name = "NDQ", Formula = "FIX", FormulaValue = 0, CameToStart = true, Started = true,
                Finished = false, Discardable = false, PreserveResult = false
            })
            .Race("A:1 B:2 C:3")
            .Race("A:NDQ B:1 C:2")
            .Race("C:1 B:2 A:3")
            .Score();

        // NDQ (17) is A's worst score but can't be discarded, so the 3rd (21) goes instead.
        ScenarioAssert.Scores(results, "A", "1:31 NDQ 17 (3:21)");
    }
}
