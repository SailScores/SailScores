namespace SailScores.Api.Enumerations
{
    // Why a boat is scheduled in a heat (HMS). See docs/Features-EventFormats.md.
    public enum RaceEntryReason
    {
        // Race 1: placed by seeding (HMS 2.1).
        Seeded = 1,
        // Divided from the race before by a schedule (HMS 3.1, 3.5).
        Divided = 2,
        // A withdrawn boat returned to the lowest heat (HMS 1.3(e)).
        Returned = 3,
        // Withdrawn from those scheduled to sail (HMS 1.3): an entry in the lowest heat, recorded
        // WDN when the heat is entered.
        Withdrawn = 4
    }
}
