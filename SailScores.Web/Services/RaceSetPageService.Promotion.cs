using SailScores.Core.FlatModel;
using SailScores.Core.Model;
using SailScores.Core.Scoring;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Web.Services;

// The boats moving up from a heat run on (HmsPromotion), for the scorer's pages and the fleet
// board.
public partial class RaceSetPageService
{
    // One per request. The event's saved results, for the tie-break, are read only when the
    // promote count splits a dead heat, so the fleet board's refreshes rarely need them.
    private sealed class Promotions
    {
        private readonly Core.Services.ISeriesService _seriesService;
        private readonly Series _series;
        private readonly IList<RaceSet> _raceSets;
        private readonly ScoringSystem _system;
        private FlatResults _results;
        private bool _loaded;

        public Promotions(Core.Services.ISeriesService seriesService, Series series,
            IList<RaceSet> raceSets, ScoringSystem system)
        {
            _seriesService = seriesService;
            _series = series;
            _raceSets = raceSets ?? [];
            _system = system;
        }

        public bool IsTieCode(string code) => ScoreCodeDefinitions.IsTie(_system, code);

        public async Task<PromotionResult> ForAsync(int raceSetNumber, Race heat, int promoteCount)
        {
            var scores = heat?.Scores ?? [];
            if (promoteCount < 1 || scores.Count == 0)
            {
                return PromotionResult.None;
            }
            var tieBreak = HmsPromotion.SplitsADeadHeat(scores, promoteCount, IsTieCode)
                ? await TieBreakAsync(raceSetNumber)
                : null;
            return HmsPromotion.MovingUp(scores, promoteCount, IsTieCode, tieBreak);
        }

        // HMS 1.5(a) from the races before this one.
        public async Task<Comparison<Guid>> TieBreakAsync(int raceSetNumber) =>
            HmsDivision.EventTieBreak(await RecordsAsync(raceSetNumber));

        // Each boat's races before this one, for the tie-break.
        public async Task<Dictionary<Guid, IReadOnlyList<(int? Place, decimal? Points)>>> RecordsAsync(
            int raceSetNumber)
        {
            if (!_loaded)
            {
                _results = await _seriesService.GetHistoricalResults(_series);
                _loaded = true;
            }
            return HmsPromotion.Records(_results, _raceSets, raceSetNumber);
        }
    }

    // Each heat's promotion, by heat id, for the RaceSets' heats run on (not the top heat).
    private static async Task<Dictionary<Guid, PromotionResult>> PromotionsByHeatAsync(
        Promotions promotions, IEnumerable<RaceSet> raceSets, int? systemPromoteCount)
    {
        var byHeat = new Dictionary<Guid, PromotionResult>();
        foreach (var raceSet in raceSets ?? [])
        {
            var heatScoring = raceSet.Settings?.HeatScoring ?? RaceSetSettings.DefaultHeatScoring(raceSet.Number);
            if (heatScoring != HeatScoring.RunOn)
            {
                continue;
            }
            int promoteCount = raceSet.Settings?.PromoteCount ?? systemPromoteCount ?? 0;
            foreach (var heat in raceSet.Races.OrderBy(r => r.StartRank).Skip(1))
            {
                byHeat[heat.Id] = await promotions.ForAsync(raceSet.Number, heat, promoteCount);
            }
        }
        return byHeat;
    }
}
