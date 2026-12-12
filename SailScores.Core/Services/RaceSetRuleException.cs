using System;

namespace SailScores.Core.Services
{
    // A RaceSet change the rules don't allow, with a message for the scorer (shown on the page).
    public class RaceSetRuleException : InvalidOperationException
    {
        public RaceSetRuleException(string message) : base(message)
        {
        }
    }
}
