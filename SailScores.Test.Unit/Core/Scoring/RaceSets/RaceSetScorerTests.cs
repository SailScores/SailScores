using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.Formulas;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// RaceSetScorer and the RaceSet formulas, against HMS 2022 (docs/ScoringSystems/Hms2022.md).
// Heats are written top first as "boat:place" or "boat:place:CODE" or "boat:CODE"; code points
// come from the HMS score code formulas below, as the HMS base system will set them.
public class RaceSetScorerTests
{
    // The HMS base system's code formulas (each with Formula Value 1).
    private static readonly Dictionary<string, IScoreCodeFormula> HmsFormulas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DNF"] = new HeatPlusFormula(),
        ["NSC"] = new HeatPlusFormula(),
        ["RET"] = new HeatPlusFormula(),
        ["OCS"] = new HeatPlusFormula(),
        ["DNS"] = new HeatPlusFormula(),
        ["DNC"] = new HeatPlusLowFormula(),
        ["UFD"] = new EventPlusFormula(),
        ["BFD"] = new EventPlusFormula(),
        ["DSQ"] = new EventPlusFormula(),
        ["WDN"] = new EventPlusFormula(),
        ["DNE"] = new EventPlusFormula(),
    };

    private readonly Dictionary<string, Guid> _boats = new();

    [Fact]
    public void Score_AdviceNotesSixteenBoatExample_MatchesPublishedScores()
    {
        // HMS 2022 Advice Notes, "Scoring ~ An example with a 16 boat entry". Heat A has 10 boats
        // in finishing order A1-A10; four of them (here A2, A5, A7, A9 as P1-P4) were promoted
        // from heat B. A4 and B7 are DSQ, A8 is given redress, A9 is DNF and A10 DNC.
        var result = RunOn(16,
            "A1:1 P1:2 A3:3 A4:4:DSQ P2:5 A6:6 P3:7 A8:8:RDG P4:DNF A10:DNC",
            "P1:1 P2:2 P3:3 P4:4 B5:5 B6:6 B7:7:DSQ B8:8 B9:9 B10:10");

        AssertPoints(result, "A1", 1);
        AssertPoints(result, "P1", 2);
        AssertPoints(result, "A3", 3);
        AssertPoints(result, "A4", 17);
        AssertPoints(result, "P2", 4);
        AssertPoints(result, "A6", 5);
        AssertPoints(result, "P3", 6);
        // "She would have scored 7 points otherwise": redress keeps her place.
        AssertPlacePoints(result, "A8", 7);
        AssertPoints(result, "P4", 11);
        AssertPoints(result, "A10", 11);
        AssertPoints(result, "B5", 11);
        AssertPoints(result, "B6", 12);
        AssertPoints(result, "B7", 17);
        AssertPoints(result, "B8", 13);
        AssertPoints(result, "B9", 14);
        AssertPoints(result, "B10", 15);
    }

    [Fact]
    public void Score_RunOn_PromotedLowerHeatFinishesAreKeptButNotScored()
    {
        var result = RunOn(16,
            "A1:1 P1:2 A3:3",
            "P1:1 B2:2 B3:3");

        var lower = result.All.Single(s => s.Score.CompetitorId == _boats["P1"] && s.HeatIndex == 1);
        Assert.True(lower.Promoted);
        Assert.Null(lower.PlacePoints);
        Assert.Equal(0, Scored(result, "P1").HeatIndex);
        Assert.Equal(6, result.All.Count);
        Assert.Equal(5, result.Scored.Count);
    }

    [Fact]
    public void Score_RunOn_LowerHeatsContinueFromTheHeatsAbove()
    {
        var result = RunOn(9,
            "A1:1 A2:2 A3:3",
            "B1:1 B2:2 B3:3",
            "C1:1 C2:2 C3:3");

        AssertPoints(result, "B1", 4);
        AssertPoints(result, "C3", 9);
    }

    [Fact]
    public void Score_RunOn_CodesInAHigherHeatDoNotMoveBoatsBelow()
    {
        // HMS Advice Notes: boats in lower heats score as if boats with codes in higher heats
        // had finished correctly.
        var result = RunOn(6,
            "A1:1 A2:DNF A3:2:RET",
            "B1:1 B2:2 B3:3");

        AssertPoints(result, "A1", 1);
        AssertPoints(result, "A2", 4);
        AssertPoints(result, "A3", 4);
        AssertPoints(result, "B1", 4);
    }

    [Fact]
    public void Score_RunOn_DncScoresHeatLastAboveTheLowestHeatAndEventInIt()
    {
        // HMS 3.4(a) and (d).
        var result = RunOn(20,
            "A1:1 A2:DNC",
            "B1:1 B2:DNC");

        AssertPoints(result, "A2", 3);
        AssertPoints(result, "B2", 21);
    }

    [Fact]
    public void Score_RunOn_LowestHeatDnfScoresHeatLast()
    {
        // HMS 3.4(b). The MYA workbook's instructions sheet says the event + 1; its formulas
        // and the rule say the heat's last + 1.
        var result = RunOn(20,
            "A1:1 A2:2",
            "B1:1 B2:DNF B3:DNS");

        AssertPoints(result, "B2", 6);
        AssertPoints(result, "B3", 6);
    }

    [Fact]
    public void Score_RunOn_DsqAndDneScoreTheEventPlusOneInAnyHeat()
    {
        // HMS 3.4(c), (d).
        var result = RunOn(12,
            "A1:1 A2:2:DSQ",
            "B1:1 B2:DNE");

        AssertPoints(result, "A2", 13);
        AssertPoints(result, "B2", 13);
    }

    [Fact]
    public void Score_RunOn_WithdrawnBoatIsNotScheduledAndScoresEventPlusOne()
    {
        // HMS 1.3(d), 3.4(d): WDN is recorded in the lowest heat but isn't scheduled to sail, so it
        // doesn't count toward the heat's last place.
        var result = RunOn(6,
            "A1:1 A2:2",
            "B1:1 B2:DNF W1:WDN W2:WDN");

        AssertPoints(result, "B2", 5);
        AssertPoints(result, "W1", 7);
        Assert.Equal(4, Scored(result, "B2").Counts.HeatLast);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(5)]
    public void Score_RunOn_AnyNumberPromotedFromAHeat(int promoted)
    {
        // Heat B has 8 boats; the first `promoted` of them also sail in heat A.
        var lower = string.Join(" ", Enumerable.Range(1, 8).Select(i => $"B{i}:{i}"));
        var upper = string.Join(" ",
            new[] { "A1", "A2", "A3" }.Concat(Enumerable.Range(1, promoted).Select(i => $"B{i}"))
                .Select((boat, i) => $"{boat}:{i + 1}"));

        var result = RunOn(11, upper, lower);

        int heatA = 3 + promoted;
        // Heat B's first boat left in it continues from heat A.
        AssertPoints(result, $"B{promoted + 1}", heatA + 1);
        Assert.Equal(heatA, Scored(result, "A1").Counts.HeatLast);
        Assert.Equal(11, Scored(result, "B8").Counts.HeatLast);
        Assert.Equal(promoted, result.All.Count(s => s.Promoted));
    }

    [Fact]
    public void Score_RunOn_BoatPromotedByRedressHasOnlyAResultInTheHeatAbove()
    {
        // RRS 61.4(c): the protest committee promotes B5 without moving the four promoted boats.
        // B5 isn't recorded in heat B (MYA Full instructions 6.4.3), so heat A has an extra boat
        // and heat B one fewer.
        var result = RunOn(10,
            "A1:1 B1:2 B2:3 B3:4 B4:5 B5:6 A2:7",
            "B1:1 B2:2 B3:3 B4:4 B6:5 B7:6 B8:7");

        AssertPoints(result, "B5", 6);
        AssertPoints(result, "B6", 8);
        Assert.Equal(10, Scored(result, "B8").Counts.HeatLast);
    }

    [Fact]
    public void Score_RunOn_RepromotionAfterAPenalty()
    {
        // B1 was first in heat B but is DSQ before heat A starts, so B5 is promoted instead (MYA
        // Full instructions 6.1.2). B1 keeps its heat B result with its code.
        var result = RunOn(10,
            "A1:1 B2:2 B3:3 B4:4 B5:5",
            "B1:1:DSQ B2:2 B3:3 B4:4 B5:5 B6:6");

        Assert.False(result.All.Single(s => s.Score.CompetitorId == _boats["B1"]).Promoted);
        AssertPoints(result, "B1", 11);
        AssertPoints(result, "B6", 6);
    }

    [Fact]
    public void Score_RunOn_BoatPromotedTwiceInOneRace_IsScoredInTheHighestHeat()
    {
        var result = RunOn(9,
            "C1:1 A1:2 A2:3",
            "C1:1 B1:2 B2:3",
            "C1:1 C2:2 C3:3");

        Assert.Equal(0, Scored(result, "C1").HeatIndex);
        Assert.Equal(2, result.All.Count(s => s.Promoted));
        AssertPoints(result, "C1", 1);
        AssertPoints(result, "C2", 6);
    }

    [Fact]
    public void Score_RunOn_DeadHeatSharesTheTiedPlaces()
    {
        // RRS A7, HMS 1.5(b): three boats tied for heat B's 2nd share 2, 3 and 4.
        var result = RunOn(8,
            "A1:1 A2:2 A3:3",
            "B1:1 B2:2 B3:2 B4:2 B5:5");

        AssertPoints(result, "B2", 6);
        AssertPoints(result, "B4", 6);
        AssertPoints(result, "B5", 8);
    }

    [Fact]
    public void Score_RunOn_TieCodeTiesWithTheBoatAhead()
    {
        var result = RunOn(4, "A1:1 A2:2 A3:3:TIE A4:4");

        AssertPlacePoints(result, "A2", 2.5m);
        AssertPlacePoints(result, "A3", 2.5m);
        AssertPoints(result, "A4", 4);
    }

    [Fact]
    public void Score_Separately_HeatsArePlacedOnTheirOwn()
    {
        // HMS 2.3: in Race 1 each heat is a separate race.
        var result = Separately(17,
            "A1:1 A2:2 A3:3",
            "B1:1 B2:2");

        AssertPoints(result, "A1", 1);
        AssertPoints(result, "B1", 1);
        AssertPoints(result, "B2", 2);
        Assert.DoesNotContain(result.All, s => s.Promoted);
    }

    [Fact]
    public void Score_Separately_EveryCodeScoresTheLargestHeatPlusOne()
    {
        // HMS 2.4: one more than the boats scheduled in the largest heat of Race 1, less
        // withdrawn boats. A DSQ, a DNC in the lowest heat and a WDN score the same.
        var result = Separately(30,
            "A1:1 A2:2 A3:DNF A4:3:DSQ",
            "B1:1 B2:DNC W1:WDN W2:WDN W3:WDN");

        AssertPoints(result, "A3", 5);
        AssertPoints(result, "A4", 5);
        AssertPoints(result, "B2", 5);
        AssertPoints(result, "W1", 5);
        Assert.Equal(4, Scored(result, "B1").Counts.LargestHeat);
    }

    [Fact]
    public void Score_Separately_BoatInTwoHeats_IsAProblem()
    {
        var result = Separately(4, "A1:1 A2:2", "A1:1 B2:2");

        var problem = Assert.Single(result.Problems);
        Assert.Equal(RaceSetProblemKind.InSeveralSeparateHeats, problem.Kind);
        Assert.Equal(_boats["A1"], problem.CompetitorId);
        Assert.Equal(1, problem.HeatIndex);
        // Scored once, in the higher heat; the lower heat's places stand.
        Assert.Equal(0, Assert.Single(result.Scored, s => s.Score.CompetitorId == _boats["A1"]).HeatIndex);
        AssertPoints(result, "B2", 2);
    }

    [Fact]
    public void Score_BoatTwiceInOneHeat_IsAProblemAndScoredOnce()
    {
        var result = RunOn(3, "A1:1 A2:2 A1:3");

        var problem = Assert.Single(result.Problems);
        Assert.Equal(RaceSetProblemKind.RecordedTwiceInHeat, problem.Kind);
        Assert.Single(result.Scored, s => s.Score.CompetitorId == _boats["A1"]);
        AssertPoints(result, "A1", 1);
    }

    [Fact]
    public void Score_OneHeatRunOn_CodesFollowTheirFormulas()
    {
        // A single heat after Race 1 (SSI 9.1: a two-heat event reduced to one heat stays HMS):
        // it is the lowest heat, so DNC scores the event and DNF the heat's last.
        var result = RunOn(6, "A1:1 A2:2 A3:DNF A4:DNC W1:WDN");

        AssertPoints(result, "A3", 5);
        AssertPoints(result, "A4", 7);
        AssertPoints(result, "W1", 7);
    }

    [Fact]
    public void Score_LowestHeatIsTheLowestWithAScheduledBoat()
    {
        var result = RunOn(10, "A1:1 A2:DNC", "", "W1:WDN");

        Assert.True(Scored(result, "A2").Counts.IsLowestHeat);
        AssertPoints(result, "A2", 11);
    }

    [Theory]
    [InlineData("HEAT+")]
    [InlineData("HEAT+ LOW")]
    [InlineData("EVT+")]
    public void Evaluate_RaceNotInARaceSet_CountsTheBoatsInTheRace(string formulaName)
    {
        // A race outside a RaceSet is a RaceSet of one heat scored separately.
        var heat = ParseHeat("A1:1 A2:2 A3:DNF");
        var formula = FormulaSet.Standard.Find(formulaName);

        var points = formula.Evaluate(new FormulaContext
        {
            Host = new RaceScoresHost(heat.Scores),
            Code = new ScoreCode { Name = "DNF", Formula = formulaName, FormulaValue = 1 },
            Race = heat.Race
        });

        Assert.Equal(4, points);
    }

    private RaceSetResult RunOn(int eventBoats, params string[] heats) =>
        Score(HeatScoring.RunOn, eventBoats, heats);

    private RaceSetResult Separately(int eventBoats, params string[] heats) =>
        Score(HeatScoring.Separately, eventBoats, heats);

    private RaceSetResult Score(HeatScoring scoring, int eventBoats, string[] heats) =>
        RaceSetScorer.Score(heats.Select(ParseHeat).ToList(), scoring, eventBoats, new TestCodes());

    private RaceSetHeat ParseHeat(string heat)
    {
        var race = new Race { Id = Guid.NewGuid() };
        var scores = heat.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry =>
            {
                var parts = entry.Split(':');
                bool hasPlace = int.TryParse(parts[1], out var place);
                return new Score
                {
                    Id = Guid.NewGuid(),
                    CompetitorId = Boat(parts[0]),
                    Race = race,
                    RaceId = race.Id,
                    Place = hasPlace ? place : null,
                    Code = hasPlace ? parts.ElementAtOrDefault(2) : parts[1]
                };
            })
            .ToList();
        return new RaceSetHeat { Race = race, Scores = scores };
    }

    private Guid Boat(string name)
    {
        if (!_boats.TryGetValue(name, out var id))
        {
            id = Guid.NewGuid();
            _boats[name] = id;
        }
        return id;
    }

    private RaceSetScore Scored(RaceSetResult result, string boat) =>
        result.Scored.Single(s => s.Score.CompetitorId == _boats[boat]);

    // A finisher's points are its place points; a code's come from its HMS formula.
    private void AssertPoints(RaceSetResult result, string boat, decimal expected)
    {
        var scored = Scored(result, boat);
        decimal? points = scored.Score.Code is { } code && HmsFormulas.TryGetValue(code, out var formula)
            ? formula.Evaluate(new FormulaContext
            {
                Code = new ScoreCode { Name = code, Formula = formula.Name, FormulaValue = 1 },
                Race = scored.Score.Race,
                Heat = scored.Counts
            })
            : scored.PlacePoints;
        Assert.Equal(expected, points);
    }

    private void AssertPlacePoints(RaceSetResult result, string boat, decimal expected) =>
        Assert.Equal(expected, Scored(result, boat).PlacePoints);

    // Only the race's scores are asked for.
    private sealed class RaceScoresHost(IReadOnlyList<Score> scores) : IFormulaHost
    {
        public bool PlacesAreAsEntered => throw new NotSupportedException();
        public bool AdjustsOtherScores(Score score) => throw new NotSupportedException();

        public IEnumerable<Score> RaceScores(Race race, SeriesResults series) => scores;
        public IScoreCodeFormula FormulaFor(string codeName) => throw new NotSupportedException();
        public bool CountsAsFinished(Score score) => throw new NotSupportedException();
        public bool CameToStart(Score score) => throw new NotSupportedException();
        public bool CountsAsStarted(Score score) => throw new NotSupportedException();
        public decimal? DnfScore(Race race, SeriesResults series) => throw new NotSupportedException();
        public int ExpectedDiscards(SeriesCompetitorResults competitor) => throw new NotSupportedException();
        public bool AveragesCountZeroScores => false;
    }

    // Codes as the HMS base system will have them: RDG and TIE keep the place; WDN isn't
    // scheduled.
    private sealed class TestCodes : IRaceSetCodes
    {
        public bool TakesPlace(Score score) =>
            score.Place.HasValue
            && (score.Code == null || score.Code is "RDG" or "TIE");

        public bool IsTie(Score score) => score.Code == "TIE";

        public bool IsScheduled(Score score) => score.Code != "WDN";
    }
}
