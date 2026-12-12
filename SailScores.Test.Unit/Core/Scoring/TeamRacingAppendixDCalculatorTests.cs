using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Test.Unit.Core.Scoring.Scenarios;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// Each boat's points in a team race (RRS D3.1), through the whole calculator with the shared
// base system's codes (Sql Utility Scripts/Create Team Racing Appendix D Scoring system.sql).
// The team step's own rules are in TeamRacing/TeamRaceScorerTests and RoundRobinRankerTests.
public class TeamRacingAppendixDCalculatorTests
{
    private static Scenario TeamRacing() => Scenario.With(ScoringCalculatorType.TeamRacingAppendixD);

    [Fact]
    public void Registration_MatchesWithBoatsPerTeam()
    {
        var registration = ScoringCalculatorRegistry.Get(ScoringCalculatorType.TeamRacingAppendixD);

        Assert.Equal(RaceStructure.Matches, registration.RaceStructure);
        Assert.Equal(nameof(ScoringSystemSettings.BoatsPerTeam), Assert.Single(registration.Fields).PropertyName);
    }

    [Fact]
    public void BaseSystem_ThreeBoatsPerTeam()
    {
        Assert.Equal(3, TeamRacing().System.EffectiveSettings.BoatsPerTeam);
    }

    // D3.1(a): boats that don't finish score the number of boats entitled to race, 6 in a 3v3.
    [Fact]
    public void Score_BoatsNotFinishing_ScoreBoatsEntitledToRace()
    {
        var results = TeamRacing()
            .Race("P1:1 S1:2 P2:3 S2:4 P3:DNF S3:DNS")
            .Score();

        ScenarioAssert.Scores(results, "P1", "1");
        ScenarioAssert.Scores(results, "P3", "DNF 6");
        ScenarioAssert.Scores(results, "S3", "DNS 6");
    }

    // D3.1(b), (c): OCS without returning adds 10 to her place; not sailing the course adds 6.
    [Fact]
    public void Score_OcsAndNotSailingTheCourse_AddToHerPlace()
    {
        var results = TeamRacing()
            .Race("P1:OCS@1 S1:2 P2:3 S2:NSC@4 P3:5 S3:6")
            .Score();

        ScenarioAssert.Scores(results, "P1", "OCS 11");
        ScenarioAssert.Scores(results, "S2", "NSC 10");
        ScenarioAssert.Scores(results, "P3", "5");
    }

    // D3.1(e): a boat scored as retired after finishing moves the boats behind her up a place,
    // even in a series without a fleet (whose places are otherwise taken as entered). "3:2" is
    // entered third, scored 2.
    [Fact]
    public void Score_RetiredAfterFinishing_BoatsBehindMoveUp()
    {
        var results = TeamRacing()
            .Race("P1:1 S1:RET@2 P2:3 S2:4 P3:5 S3:6")
            .Score();

        ScenarioAssert.Scores(results, "S1", "RET 6");
        ScenarioAssert.Scores(results, "P2", "3:2");
        ScenarioAssert.Scores(results, "S3", "6:5");
    }

    // A 2v2: boats that don't finish score 4.
    [Fact]
    public void Score_TwoBoatsPerTeam_NonFinishersScoreFour()
    {
        var results = TeamRacing()
            .Settings(s => s.BoatsPerTeam = 2)
            .Race("P1:1 S1:2 P2:3 S2:DNF")
            .Score();

        ScenarioAssert.Scores(results, "S2", "DNF 4");
    }
}
