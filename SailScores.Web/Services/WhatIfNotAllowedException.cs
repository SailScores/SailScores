namespace SailScores.Web.Services;

// "What if" was asked for a heat or team racing series, or to rescore with such a system.
public class WhatIfNotAllowedException : InvalidOperationException
{
    public const string DefaultMessage =
        "Heat and team racing systems can't be used in what-if scoring: their races are organized too differently.";

    public WhatIfNotAllowedException() : base(DefaultMessage)
    {
    }
}
