# Team racing, boat rotation and divisions

Team racing under RRS Appendix D is built. This page describes how it works in the code, and
the design for related formats that aren't built yet: knockouts, boat rotation and college A/B
divisions. It extends the shared model in [Features-EventFormats.md](Features-EventFormats.md).

For scorers, the help page is `SailScores.Web/Pages/Help/TeamRacing.cshtml`.

## How team racing fits together

- **The event is a regatta** with one fleet, shown as "Teams". Its competitors are boats' crews:
  a boat belongs to one team in a regatta, so a substitute who sails for two teams is two
  competitors. Where boats swap between teams, each crew is a competitor, not each hull.
- **Teams** (`Teams`, `TeamMembers`) belong to one regatta and aren't kept between events. A
  team's `Order` is its seed. A team can have more boats than sail in a race; any of them can
  finish. The app keeps a crew on one team per regatta, because a finish counts for a team
  through the crew's membership.
- **A stage is an ordinary series of the regatta** using the Appendix D system. A regatta has no
  series until its first race, so the first stage can be named beforehand on the Team Racing page
  (`TeamService.CreateFirstStageAsync`). "Add a stage" creates more, named
  "{season} {regatta} {stage}", with the first stage's fleet, scoring system and template.
  Renaming a stage keeps its `UrlName`, so links still work. A stage's teams are the teams in its
  races. A new race chooses its stage on the race form; without one it goes to the fleet's first
  series.
- **A race between two teams** is one `Race` with a `RaceTeams` row for each side (port and
  starboard). `Races.Flight` is the flight; the card label "Race 3.2" is the second race of
  flight 3, or the race's number in the stage when it has no flight. A race without both sides
  doesn't count, and scorers see a warning listing such races. A scheduled race saved with
  results becomes Raced.
- **Club access.** The shared "Team Racing (Appendix D)" system can be restricted to chosen clubs,
  as for HMS (see [Features-ClubFeatureFlags.md](Features-ClubFeatureFlags.md)). It is created by
  `Sql Utility Scripts/Create Team Racing Appendix D Scoring system.sql`.

## Scoring

Scoring runs in two parts when a stage is scored.

1. **The boats.** The `TeamRacingAppendixD` recipe scores each boat in each race (D3.1) with the
   `TR+` formula: her finishing place, or the number of boats entitled to race, plus the code's
   Formula Value (OCS 10, NSC 6, PEN 6). Boats behind a boat retired after finishing move up. The
   system's boats-per-team setting defaults to 3v3. The boats' series totals that this produces
   aren't a team racing result and aren't shown.
2. **The team step** (`Scoring/TeamRacing`):
   - `TeamRaceScorer` decides each race (D3.4): each side's points are added, and the lower total
     wins; on equal totals, the team without first place wins. A boat on neither team doesn't
     count, and the team boats behind her move up a place. A race nobody finished has no winner
     and doesn't count, so its resail takes its place in the round robin.
   - `RoundRobinRanker` ranks the teams (D4.3, D4.4).
   - `TeamResultsBuilder` puts the results together, with carried-forward races and deducted
     wins. They are saved with the series results (`FlatResults.Teams`, in
     `HistoricalResults.Results`), and pages read the saved results.

**What counts in the standings:**

- While a stage is in progress, only complete round robins count, where every team has sailed
  every other team. Until one is complete, every race sailed counts.
- Once the scorer marks the stage completed (`TeamStages.IsCompleted`), round robins with at
  least 80% of their races sailed count (D4.3(b)). One with fewer is used only to break ties
  between teams that all sailed each other in it. If none reaches 80%, every race sailed counts.
- Round robins aren't stored: they are numbered from the order of the races.

**Ranking.** Teams are ranked by race wins, or by the percentage won when they haven't sailed
equal numbers of races (D4.3(a)). Ties are broken by D4.4, using the stage's results only:

1. the percentage of races won between the tied teams;
2. their average points in those races;
3. between two teams still tied, the winner of the last race between them;
4. average points against common opponents.

When the tied teams haven't all sailed each other, only step 4 applies. A tie that is partly
broken starts again for the teams still tied. A tie that stands is shown with "=": step 5, a
sail-off or a game of chance, is for the race committee.

**Carrying results forward** (D4.3) is a stage setting naming one earlier stage of the regatta
(`TeamStages.CarryForwardFromSeriesId`), set only when the notice of race or sailing
instructions say so.

- The earlier stage's sailed races between two of this stage's teams count here, before this
  stage's own races, so they become its first round robins. A race nobody finished isn't carried.
