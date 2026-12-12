using SailScores.Api.Enumerations;
using SailScores.Core.FlatModel;

namespace SailScores.Web.Services.ShareStories;

public enum ShareStoryKind
{
    Series,
    // Usually shared once it's over, so stories about how places changed are left out.
    Regatta
}

// Everything a story check may look at. Built once per series, so checks don't each re-sort
// the results.
public class ShareStoryContext
{
    public ShareStoryContext(
        FlatResults results,
        CompetitorLabeler labels,
        ShareStoryKind kind,
        DateOnly today)
    {
        Results = results;
        Labels = labels;
        Kind = kind;

        SailedRaces = (results.Races ?? Enumerable.Empty<FlatRace>())
            .Where(r => r.IsSeries != true
                && ((r.State ?? RaceState.Raced) == RaceState.Raced || r.State == RaceState.Preliminary))
            .OrderBy(r => r.Date)
            .ThenBy(r => r.Order)
            .ToList();

        var lastRace = SailedRaces.Max(r => r.Date);
        DaysSinceLastRace = lastRace.HasValue
            ? Math.Max(0, today.DayNumber - DateOnly.FromDateTime(lastRace.Value).DayNumber)
            : null;

        var scores = (results.CalculatedScores ?? Enumerable.Empty<FlatSeriesScore>())
            .ToDictionary(s => s.CompetitorId);
        Standings = (results.Competitors ?? Enumerable.Empty<FlatCompetitor>())
            .Where(c => scores.TryGetValue(c.Id, out var s) && s.Rank.HasValue)
            .Select(c => new Standing(c, scores[c.Id]))
            .OrderBy(s => s.Score.Rank)
            .ToList();
    }

    public FlatResults Results { get; }

    // Boats with a place in at least one sailed race, so entries that never came out don't
    // make the fleet look bigger.
    public int BoatsThatSailed
    {
        get
        {
            if (_boatsThatSailed == null)
            {
                var raceIds = SailedRaces.Select(r => r.Id).ToHashSet();
                _boatsThatSailed = Standings.Count(s =>
                    s.Score.Scores?.Any(r => raceIds.Contains(r.RaceId) && r.Place.HasValue) ?? false);
            }
            return _boatsThatSailed.Value;
        }
    }
    private int? _boatsThatSailed;
    public CompetitorLabeler Labels { get; }
    public ShareStoryKind Kind { get; }

    // Days from the last race to today: the one thing that changes with time, used only to fade
    // stories about recent changes. Null when the races have no dates.
    public int? DaysSinceLastRace { get; }

    // Races, not child series, that were sailed, in the order they were sailed.
    public IReadOnlyList<FlatRace> SailedRaces { get; }

    // Ranked competitors, best first; ties keep the results order.
    public IReadOnlyList<Standing> Standings { get; }

    public int RaceCount => Results.NumberOfSailedRaces;

    public bool LowerScoreWins => Results.LowerScoreWins ?? true;

    public IReadOnlyList<Standing> First => Standings.Where(s => s.Score.Rank == 1).ToList();

    // The one boat ranked first; null when first is shared or nobody is ranked.
    public Standing SoleFirst => First.Count == 1 ? First[0] : null;

    // Where a boat finished in a race; null when it was scored with a code or has no score.
    public static int? FinishPlace(Standing standing, FlatRace race)
    {
        var score = standing.Score.Scores?.FirstOrDefault(r => r.RaceId == race.Id);
        return score == null || !string.IsNullOrEmpty(score.Code) ? null : score.Place;
    }

    // The finishers placed first in a race, without any scored by a code.
    public IReadOnlyList<FlatCompetitor> RaceWinners(FlatRace race) =>
        Standings
            .Where(s => s.Score.Scores?.Any(r => r.RaceId == race.Id
                && r.Place == 1
                && string.IsNullOrEmpty(r.Code)) ?? false)
            .Select(s => s.Competitor)
            .ToList();

    public record Standing(FlatCompetitor Competitor, FlatSeriesScore Score);
}
