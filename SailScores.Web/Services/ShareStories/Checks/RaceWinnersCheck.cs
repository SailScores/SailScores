using Microsoft.Extensions.Localization;
using SailScores.Web.Resources;

namespace SailScores.Web.Services.ShareStories.Checks;

// Wins spread around the fleet, told one of two ways:
//   "5 different race winners in 8 races", "7 of 12 boats won a race in 18 races" or
//   "All 6 boats won a race in 9 races":
//     many winners for the chances there were. A fleet can't have more winners than races or
//     boats, so the count is measured against whichever is smaller.
//   "No boat won more than 2 of 18 races": no one dominated a long series.
// Whichever is stronger is told.
public class RaceWinnersCheck : IShareStoryCheck
{
    public const int MinimumStrength = 40;
    public const int MaximumStrength = 50;
    public const int NoDominantBoatStrength = 45;

    private const int MinimumRaces = 5;
    private const int MinimumWinners = 4;
    // At least half of the possible winners won a race.
    private const decimal MinimumWinnerShare = 0.5m;

    private const int NoDominantBoatMinimumRaces = 8;
    // The most wins by one boat is at most this share of the races.
    private const decimal NoDominantBoatMaximumShare = 0.15m;

    private readonly IStringLocalizer<SharedResource> _localizer;

    public RaceWinnersCheck(IStringLocalizer<SharedResource> localizer)
    {
        _localizer = localizer;
    }

    public ShareStory Check(ShareStoryContext context)
    {
        var races = context.SailedRaces;
        if (races.Count < MinimumRaces)
        {
            return null;
        }

        var winsByBoat = races
            .SelectMany(context.RaceWinners)
            .GroupBy(c => c.Id)
            .Select(g => g.Count())
            .ToList();
        if (winsByBoat.Count < MinimumWinners)
        {
            return null;
        }

        var manyWinners = ManyWinners(context, winsByBoat.Count);
        var noDominantBoat = NoDominantBoat(races.Count, winsByBoat.Max());
        if (manyWinners == null || (noDominantBoat?.Strength ?? 0) > manyWinners.Strength)
        {
            return noDominantBoat;
        }
        return manyWinners;
    }

    private ShareStory ManyWinners(ShareStoryContext context, int winnerCount)
    {
        var raceCount = context.SailedRaces.Count;
        var boatCount = context.BoatsThatSailed;
        var possibleWinners = Math.Min(raceCount, boatCount);
        if (possibleWinners == 0)
        {
            return null;
        }

        var share = Math.Min(1m, (decimal)winnerCount / possibleWinners);
        if (share < MinimumWinnerShare)
        {
            return null;
        }

        // Half of the possible winners is the weakest story; all of them, the strongest.
        var strength = MinimumStrength + (int)Math.Round(
            (MaximumStrength - MinimumStrength) * (share - MinimumWinnerShare) / (1m - MinimumWinnerShare),
            MidpointRounding.AwayFromZero);

        string text;
        if (boatCount >= raceCount)
        {
            text = _localizer["{0} different race winners in {1} races", winnerCount, raceCount];
        }
        else if (winnerCount == boatCount)
        {
            text = _localizer["All {0} boats won a race in {1} races", boatCount, raceCount];
        }
        else
        {
            text = _localizer["{0} of {1} boats won a race in {2} races", winnerCount, boatCount, raceCount];
        }
        return new ShareStory(nameof(RaceWinnersCheck), strength, text);
    }

    private ShareStory NoDominantBoat(int raceCount, int mostWins)
    {
        // One win each is told better as many winners.
        if (raceCount < NoDominantBoatMinimumRaces
            || mostWins < 2
            || mostWins > raceCount * NoDominantBoatMaximumShare)
        {
            return null;
        }

        return new ShareStory(
            nameof(RaceWinnersCheck),
            NoDominantBoatStrength,
            _localizer["No boat won more than {0} of {1} races", mostWins, raceCount]);
    }
}
