using System;

namespace SailScores.Core.Model
{
    public static class SeasonExtensions
    {
        // Clubs often put the year in a series or regatta name, so the season isn't always added.
        public static string PrefixName(this Season season, string name)
        {
            var seasonName = season?.Name;
            return string.IsNullOrWhiteSpace(seasonName)
                || (name ?? string.Empty).Contains(seasonName, StringComparison.OrdinalIgnoreCase)
                ? name
                : $"{seasonName} {name}";
        }
    }
}
