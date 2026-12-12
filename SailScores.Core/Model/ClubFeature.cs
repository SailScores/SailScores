using System;
using System.Collections.Generic;

namespace SailScores.Core.Model
{
    // A feature being piloted with chosen clubs before every club gets it. A site admin turns it
    // on for a club by adding its Key to Clubs.Features; code checks Club.HasFeature. See
    // docs/Features-ClubFeatureFlags.md.
    //
    // Features are short-lived. Each has a RemoveBy date, by which the feature is given to every
    // club (or dropped) and its entry here and its checks are deleted. ClubFeatureTests fails once
    // the date passes, so a forgotten flag is noticed.
    //
    // Formats that come from a scoring system (HMS, SHRS, team racing) don't need one: limit the
    // shared scoring system to the pilot clubs instead (Site Admin > Shared Scoring Systems).
    public sealed record ClubFeature(string Key, string Description, DateOnly RemoveBy)
    {
        // Every feature being piloted. To add one: an entry here with a key (letters only), a
        // short description and a remove-by date, then gate the feature's entry points (menus,
        // buttons, controller actions) with Club.HasFeature. Leave data and scoring ungated.
        public static readonly IReadOnlyList<ClubFeature> All = [];
    }
}
