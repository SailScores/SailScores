using System;
using SailScores.Api.Enumerations;

namespace SailScores.Core.Scoring
{
    // A scoring system uses a calculator type this build doesn't know. The database can be
    // shared with a newer build, so this is expected and must never fall back to another calculator.
    public class UnsupportedScoringCalculatorException : InvalidOperationException
    {
        public ScoringCalculatorType CalculatorType { get; }

        public UnsupportedScoringCalculatorException(ScoringCalculatorType calculatorType)
            : base($"Scoring calculator type {(int)calculatorType} is not supported by this version of SailScores.")
        {
            CalculatorType = calculatorType;
        }
    }
}
