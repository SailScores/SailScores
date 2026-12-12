namespace SailScores.Core.Scoring
{
    public class ScoreCodeSummary
    {
        // The code that scored it: the default code (e.g. DNC) when NotInScoringSystem.
        public string Name { get; set; }
        public string Description { get; set; }
        public string Formula { get; set; }

        // True when the series' scoring system (and the systems it inherits from) doesn't
        // define the code, so it was scored with the default code. False for results saved
        // before this was recorded.
        public bool NotInScoringSystem { get; set; }
    }
}