- Races that the earlier stage carried come too, so a final can carry a final four that carried
  the round robin.
- They're read from the earlier stage's saved results. Scoring a stage scores the stages that
  carry from it again. A stage can't carry from one that carries from it, however indirectly.
- A carried race's penalties don't come with it: deductions belong to their stage.

**Race wins deducted** (D3.3(a)) are `TeamPenalties` rows: a stage, a team, the wins (more than
0, up to 99, in halves) and a reason naming the race. Deducted wins aren't given to another
team.

## Suggesting a round robin

`RoundRobinScheduler` suggests races; it doesn't keep a schedule. "Create these races" adds them
as scheduled races in the chosen stage, with their sides and flights.

- **Pairings** come from the circle method.
- **Sides** are shared evenly: with an odd number of teams each team has port in exactly half its
  races, and with an even number, within one.
- **Flights.** "Races at once" defaults to half the teams, so every team sails in every flight. A
  team never sails twice in a flight, and sails in two flights in a row only when nothing else can
  fill the flight. A round robin is finished before the next starts.
- **Carrying on.** A round robin suggested after others (day two of an event) carries on from the
  stage's races, scheduled or sailed, and those it carries forward. The complete round robins
  among the chosen teams are the fewest races between any two of them, and the new ones are
  numbered after those. Each pair takes the side it has had less often against the other; when
  even, the first round robin's sides, flipped in even-numbered ones.
- **Seeding** can follow an earlier stage's standings, to pick the top teams for a final.

## Results pages

- **Notes under the standings** are composed at display (`TeamResultsViewModel.RankingNote`,
  `RoundRobinNote`, `TieBreakStep`) from facts in the saved results (`RankingBasis`,
  `IsCompleted`, `RankedByPercentage`, `TieBreaks`, `RoundRobins`). Keeping English text out of
  the saved results means rewording needs no rescoring.
- **Team against team.** A grid of each row team's wins out of its races against the column team.
  While a round robin in progress isn't counted, a second grid of every race sailed shows beside
  it.
- **Race cards** list the boats in finishing order with a points column for each side, port then
  starboard, under the teams' short names. A code shows before the points ("OCS 14").
- **One team's races.** "Races for" buttons filter the cards. On a stage's page, `?team=` (short
  name, name or id) is rendered by the server, so a shared link works without JavaScript;
  `Scripts/teamRaceFilterPage.ts` then switches teams without reloading.
- **The regatta page** shows each stage with races, ordered by `TeamStages.DisplayOrder` (1
  first, copied to `FlatTeamResults.DisplayOrder`), then unnumbered stages, the most recently
  sailed first. Grids and race cards are in collapsible sections, open on a stage's own page. The
  Competitors tab groups boats by team; there's no Chart tab.
- **The race form**, once both teams are chosen, limits the quick-add buttons to their boats and
  shows each boat's place in its team's column (`markTeamColumns` in `raceEditor.ts`). ⇄ swaps
  the sides (`swapTeamSides`). A new race whose two teams have a race to sail links to it, and
  **Save & Next** opens the next race to sail (`TeamPageService.RacesToSail`).

## The data model

A stage is a series of the regatta; its results, team step included, are saved as JSON in
`HistoricalResults.Results` (`FlatResults.Teams`).

```mermaid
erDiagram
    Regattas ||--o{ RegattaSeries : "stages"
    RegattaSeries }o--|| Series : "is"
    Regattas ||--o{ RegattaFleet : "fleets"
    RegattaFleet }o--|| Fleets : "is"
    Series }o--o| Fleets : "FleetId"
    Series ||--o{ SeriesRace : "races"
    SeriesRace }o--|| Races : "is"
    Races }o--|| Fleets : "FleetId"
    Races ||--o{ Scores : "finishes"
    Scores }o--|| Competitors : "boat"
    Series ||--o{ HistoricalResults : "saved results"

    Regattas ||--o{ Teams : "cascade"
    Teams ||--o{ TeamMembers : "cascade"
    TeamMembers }o--|| Competitors : "restrict"
    Races ||--o{ RaceTeams : "cascade, 0 or 2"
    RaceTeams }o--|| Teams : "restrict"
    Series ||--o| TeamStages : "cascade"
    TeamStages }o..o| Series : "carries from (not a FK)"
    Series ||--o{ TeamPenalties : "cascade"
    TeamPenalties }o--|| Teams : "restrict"

    Teams {
        guid Id PK
        guid ClubId "not a FK"
        guid RegattaId FK
        string Name "100"
        string ShortName "20, nullable"
        int Order "seed or draw"
    }
    TeamMembers {
        guid Id PK
        guid TeamId FK
        guid CompetitorId FK
    }
    RaceTeams {
        guid Id PK
        guid RaceId FK
        guid TeamId FK
        string Side "Port or Starboard"
    }
    TeamStages {
        guid SeriesId PK, FK
        bool IsCompleted "80% rule, D4.3(b)"
        guid CarryForwardFromSeriesId "nullable, D4.3"
        int DisplayOrder "nullable, 1 first"
    }
    TeamPenalties {
        guid Id PK
        guid SeriesId FK
        guid TeamId FK
        decimal WinsDeducted "6,2; D3.3(a)"
        string Reason "200, nullable"
    }
    Races {
        guid Id PK
        guid FleetId FK
        int Flight "nullable"
        int Order
        string State
    }
    Series {
        guid Id PK
        string Name "season regatta stage"
        string UrlName "kept on rename"
        guid FleetId FK
        guid ScoringSystemId FK
    }
    HistoricalResults {
        guid Id PK
        guid SeriesId FK
        bool IsCurrent
        string Results "JSON, FlatResults"
    }
```

