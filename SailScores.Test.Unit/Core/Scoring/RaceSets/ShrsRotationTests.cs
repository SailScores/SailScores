using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring.RaceSets;

// SHRS pre-assignment (3.2): planned heats keep Race 1's seeding bands and mix the boats.
public class ShrsRotationTests
{
    private static List<Guid> Boats(int count) => Enumerable.Range(0, count).Select(_ => Guid.NewGuid()).ToList();

    private static IReadOnlyList<IReadOnlyList<Guid>> Race1(IReadOnlyList<Guid> seeded, int heats) =>
        ShrsMovement.Seed(seeded, heats).Heats;

    // The band (from 0) of each boat: its seed's group of `heats`.
    private static Dictionary<Guid, int> Bands(IReadOnlyList<Guid> seeded, int heats) =>
        seeded.Select((id, i) => (id, band: i / heats)).ToDictionary(x => x.id, x => x.band);

    [Fact]
    public void SeedOrder_SnakeDealtRace_GivesTheBandsBack()
    {
        var seeded = Boats(6);
        var race1 = Race1(seeded, 3);

        var order = ShrsRotation.SeedOrder(race1);

        // Seeds 1-3 then 4-6, each band in heat order (the snake reverses the second band).
        Assert.Equal(new[] { seeded[0], seeded[1], seeded[2] }.ToHashSet(), order.Take(3).ToHashSet());
        Assert.Equal(new[] { seeded[3], seeded[4], seeded[5] }.ToHashSet(), order.Skip(3).ToHashSet());
    }

    [Fact]
    public void Propose_NineBoatsThreeHeats_NoBoatMeetsARace1HeatMate()
    {
        var seeded = Boats(9);
        var race1 = Race1(seeded, 3);

        var race2 = ShrsRotation.Propose(race1, race1, 3).Heats;

        Assert.Equal(3, race2.Count);
        Assert.All(race2, heat => Assert.Equal(3, heat.Count));
        var race1HeatOf = race1.SelectMany((h, i) => h.Select(id => (id, i))).ToDictionary(x => x.id, x => x.i);
        Assert.All(race2, heat => Assert.Equal(3, heat.Select(id => race1HeatOf[id]).Distinct().Count()));
        var bands = Bands(seeded, 3);
        Assert.All(race2, heat => Assert.Equal(3, heat.Select(id => bands[id]).Distinct().Count()));
    }

    [Fact]
    public void Propose_TwentyBoatsTwoHeats_HalfOfEachRace1HeatInEach()
    {
        var seeded = Boats(20);
        var race1 = Race1(seeded, 2);

        var race2 = ShrsRotation.Propose(race1, race1, 2).Heats;

        var race1Heat1 = race1[0].ToHashSet();
        Assert.All(race2, heat =>
        {
            Assert.Equal(10, heat.Count);
            Assert.Equal(5, heat.Count(race1Heat1.Contains));
        });
        var bands = Bands(seeded, 2);
        Assert.All(race2, heat => Assert.Equal(10, heat.Select(id => bands[id]).Distinct().Count()));
    }

    [Fact]
    public void Propose_PlanningSixRaces_KeepsBandsAndSpreadsMeetings()
    {
        var seeded = Boats(30);
        var past = new List<IReadOnlyList<Guid>>(Race1(seeded, 3));
        var bands = Bands(seeded, 3);

        for (int race = 2; race <= 6; race++)
        {
            var heats = ShrsRotation.Propose(Race1(seeded, 3), past, 3).Heats;
            Assert.All(heats, heat =>
            {
                Assert.Equal(10, heat.Count);
                Assert.Equal(10, heat.Select(id => bands[id]).Distinct().Count());
            });
            past.AddRange(heats);
        }

        // 6 races of 3 heats of 10: 810 meetings over the 405 pairs not in the same band, 2 each
        // on average. Planned a race at a time, no pair should meet more than 3 times.
        var together = new Dictionary<(Guid, Guid), int>();
        foreach (var heat in past)
        {
            foreach (var a in heat)
            {
                foreach (var b in heat.Where(b => a.CompareTo(b) < 0))
                {
                    together[(a, b)] = together.GetValueOrDefault((a, b)) + 1;
                }
            }
        }
        Assert.True(together.Values.Max() <= 3, $"A pair met {together.Values.Max()} times in 6 races.");
    }

    [Fact]
    public void Propose_LateEntry_GoesInTheLastBand()
    {
        var seeded = Boats(6);
        var race1 = Race1(seeded, 3);
        var late = Guid.NewGuid();

        var heats = ShrsRotation.Propose(race1, race1, 3, [late]).Heats;

        Assert.Equal(7, heats.Sum(h => h.Count));
        Assert.Contains(heats, h => h.Contains(late));
        Assert.True(heats.Max(h => h.Count) - heats.Min(h => h.Count) <= 1);
    }

    [Fact]
    public void Propose_MoreHeatsThanBoats_SaysSo()
    {
        var race1 = Race1(Boats(2), 2);

        var proposal = ShrsRotation.Propose(race1, race1, 3);

        Assert.Empty(proposal.Heats);
        Assert.Equal("2 boats can't sail in 3 heats.", proposal.Problem);
    }
}
