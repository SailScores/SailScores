using System;

namespace SailScores.Core.Services
{
    // A team racing change the rules refuse, with a message for the scorer.
    public class TeamRuleException : InvalidOperationException
    {
        public TeamRuleException(string message) : base(message)
        {
        }
    }
}
