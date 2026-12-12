using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using SailScores.Core.Model;

namespace SailScores.Core.Services
{
    public interface IScoringService
    {
        Task<IEnumerable<ScoreCode>> GetScoreCodesAsync(Guid clubId);
        Task<IList<ScoringSystem>> GetScoringSystemsAsync(Guid clubId, bool includeBaseSystems);
        Task<ScoringSystem> GetScoringSystemAsync(Guid scoringSystemId);
        Task<ScoringSystem> GetScoringSystemFromCacheAsync(Series series);
        Task<IDictionary<Guid, ScoringSystem>> GetScoringSystemsFromCacheAsync(IList<Series> seriesList);
        Task<ScoreCode> GetScoreCodeAsync(Guid id);
        Task SaveScoreCodeAsync(ScoreCode scoreCode);
        Task DeleteScoreCodeAsync(Guid id);
        Task SaveScoringSystemAsync(ScoringSystem scoringSystem);
        Task<bool> IsScoringSystemInUseAsync(Guid scoringSystemId);
        Task DeleteScoringSystemAsync(Guid systemId);
        Task<ScoringSystem> GetSiteDefaultSystemAsync();
        Task<IEnumerable<DeletableInfo>> GetDeletableInfo(Guid clubId);
        Task<ScoringSystem> GetScoringSystemAsync(Guid scoringSystemId, bool skipCache);
        Task<Guid?> GetClubDefaultScoringSystemId(Guid clubId);
        // The system for a series with no system of its own and no regatta system: the season's
        // default, else the club's (as GetScoringSystemsFromCacheAsync resolves it). Null for none.
        Task<Guid?> GetDefaultScoringSystemIdAsync(Guid clubId, Guid? seasonId);
        Task<ScoringSystem> GetBaseRegattaSystemAsync();

        // Shared (ClubId == null) systems and which clubs may use them as parents.
        Task<IList<SharedScoringSystemAccess>> GetSharedScoringSystemAccessAsync();
        Task SaveSharedScoringSystemAccessAsync(Guid scoringSystemId, bool restrictToClubs, IEnumerable<Guid> clubIds);
        
        /// <summary>
        /// Creates default scoring systems for a club based on site defaults.
        /// Returns a list of created systems where the first is the series default and second (if present) is for regattas.
        /// </summary>
        Task<IList<ScoringSystem>> CreateDefaultScoringSystemsAsync(Guid clubId, string clubInitials);

        Task<ScoreCodeGroup> GetScoreCodeGroupAsync(Guid id);
        Task SaveScoreCodeGroupAsync(ScoreCodeGroup group);
        Task DeleteScoreCodeGroupAsync(Guid id);
    }
}