- **Unique:** `TeamMembers` (TeamId, CompetitorId); `RaceTeams` (RaceId, Side) and (RaceId,
  TeamId).
- **Restrict, cleaned up by the app** (SQL Server allows one cascade path from Clubs):
  `RaceTeams.TeamId`, `TeamMembers.CompetitorId`, `TeamPenalties.TeamId`. Deleting a team,
  regatta or series, or resetting a club, removes those rows first.
- **`CarryForwardFromSeriesId`** isn't a foreign key: deleting the series it names clears it.
- **Not stored:** a stage's teams, round robins, and the standings, which are recomputed into
  `HistoricalResults` whenever the stage is scored.

## The rules: RRS Appendix D

From World Sailing's "2025-2028 RRS with Changes and Corrections" (April 2026).

| Rule | What it says | What SailScores does |
|---|---|---|
| D3.1(a) | A boat that finishes scores her place; others score the number of boats entitled to race. | `TR+` formula. |
| D3.1(b), (c) | OCS without returning: +10. Finished without sailing the course: +6. | Formula Values on the OCS and NSC codes. |
| D3.1(d) | Failing to take an umpire's penalty near the finish is scored as retired. | Entered as a code by the scorer. |
| D3.1(e) | When a boat is scored as retired after finishing, boats behind move up. | `TR+` formula. |
| D3.2 | When one team has all finished, retired or not started, the other team's boats still racing score the points they'd have had by finishing. | Not automated: the scorer enters those places. |
| D3.3(a) | A protest committee can deduct half or more race wins from a team; they aren't given to another team. | Stage setting, `TeamPenalties`. |
| D3.3(b) | A protest committee can add 6 points to a boat. | PEN code, +6. |
| D3.4 | The lower total wins; on equal totals, the team without first place wins. | `TeamRaceScorer`. |
| D4.3(a) | Rank by race wins, or the percentage won when teams sailed different numbers of races. | `RoundRobinRanker`. |
| D4.3(b) | A round robin ended with under 80% of its races sailed doesn't count, except to break ties. | When the stage is marked completed. |
| D4.3 | Earlier stages carry forward only when the notice of race or SIs say so. | Stage setting. |
| D4.4 | Round-robin tie-breaks, using that stage's results only. | `RoundRobinRanker`, steps 1–4; step 5 shown as "=". |
| D4.5 | Knockout stages: matches of one or more races, first to N wins. | Not built (below). |

## Formats in use

- **Single or double round robin**, often followed by a best-of-three final or a "final four"
  round robin of the top teams. US Sailing's Race Management Handbook rotations ("5x6" for 5
  teams and 6 boats) assume a double round robin repeats the first, with the boats reversed so
  teams sail the boats their opponents had.
- **Gold and silver round robins** after a first round robin, with wins carried forward when the
  sailing instructions say so.
- **Swiss league** for large events: rounds in which every team sails once, winners meeting
  winners, then knockouts (quarter-finals to a final and petit-final, first to two wins). Teams
  not in a later stage are ranked by the stage before. Such events' sailing instructions often
  replace D4.4 with their own tie-breaks, and add half-win penalties and half a win each for a
  breakdown not resailed.
- **Win-points**, for incomplete or repeated round robins: each pairing shares one point, split
  by its results.

## Not built yet

Until knockouts are built, each knockout round or final is its own stage with only the races
needed, and each stage has its own standings.

### Knockouts and an overall ranking

