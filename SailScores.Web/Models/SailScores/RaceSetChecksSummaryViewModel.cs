using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Web.Models.SailScores;

// Verify's findings for a heats series (HMS, SHRS), shown to scorekeepers on its results page.
public class RaceSetChecksSummaryViewModel
{
    public Guid SeriesId { get; set; }
    // The races with findings, in order.
    public IList<RaceSetChecksItem> Races { get; set; } = [];

    public bool HasProblems => Races.Any(r => r.Checks.Any(c => c.IsProblem));
}

public class RaceSetChecksItem
{
    public int Number { get; set; }
    public string Title { get; set; }
    public IList<RaceSetCheckViewModel> Checks { get; set; } = [];
}
