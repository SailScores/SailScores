namespace SailScores.Core.Scoring;

// How a scoring system's series are run, from its calculator registration. The UI adapts to
// it; see docs/Features-EventFormats.md.
public enum RaceStructure
{
    // Each race is one start, scored on its own.
    SingleStart,

    // Races are grouped in RaceSets of heats, each RaceSet one results column (HMS).
    Heats,

    // Each race is between two teams (team racing, RRS Appendix D). Results rank the teams:
    // see docs/Features-EventFormats-Teams.md.
    Matches
}
