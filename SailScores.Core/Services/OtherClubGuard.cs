using Microsoft.EntityFrameworkCore;
using SailScores.Database;
using System;
using System.Threading.Tasks;

namespace SailScores.Core.Services;

// Callers check that the user may edit the club in the request. A save uses these to refuse a
// record, or a link to one, that belongs to another club.
internal static class OtherClubGuard
{
    public static void EnsureSameClub(Guid? recordClubId, Guid? clubId, string what)
    {
        if (recordClubId != clubId)
        {
            throw new UnauthorizedAccessException($"The {what} isn't the club's.");
        }
    }

    // A club uses its own scoring systems and the shared ones, which have no club.
    public static async Task EnsureScoringSystemUsableAsync(
        this ISailScoresContext dbContext, Guid? scoringSystemId, Guid clubId)
    {
        if (scoringSystemId.HasValue && await dbContext.ScoringSystems
            .AnyAsync(s => s.Id == scoringSystemId && s.ClubId != null && s.ClubId != clubId)
            .ConfigureAwait(false))
        {
            throw new UnauthorizedAccessException("The scoring system isn't the club's.");
        }
    }

    public static async Task EnsureHandicapSystemUsableAsync(
        this ISailScoresContext dbContext, Guid? handicapSystemId, Guid clubId)
    {
        if (handicapSystemId.HasValue && await dbContext.HandicapSystems
            .AnyAsync(h => h.Id == handicapSystemId && h.ClubId != null && h.ClubId != clubId)
            .ConfigureAwait(false))
        {
            throw new UnauthorizedAccessException("The handicap system isn't the club's.");
        }
    }

    public static async Task EnsureRegattaInClubAsync(
        this ISailScoresContext dbContext, Guid? regattaId, Guid clubId)
    {
        if (regattaId.HasValue && await dbContext.Regattas
            .AnyAsync(r => r.Id == regattaId && r.ClubId != clubId)
            .ConfigureAwait(false))
        {
            throw new UnauthorizedAccessException("The regatta isn't the club's.");
        }
    }
}
