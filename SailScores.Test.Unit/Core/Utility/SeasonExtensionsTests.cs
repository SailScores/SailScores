using SailScores.Core.Model;
using Xunit;

namespace SailScores.Test.Unit.Core.Utility;

public class SeasonExtensionsTests
{
    private static readonly Season Season2026 = new() { Name = "2026" };

    [Fact]
    public void PrefixName_NameWithoutSeason_AddsSeason()
    {
        Assert.Equal("2026 Spring", Season2026.PrefixName("Spring"));
    }

    [Fact]
    public void PrefixName_NameIncludesSeason_LeavesNameAlone()
    {
        Assert.Equal("2026 Spring", Season2026.PrefixName("2026 Spring"));
    }

    [Fact]
    public void PrefixName_NameIncludesSeasonInOtherCase_LeavesNameAlone()
    {
        var season = new Season { Name = "Winter" };

        Assert.Equal("WINTER Frostbite", season.PrefixName("WINTER Frostbite"));
    }

    [Fact]
    public void PrefixName_NoSeason_ReturnsName()
    {
        Assert.Equal("Spring", ((Season)null).PrefixName("Spring"));
    }
}
