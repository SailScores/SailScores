using System.Linq;
using SailScores.Core.Scoring.RaceSets;
using Xunit;

namespace SailScores.Test.Unit.Core.Scoring;

// The HMS schedules as transcribed from the rules (docs/ScoringSystems/Hms2022.md, "Heat
// division").
public class HmsSchedulesTests
{
    public static TheoryData<HmsSchedule, int> Ranges => new()
    {
        { HmsSchedule.A4, 12 },
        { HmsSchedule.A6, 24 },
        { HmsSchedule.B4, 12 },
        { HmsSchedule.B6, 24 }
    };

    [Theory]
    [MemberData(nameof(Ranges))]
    public void Rows_EveryBoatCountToTheEventLimit_Listed(HmsSchedule schedule, int fewestBoats)
    {
        var rows = HmsSchedules.Rows(schedule);

        Assert.Equal(Enumerable.Range(fewestBoats, HmsSchedules.MaxBoats - fewestBoats + 1), rows.Keys.Order());
    }

    [Theory]
    [MemberData(nameof(Ranges))]
    public void Rows_EachRowsHeatSizes_AddUpToItsBoats(HmsSchedule schedule, int _)
    {
        foreach (var (boats, heats) in HmsSchedules.Rows(schedule))
        {
            foreach (var (count, sizes) in heats)
            {
                Assert.True(count >= 2 && count <= HmsSchedules.MaxHeats, $"{schedule} {boats}: {count} heats");
                Assert.Equal(count, sizes.Count);
                Assert.True(boats == sizes.Sum(), $"{schedule} {boats} boats, {count} heats: {string.Join(" ", sizes)}");
                Assert.All(sizes, size => Assert.InRange(size, 1, HmsSchedules.MaxBoatsPerHeat));
            }
        }
    }

    // Spot checks against the printed tables.
    [Theory]
    [InlineData(HmsSchedule.A4, 80, 5, new[] { 15, 15, 15, 15, 20 })] // the Advice Notes' 80 boat example
    [InlineData(HmsSchedule.A4, 28, 4, new[] { 8, 4, 4, 12 })]
    [InlineData(HmsSchedule.A6, 42, 4, new[] { 12, 8, 8, 14 })]
    [InlineData(HmsSchedule.B4, 16, 2, new[] { 6, 10 })] // the Advice Notes' 16 boat example
    [InlineData(HmsSchedule.B4, 84, 5, new[] { 16, 16, 16, 16, 20 })]
    [InlineData(HmsSchedule.B4, 39, 2, new[] { 18, 21 })] // printed 16 21, which doesn't add up
    [InlineData(HmsSchedule.B6, 79, 5, new[] { 15, 15, 15, 14, 20 })]
    [InlineData(HmsSchedule.B6, 60, 3, new[] { 18, 18, 24 })]
    public void HeatSizes_PrintedRow_Matches(HmsSchedule schedule, int boats, int heats, int[] expected)
    {
        Assert.Equal(expected, HmsSchedules.HeatSizes(schedule, boats, heats));
    }

    [Fact]
    public void HeatCounts_FewBoats_OneHeatOnly()
    {
        Assert.Equal(new[] { 1 }, HmsSchedules.HeatCounts(HmsSchedule.B4, 10));
    }

    [Fact]
    public void HeatCounts_ThirtyBoats_FewestFirst()
    {
        Assert.Equal(new[] { 2, 3, 4 }, HmsSchedules.HeatCounts(HmsSchedule.B4, 30));
    }

    // B6 is only for 24 to 84 boats (the Advice Notes).
    [Fact]
    public void HeatCounts_B6UnderTwentyFour_OneHeatOnly()
    {
        Assert.Equal(new[] { 1 }, HmsSchedules.HeatCounts(HmsSchedule.B6, 20));
    }

    [Theory]
    [InlineData(true, 4, HmsSchedule.A4)]
    [InlineData(true, 6, HmsSchedule.A6)]
    [InlineData(false, 4, HmsSchedule.B4)]
    [InlineData(false, 6, HmsSchedule.B6)]
    public void For_RaceBeforeAndPromoteCount_Schedule(bool afterSeeded, int promote, HmsSchedule expected)
    {
        Assert.Equal(expected, HmsSchedules.For(afterSeeded, promote));
        Assert.Equal(promote, HmsSchedules.PromoteCount(expected));
    }
}
