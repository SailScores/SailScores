using System;
using System.Linq;
using SailScores.Core.Model;
using Xunit;

namespace SailScores.Test.Unit.Core;

// Club features (docs/Features-ClubFeatureFlags.md): piloted with chosen clubs, then removed.
public class ClubFeatureTests
{
    // Each feature is gone by its remove-by date: given to every club (its entry and checks
    // deleted) or dropped. When this fails, do one of those, or move the date on purpose.
    [Fact]
    public void All_NotPastTheirRemoveByDate()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var overdue = ClubFeature.All
            .Where(f => f.RemoveBy < today)
            .Select(f => $"{f.Key} (remove by {f.RemoveBy:yyyy-MM-dd})")
            .ToList();

        Assert.True(overdue.Count == 0,
            "Club features past their remove-by date: " + String.Join(", ", overdue)
            + ". Give each to every club and delete it, or drop it, or move its date.");
    }

    // Keys are stored comma-separated in Clubs.Features.
    [Fact]
    public void All_KeysAreLettersOnlyAndUnique()
    {
        Assert.All(ClubFeature.All, f => Assert.Matches("^[A-Za-z]+$", f.Key));
        Assert.Equal(ClubFeature.All.Count,
            ClubFeature.All.Select(f => f.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static readonly ClubFeature Rotation = new("BoatRotation", "Boat rotation", new DateOnly(2027, 6, 1));

    [Theory]
    [InlineData("BoatRotation", true)]
    [InlineData("boatrotation", true)]
    [InlineData(" Teams , BoatRotation ", true)]
    [InlineData("Teams", false)]
    [InlineData("BoatRotationPilot", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HasFeature_ByTheClubsFeatureKeys(string features, bool expected)
    {
        Assert.Equal(expected, new Club { Features = features }.HasFeature(Rotation));
    }

    [Fact]
    public void HasFeature_NoFeature_False()
    {
        Assert.False(new Club { Features = "BoatRotation" }.HasFeature(null));
    }
}
