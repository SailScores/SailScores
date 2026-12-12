using System.Collections.Generic;
using SailScores.Core.Model;
using SailScores.Web.Models.SailScores;
using Xunit;

namespace SailScores.Test.Unit.Web.Models;

public class RegattaViewModelTests
{
    private static RegattaViewModel MakeRegatta(string name) => new()
    {
        Name = name,
        Season = new Season { Name = "2026" },
        Fleets = new List<Fleet>()
    };

    [Theory]
    [InlineData("Fall", "2026 Fall Regatta")]
    [InlineData("Fall Regatta", "2026 Fall Regatta")]
    [InlineData("2026 Fall", "2026 Fall Regatta")]
    [InlineData("2026 Fall Regatta", "2026 Fall Regatta")]
    public void FullRegattaName_SeasonOrRegattaInName_RepeatsNeither(string name, string expected)
    {
        Assert.Equal(expected, MakeRegatta(name).FullRegattaName);
    }

}