- **Pairings.** A `Pairing` (series, name, two teams, wins needed, order) would group the races
  between two teams: a final needing 2 wins, or a tie-breaker needing 1. Each race of a pairing
  is a race with its own sides, and races that aren't needed aren't created (D4.5).
- **An overall ranking** across stages: by the last stage, then earlier ones. Event-level
  options would say whether stages' standings combine.
- **Swiss league** rounds.

### Boat rotation

This applies to team racing in supplied boats, to college racing, and to club rotation.

- **The event's boats.** An `EventBoats` list would hold each boat's name or number, an optional
  set (such as "Blue"), and whether it's in use. It belongs to the event, not the club, because
  boats break down and get swapped. A boat that breaks down is marked not in use and stays on
  past races.
- **The rotation** is the race entries: `RaceEntries` (race, competitor, boat). A crew has one
  boat per race, and a boat has one crew per race (a filtered unique index on `RaceId`,
  `BoatId`).
- **Entering results.** The race form's boat picker looks up a typed number in the race's
  rotation first, the way it already matches alternative sail numbers, then the competitors' own
  numbers. The quick-add buttons read "12 - Babson A". The score saves to the competitor, and the
  entry keeps the boat.
- **Suggesting a rotation, one flight at a time**, because who comes isn't known ahead (a club
  racing weekly) and boats break down. From the crews sailing in the flight, the boats in use and,
  in team racing, the teams and boat sets, SailScores would propose boats: each crew gets the boat
  it has sailed least in earlier flights, and in team racing each team gets the set it has had
  least, with its crews kept in one set. The organizer can edit the proposal; saving writes the
  flight's entries.
- **No rotation** when sailors bring their own boats: no event boat list, and sail numbers are the
  competitors' own.

### Other formats

- **Club boat rotation.** Ordinary races with no RaceSet, and the rotation above. This isn't
  alternative sail numbers: that feature is a second number for the crew's own boat.
- **Split fleet qualifying.** Like HMS Race 1: each race is a RaceSet with one start per group
  (`StartName` "Yellow"), each group scored on its own. Entries assign the groups, from the
  event's table or by re-splitting on the standings.
- **College and high school fleet racing (A and B divisions).** Each race number is a RaceSet
  with one start per division (`StartName` "A", "B"). The competitors are "Babson A" and
  "Babson B", members of team Babson, and the boats rotate. Results are division standings and
  team standings (the A and B totals and the overall total), usually with no discards.

| Format | A results row is | One `Race` is | Set before each race | Team result |
|---|---|---|---|---|
| Team racing (built) | a team | one race between two teams | the two teams and their sides, and the boats when they rotate | races won, then the stage standings |
| HMS 2022, SHRS (built) | a boat | a heat | the heat, from the race before | none |
| Split fleet qualifying | a boat | one group's race | the group, from a table or the standings | none |
| Club boat rotation | a crew | an ordinary race | the boat each crew sails | none |
| College A/B divisions | a school, and its A and B crews | one division's race | each school's boat, from a rotation | the A and B points added |

### The schema, by format

| Table or column | Team racing | HMS | Split fleet | Club rotation | College A/B |
|---|---|---|---|---|---|
| `RaceSets`, `Races.RaceSetId`, `StartName`, `StartRank` | not used | race and heat | race and group | not used | race and division |
| `Scores.RaceSetPlace` | not used | place across the heats | place in the group | not used | place in the division |
| `RaceEntries` (competitor, order, reason) | the rotation, when boats rotate | the heat lists | the group lists | the rotation | the rotation |
| new `RaceEntries.BoatId` (nullable) | the boat sailed | null | null | the boat sailed | the boat sailed |
| new `EventBoats` (event, name or number, set, in use) | supplied boats | | | the boats | the boats |
| `Teams` (built) | teams | | | | schools |
| `TeamMembers` (built) | each team's crews | | | | "Babson A", "Babson B" |
| `RaceTeams` (built) | each race's sides | | | | |
| new `Pairings` and `Races.PairingId` | finals and tie-breakers | | | | |
| `Races.Flight` (built) | flights | | | flights | flights |

`RaceEntries.Reason` is stored as text, so new values (such as `Assigned`) don't need a
migration. Everything still to add is a new table or a nullable column.

### Open questions

1. **Club rotation in ordinary races.** Where is the boat list kept when there's no regatta: on
   the series, or a list for each race day? To settle with potential users; expected to be rare.
2. **Flight storage.** A number on each race is enough while a flight has no data of its own. If
   flights need names, or a stored boat-set pattern for rotation, they become a `Flights` table.
