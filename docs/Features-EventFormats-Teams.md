# Team racing, boat rotation and divisions: design sketch

Status: a sketch for discussion (2026-11-26). Nothing here is built. It extends the shared model in
[Features-EventFormats.md](Features-EventFormats.md) to team racing, boat rotation and divisions.
The work is on the `TeamRacing` branch, off `HeatManagementSystem`, so HMS can ship without it.

## Decisions so far (2026-11-26)

- **Order.** Team racing matches come before team totals (college A/B divisions).
- **Competitors.** A competitor is a boat's crew. It may be a pair listed by name (three or more
  names when the crew changes), or a slot such as "Babson A" and "Babson B".
- **Finishes.** A finish belongs to a crew, and through it to a team. Saved team results keep both
  each finisher's team and the boat it sailed.
- **Teams** belong to one event. They aren't kept from one event to the next.
- **Knockouts** get their own entity (tentative).
- **Rotations** are stored and drive result entry. A boat number typed on a race saves the crew
  sailing that boat in that race, so "12" in race 1 and "12" in race 5 can be different
  competitors. SailScores also suggests rotations to organizers.
- **Rotations are worked out flight by flight**, not as a table for the whole event. Who comes isn't
  known ahead (a club racing weekly), and boats break down, so each flight's boats come from the
  crews there that day and the earlier flights.
- **Boats** are listed per event, by name or number, and not kept by the club, because boats break
  down and get swapped.
- **Flights** are stored (`Races.Flight`). How a flight differs from a RaceSet is defined in
  [Features-EventFormats.md](Features-EventFormats.md#racesets-and-flights): a flight never
  changes scores, and boats change between flights.
- **Branch.** None of this goes in the HMS branch.

## Decisions for phase 2 (2026-11-27)

- **Teams are set up on the regatta**, on a Team Racing page reached from the regatta page. Each team's
  crews are chosen from the regatta's competitors.
- **A crew is on one team in a regatta.** A finish counts for a team through the crew's
  membership, so a crew on two teams would be ambiguous. A sub who sails for two teams is entered
  as two competitors.
- **A stage is an ordinary series** using the Appendix D system, named by the series name
  ("Round robin 1", "Finals"). A regatta has no series until its first race, so the first stage
  can be named beforehand on the Team Racing page or Suggest a round robin: a series of the regatta's
  fleet with the regatta's scoring system (`TeamService.CreateFirstStageAsync`). The first race
  then goes into it, since a race joins its fleet's existing regatta series. There's no round-robin setting or label: the races say what they
  are. A race with two sides is a match; races in a pairing (phase 5) are a knockout; a race with
  no sides doesn't count and is flagged.
- **The flight is on the team race form only**, defaulting to the previous race's flight. The
  ordinary race form stays as it is. To revisit.
- **The race form** asks for the port and starboard teams first. The quick-add buttons then show
  only those teams' crews, by sail number, each with a team badge. A crew from another team can still be typed, with a warning.
- **A match nobody finishes doesn't count** as a match: it has no winner, isn't counted in the
  standings, and is flagged to be resailed or its results corrected.

## Decisions for phase 3 (2026-11-30, for review)

Made while building, without the user; each is in the plan file's review list.

- **The team step runs when the series is scored**, and its results are saved in the series'
  results JSON (`FlatResults.Teams`). Pages read the saved results. Saving a race's sides scores
  its series again, so the team step reads the new sides.
- **Standings are the stage in progress.** Replaced by the user's decision below (2026-11-30).
- **The teams' results replace the boats' table** on a team racing series and in the regatta's
  results tab. The boats' totals aren't a team racing result, and each race card lists its boats.
- **A race card is "Race 1.2"**, the second race of flight 1 (or the race's number in the stage
  when it has no flight), following the RRS's "race" for one race between two teams.
- **A boat on neither team** was to keep its place. Replaced by the user's decision below.
- **A stage's teams** are those that sail, or are to sail, one of its races.

## Decisions from the user (2026-11-30)

- **Ranking is on complete round robins.** Teams are ranked on their record in the round robins
  with every race sailed (D4.3(a): race wins, or the percentage won when they've sailed unequal
  numbers). A tie goes to the team that won more races between the tied teams (D4.4(a)(1)), then
  the rest of D4.4. Until a round robin is complete, the standings use every race sailed so far,
  and say so. D4.3(b)'s 80% rule applies once the scorer marks the stage completed (decided
  2026-12-01, below).
- **Two team-against-team grids:** one of the complete round robins (the races ranked on), and one
  of every race sailed, including round robins not yet complete.
- **A race nobody finished isn't a meeting**, so its resail takes its place in the round robin.
- **A boat on neither team doesn't count** in the team race: the team boats behind it move up a
  place and score a point less. It's shown on the card, with no points.
- **Later rounds are new series of the regatta** (a final four, a best of five between the top two,
  a best of three for third), using the regatta's teams. Built as stages:
  - "Add a stage" on the Team Racing page creates a series of the regatta like its first team racing
    series (fleet, scoring system, template), named "<season> <regatta> <stage>".
  - A regatta can now have several series in one fleet. A new race in a team racing regatta with
    several stages chooses its stage on the race form (New Race from a stage's page preselects
    it); an edited race's stage is on the form's Series list, as before. Without a stage, a race
    goes to the fleet's first series sailed, rather than failing.
  - The regatta page's results tab shows each stage with races, the latest first.
  - A best of five is a stage with two teams and 5 "round robins" (one race each); races that
    aren't needed are deleted. Up to 9.
- **Presentation** gets its own pass once the scoring is right.

## Decisions for phase 5 (2026-12-01)

From the user: carry results forward as a setting on a stage, mark a stage completed by hand,
apply the 80% rule, and provide for D3.3(a) deductions. Knockouts (first to N wins), the
petit-final and an overall ranking are skipped for now: each is scored as a new stage with only the
races actually sailed. The rest was decided while building, and is in the plan file's review list.

- **A stage's settings** are a `TeamStages` row (the series, completed, and the stage it carries
  from), on a Settings page reached from the Team Racing page's list of stages.
- **Completed, by hand.** A completed stage is ranked on the round robins with at least 80% of
  their races sailed (D4.3(b)); one with fewer only breaks ties. When none reaches 80%, it's ranked
  on every race sailed, with a note, as a stage in progress is before a round robin is complete.
- **Carrying results forward** names one earlier stage of the regatta, rather than a yes/no flag:
  a regatta can have several earlier stages (gold and silver groups after a first round robin).
  - The earlier stage's sailed races between two of this stage's teams count here, before this
    stage's own races, so they become its first round robins. A race nobody finished isn't carried.
  - The races that stage carried come too, so a final can carry a final four that carried the
    round robin.
  - They're read from the earlier stage's saved results. Scoring a stage scores the stages that
    carry from it again. A stage can't carry from one that carries, however indirectly, from it.
  - The results page lists them under "Carried forward from …", after the stage's own races.
  - A carried race's penalties don't come with it: deductions are per stage.
- **Race wins deducted (D3.3(a))** are `TeamPenalties` rows: a stage, a team, the wins (more than
  0, up to 99; the form steps by halves) and a reason, which names the race as text. The standings
  show the wins after deductions with the deduction beside them, and the notes list each penalty.

## Decisions for presenting results (2026-12-01)

From the user's first look at a 9-team event: order the stages with a number, the final first,
then the petit-final, the semi-finals and the round robins; and make the regatta page friendlier
to a visitor looking for results, with each stage's standings shown and the details collapsible.

- **Each stage has an order on the results page**, `TeamStages.DisplayOrder`, set on its Settings
  page (1 to 99, 1 first). It's copied to the saved results (`FlatTeamResults.DisplayOrder`), so
  the regatta page sorts without another query.
- **Stages without a number** come after those numbered, the one sailed most recently first: by
  the date and flight of its latest sailed race of its own (not races to sail or carried
  forward), then by name. That alone usually gives final, petit-final, semi-finals, round robin.
- **A stage's name** is edited on its Settings page: the stage's part only ("Round robin"); the
  series becomes "{season} {regatta} {name}", as a new stage is named. Names needn't be unique.
  The series keeps its `UrlName`, so links still work (the first stage stays at `…-mc-scows`),
  and the stage is rescored so stages carrying from it show the new name. The Team Racing page and the
  carry-forward list show the short names.
- **Standings** have no alternating row colors.
- **Race cards** list the boats in finishing order with two points columns, port then
  starboard, headed by the teams' short names, with each team's total just below (the winner's
  in bold). The "Boat" label sits on the totals row, just above the boats, with no "Total"
  label. The "Blue won, 9 to 12" line is gone; a tie on points still says who won it without
  first place (D3.4). There's no place column; a code shows before the points ("OCS 14"). The
  points columns are centered, and each short name has a tiny, muted round dot for its side: P
  in pale red before the port team, S in pale green after the starboard team. A boat on neither team spans both columns with "neither team".
  *Changed 2026-12-03:* a race to sail has a small muted "To sail" after the teams in its header,
  and its body is just the two short names with their dots, port on the left and starboard on
  the right.
- **The race form's finishing order in team columns (2026-12-03, the user's call).** With both
  teams chosen, each boat's place badge (or its code, such as DNF) moves into a port or
  starboard column under the teams' short names with their side dots, so each team's places
  read down its column; a boat on neither team's badge spans both, muted (`markTeamColumns` in
  `raceEditor.ts`). The code list is capped at 11rem so a row stays on one line from tablets up;
  on a phone the columns share the name's line.
- **Scheduled races lead the scorer (2026-12-03, the user's call).** A new race whose two teams
  have a race to sail (on either side) says "Race 2.1, Alpha v Bravo, is scheduled. Enter it
  there." with a link to that race's form. A team race's Edit form has **Save & Next** while the
  regatta has other races to sail: it saves and opens the next, by date, flight, then the order
  the stages' race cards list them (`TeamPageService.RacesToSail`, from the stages' saved
  results). A scheduled team race saved with results becomes Raced, as a heat does
  (`RaceService.SaveAsync`); before, it stayed "To sail" until the scorer changed its State.
- **Swap sides on the race form (2026-12-02, the user's call).** A small ⇄ link button between
  Port and Starboard swaps the two teams on the form (`swapTeamSides` in `raceEditor.ts`); it
  turns to ⇅ on a phone, where the lists stack. Nothing is saved until Save, which rescores.
- **Race cards flow to the screen's width (2026-12-02).** As many columns as fit cards at least
  22rem wide (`.team-race-cards`, a CSS grid): 1 on a phone, 2 at 800px, 3 at 1280px, 4 at
  1600px, 5 at 2000px. A card is never much over 500px wide. Only pages in the wide layout
  (a series with more than 7 races) get past 3; the regatta page and a short stage keep the
  standard width.
- **Shorter notes under the standings (2026-12-02).** One line says whether the stage is
  completed and what counts ("Completed. Counts round robins at least 80% sailed."), adding the
  percentage ranking only when it applies. The generic "Ties are broken by…" sentence is gone:
  a tie gets its own note when there is one ("Tie for 1st, on races won between them: …").
  Rule numbers moved into each note's hover title. The text is composed at display
  (`TeamResultsViewModel.RankingNote`, `RoundRobinNote`, `TieBreakStep`) from facts the saved
  results already hold (`RankingBasis`, `IsCompleted`, `RankedByPercentage`, `TieBreaks`,
  `RoundRobins`): nothing is worked out at display, and keeping English text out of the saved
  results means rewording it needs no rescoring.
- **One team's races (2026-12-02).** The first races section has a row of buttons at its top,
  "All teams" then each team's short name in standings order, on the stage's page and on the
  regatta page. They're a joined button group with a filter icon on the "Races for" label, the
  style guide's pattern for a choice of one, so they read as a control. The section holding them stays even when the team has none of its races. `?team=HPT` (the short name, or
  the name, or the id, any case) picks a team: the server renders that team's cards only, opens
  the race sections, counts only its races, and hides a section with none, so a shared link
  works without JavaScript. After that, `Scripts/teamRaceFilterPage.ts` changes the team
  without reloading and writes `?team=` into the address (`history.pushState`), so Back and
  Forward step through the choices and the address can be copied. The buttons are links, so a
  ctrl-click opens one in a new tab. On the regatta page each stage filters on its own, by
  JavaScript only: the address doesn't change and its `?team=` is ignored, but each button links
  to its stage's page for the team, which is where it goes without JavaScript or with a
  ctrl-click. If two teams share a short name, the first in standings order wins the link.
- **One grid when they match.** The counted grid shows beside the all-races grid only when they
  differ (a round robin in progress). The grid's corner says "Wins ↓ against →" and each cell
  says "X won 2 of 3 races against Y" on hover, in place of a sentence above each grid.
- **The regatta page's Competitors tab** groups the fleet's boats by team (in team order, with
  short names), then "On no team". With no teams set up, it's the usual list. The Chart tab is
  hidden for a fleet whose series are team racing stages.
- **The regatta page** heads each stage with its name less the season and regatta ("Final", not
  "2026 Fall Team Race Final"), then its standings and notes. The team-against-team grids and
  the race cards are in collapsible sections (`<details>`), closed there and open on the stage's
  own page. Races carried forward are a section of their own.

## The data model, as built (2026-12-01)

The team racing tables (Teams, TeamMembers, RaceTeams, TeamStages, TeamPenalties) and the
existing tables they hang off. A stage is a series of the regatta; its results, team step
included, are saved as JSON in `HistoricalResults.Results` (`FlatResults.Teams`).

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
  TeamId). The app keeps a boat on one team per regatta.
- **Restrict, cleaned up by the app** (SQL Server allows one cascade path from Clubs):
  `RaceTeams.TeamId`, `TeamMembers.CompetitorId`, `TeamPenalties.TeamId`. Deleting a team,
  regatta or series, or resetting a club, removes those rows first.
- **`CarryForwardFromSeriesId`** isn't a foreign key: deleting the series it names clears it.
- **Not stored:** a stage's teams (those in its races), round robins (numbered from the order of
  races), and the standings, which are recomputed into `HistoricalResults` whenever the stage is
  scored.

## Decisions for phase 4 (2026-11-30, for review)

- **The schedule page is reached from the Team Racing page** ("Suggest a round robin"), shown once
  there are two teams. It suggests; it doesn't keep a schedule. "Create these races" adds them as
  scheduled races in the chosen stage, with their sides and flights, on one date.
- **Pairings** come from the circle method. **Sides** are shared evenly: with an odd number of
  teams each team has port in exactly half its races, and with an even number, within one. A
  second round robin repeats the first with the sides flipped; a third repeats the first.
- **Flights.** "Races at once" defaults to half the teams, so every team sails in every flight,
  as many at once as possible. A team never sails twice in a flight. A team that sailed in the
  flight before is left out when another race of the round robin can fill its place. A round
  robin is finished before the next starts.
- **The suggestion ignores races already in the stage.** It warns how many there are. Suggesting
  only the pairings still to sail is left for later. *Changed 2026-12-02: it carries on from
  them; see below.*
- **Carrying on from earlier round robins (2026-12-02, the user's call).** A round robin
  suggested on its own after others (day two of an event, say) carries on from them. It reads
  the stage's races from its saved results: its own, scheduled or sailed, and those it carries
  forward, leaving out a race nobody finished (its resail stands in). The complete round robins
  among the chosen teams are the fewest races between any two of them, and the new ones are
  numbered after those. Each pair takes the side it has had less often against the other; when
  they're even, the first round robin's sides, flipped in even-numbered ones. So day two's
  round robin is day one's flipped, a third matches a third suggested all at once, and sides
  entered by hand are balanced too. The page says how many round robins it found. Pairings
  still to sail in a part-sailed round robin aren't left out: the old warning still shows when
  the stage has races but no complete round robin.

## Decisions for building team racing (2026-11-26)

Building starts on `TeamRacingImplement`, off `TeamRacing`.

- **Pilot.** The pilot is past events entered from their results and shown in regatta format, such
  as the 2023 MC Team Racing Regatta.
- **Schedules are suggestions.** SailScores suggests round-robin matches, with as many sailed at
  once as possible and fair spacing for each team. Like HMS division, a suggestion can be ignored,
  and any match can be entered. A double round robin flips port and starboard in the second round
  robin.
- **Rotation comes later.** It's a separate feature for any format (fleets or team racing), built
  after the core of team racing.
- **Stages are series.** Each stage is a new series of the regatta, and a later stage can include
  different teams (a final of the top two).
- **Event-level options**, still to define, say whether stages' standings combine and how the
  overall ranking is built.
- **Team setup is core.** Each race says which two teams sail it, and the race form's competitors
  are the union of those teams' boats.
- **A team can have more boats than sail.** A 3v3 team may have four (or more) boats, and any of
  them can finish. That's how a crew change is handled.
- **Before release:** the team-against-team grid, each race's result, and round-robin rankings
  both when the round robin is complete and while it's in progress.
- **Entering a race:** choose the two teams (port and starboard), then enter the six sail numbers
  (eight for 4v4).

## The rules: RRS Appendix D (2025-2028, corrected to 20 April 2026)

From World Sailing's "2025-2028 RRS with Changes and Corrections" (April 2026).

**D3, scoring a race:**
- **D3.1(a)** A boat that finishes and doesn't retire scores her finishing place. All other boats
  score the number of boats entitled to race (6 in a 3v3).
- **D3.1(b)** OCS without returning or promptly retiring: 10 points are added.
- **D3.1(c)** Finished but didn't sail the course: 6 points are added, unless (b) applies.
- **D3.1(d)** Failing to take an umpire's penalty at or near the finish is scored as retired.
- **D3.1(e)** When a boat is scored as retired after finishing, the boats behind her move up a
  place.
- **D3.2** When all of one team's boats have finished, retired or failed to start, the other
  team's boats still racing score the points they would have had by finishing.
- **D3.3** A protest committee can:
  - deduct half or more race wins from a team, for rule 1, rule 2, rule 14 with damage or injury,
    or a breach when not racing; deducted wins aren't given to another team;
  - add 6 points for another breach not penalized on the water;
  - increase a boat's score when her team gained an advantage despite a penalty.
- **D3.4** The team with the lower total wins. If the totals are equal, the team without first
  place wins.

**D4, scoring an event:**
- **D4.1 Terminology.**
  - An event is one or more stages.
  - A round-robin stage divides teams into groups, and each group sails one or more round robins.
  - A round robin is each team sailing one race against each other team in its group.
  - A knockout stage is rounds in which each team sails one match, and a match is one or more
    races between two teams.
- **D4.2** The notice of race or sailing instructions state the format and stages. The race
  committee may change or end any part of it.
- **D4.3 Round-robin ranking.**
  - Teams are ranked by race wins, or by the percentage of races won when they haven't sailed
    equal numbers of races.
  - A round robin ended with fewer than 80% of its races sailed doesn't count. It's used only to
    break ties between teams in the group that all sailed each other in it.
  - An earlier stage's results carry forward only when the notice of race or sailing instructions
    say so.
- **D4.4 Round-robin ties**, using that stage's results only. When the tied teams have all sailed
  each other at least once in the stage:
  1. the percentage of races won between the tied teams, highest first;
  2. the average points per race between the tied teams, lowest first;
  3. when two teams are still tied, the winner of the last race between them;
  4. the average points per race against common opponents, lowest first;
  5. a sail-off if possible, otherwise a game of chance.

  When they haven't all sailed each other, only steps 4 and 5 apply. A tie that is partly broken
  starts again from the top for the teams still tied.
- **D4.5 Knockouts.**
  - A round is scored once every match in it has at least one race completed. The final and the
    petit-final are separate rounds.
  - A match is won by the first team to the number of race wins the notice of race or sailing
    instructions set. When a match is ended early, the team with more wins takes it, or on equal
    wins the team that won the last race.
  - Winners rank ahead of losers, and losers who don't sail again rank equal.
  - When a round isn't scored, teams are ranked by the previous stage, with teams from different
    groups ranked separately.

## Formats in use

- **Single or double round robin**, often followed by a final:
  - a best-of-three final ("first to win two");
  - or a "final four" round robin of the top teams.
  US Sailing's Race Management Handbook rotations ("5x6" for 5 teams and 6 boats) assume a double
  round robin repeats the first. It suggests reversing the boats in the second so that teams sail
  the boats their opponents had.
- **Gold and silver round robins** after a first round robin, with wins carried forward when the
  sailing instructions say so.
- **Swiss league** for large events: rounds in which every team sails once, with winners meeting
  winners. The 2024 Hinman Trophy used rounds of 12 races, then quarter-final, semi-final, final
  and petit-final knockouts:
  - first to two wins, and first to three in the final;
  - 1 v 8, 2 v 7, and so on;
  - teams not in a later stage are ranked by the stage before.
  Its sailing instructions replace D4.4 with their own tie-breaks, such as "sailed more races
  against teams that have a higher place". Sailing instructions also add half-win penalties and
  half a win each for a breakdown not resailed.
- **Win-points** (kSail), for incomplete or repeated round robins. Each pairing shares one point,
  split by its results.

## Results pages in use

- **kSail** (Team Racing Worlds 2026, Stockholm International 2025) puts each stage on its own
  page:
  - standings: rank, team, races sailed, race wins (with fractions after penalties), % wins, and
    sometimes total and average points;
  - a note of the ranking basis ("Teams are ranked on Race Wins, as all teams have completed the
    same number of races");
  - tie-break notes naming the step and the values, such as "Tie for 2nd, broken using D4.4a2:
    USA 2, average points between tied teams 4.50; GBR 5.50";
  - a team-against-team grid of wins/races ("2/2", "1/2");
  - team penalties, each with its race number and reason;
  - an 80% note, with a grid of counted rounds and one of all rounds.
- **The 2023 MC Team Racing Regatta**, described above, adds a card for each match, with each
  side's places.

## Implementation phases

Each phase is committed and paused for review. Hand-test steps go in the plan file.

1. **Data and scoring.**
   - Tables: `Teams` (regatta, name, short name, order), `TeamMembers`, `RaceTeams` (race, team,
     side) and `Races.Flight`.
   - Data integrity: a competitor's deletion or merge, regatta deletion, and club reset or
     restore handle the new rows.
   - A "Team Racing (Appendix D)" calculator: a `TR+` code formula scores each crew per D3.1, a
     boats-per-team setting, and a setup script with the D3 codes.
   - The team step: matches per D3.4, and round-robin standings per D4.3 and D4.4, with tie-break
     notes, complete and in progress.
2. **Team setup and race entry.**
   - A regatta's teams and their boats, chosen from the regatta's competitors, one team each.
   - Stage series: ordinary series of the regatta using the Appendix D system.
   - The race form, for a team racing regatta: port and starboard teams, quick-add buttons for
     those teams' boats, a warning for a boat from another team, and the flight.
3. **Results.** Standings, the team-against-team grid and the match cards on the series and
   regatta pages, saved with the series results.
4. **Round-robin schedule suggestions.** Flights of matches sailed at once, spacing for each team,
   and sides flipped in a second round robin. Saving a suggestion creates scheduled races.
5. **Stage settings** (built 2026-12-01): completed (the 80% rule), carrying results forward,
   and race wins deducted (D3.3(a)).
6. **Later:** pairings (first to N wins), the petit-final, an overall ranking by the last stage
   then earlier ones, a Swiss league, and boat rotation (its own feature). Until then a knockout
   or final is a new stage with only the races needed.

## Earlier plans

- **`team` branch (September 2026): a team regatta plan.** It has:
  - a new `TeamRegatta` entity, with the teams of each team regatta and their members;
  - tiers (round robin or elimination), each with a series;
  - matches between two teams, each holding one or more races;
  - each race's port and starboard teams;
  - a `Club.EnableTeamRacing` flag.
  Rotation was deferred.
- **`feature/team` (July 2024): work in progress.** The entities `Team`, `CompetitorTeam`,
  `RegattaTeam`, `TeamRegatta` and `TeamSeries`.

Since then the shared model has made the regatta the only event entity. This sketch keeps the
September plan's pieces and fits them into that model:

| September plan | This sketch |
|---|---|
| `TeamRegatta` | `Regatta` |
| `SeriesTeam`, one per team regatta | `Team`, one per regatta |
| `CompetitorTeamMembership` | `TeamMember` |
| `TeamRegattaTier` (round robin, elimination) and its series | a series of the regatta, whose scoring system scores matches |
| `TeamMatch` (two teams, one or more races) | in a round robin, one race; in a knockout, a `Pairing` |
| `TeamRace` (race, port team, starboard team) | `RaceTeam` (race, team, side) |
| `Club.EnableTeamRacing` | the club access list on the shared team racing scoring system, as for HMS |

## An example: the 2023 MC Team Racing Regatta

The club's results document is at
<https://www.sailscores.com/LHYC/Document/GetDocument/107d9ed2-42ee-4fc0-f5ae-08dbcdf21c4f>. It
had four teams named by color, of three MC scows each, sailed in the sailors' own boats. There
were 29 races: two round robins of 12 matches, a tie-breaker race, and best-of-three finals.

- **Final standings and rosters.** A column per team in finishing order (1st Place: Black), with
  each crew's sail number and name.
- **A card for each match** ("Match 1.1": flight 1, match 1). The heading gives the port team and
  the starboard team. The middle column lists the sail numbers in finishing order. Each place is
  written in the column of the team the boat sails for, followed by each side's total points and
  the winner.
- **Standings going into the finals.** Wins in round robin 1, wins in round robin 2, and the total,
  with a note when a tie stands: "Red & Green tied on head to head as well: 2 vs 2".
- **A tie-breaker race** between the two tied teams.
- **Best-of-three finals** for first and third places ("Champ Race 1-3", "Third Place Race 1-3").
  The teams change sides each race, and a race that isn't needed shows "N/A".

## The formats

| Format | A results row is | One `Race` is | Set before each race | Team result |
|---|---|---|---|---|
| Team racing (RRS Appendix D) | a team | one match between two teams | the two teams and their sides, and the boats when they rotate | the match won or lost, then wins in the stage |
| HMS 2022, SHRS | a boat | a heat | the heat, from the race before (built) | none |
| Split fleet qualifying | a boat | one group's race (yellow, blue) | the group, from a table or the standings | none |
| Club boat rotation | a crew | an ordinary race | the boat each crew sails | none |
| College and high school fleet racing | a school, and its "Babson A" and "Babson B" | one division's race (A or B) | each school's boat, from a rotation | the school's A and B points added |

SHRS is expected to be close to HMS. Its rules haven't been checked yet.

## Team racing

- **The event** is a regatta. Its teams are `Teams` (name, short name, seed). Each team's crews are
  competitors that are members of the team for this event (`TeamMember`).
- **Stages.** Each round robin is a series of the regatta. The series' scoring system registers a
  race structure of `Matches`, with its own labels.
- **A match** is one `Race` between two teams. A `RaceTeam` row for each side (race, team, side:
  port or starboard) is the schedule. The match's label ("Match 1.1") comes from its flight and its
  order in the flight.
- **Scoring a match:**
  - Each crew's finish is its score, as in any race. Its team comes from its membership.
  - Each side's places are added, and the lower total wins.
  - A tie goes against the team with the first place.
  - A race no boat finished isn't a match: it doesn't count (decided 2026-11-27).
  - Check both rules, and how codes score, against the current Appendix D.
- **Ranking a round robin:**
  - Teams are ranked by wins, or by win percentage when teams sail different numbers of matches.
  - Ties are broken by the sailing instructions, such as head to head and then points.
  - A tie that stands is noted, and may be sailed off.
- **Knockouts and tie-breakers.** A `Pairing` (series, name, two teams, wins needed, order) groups
  the races between two teams: "Champ" needing 2 wins, or a tie-breaker needing 1. Each race of a
  pairing is a match with its own sides. Races that aren't needed aren't created.
- **Saved results.** Series results are saved as JSON (`HistoricalResults`), and team racing saves
  the team results the same way:
  - the stage standings;
  - each match card: its sides, and its finishers in order with their places, teams and the boats
    they sailed;
  - each pairing's wins.
  Pages read the saved results, as series pages do today. The usual pipeline still scores each crew
  race by race, and a team step after it decides the matches and ranks the teams.

## Boat rotation

This applies to team racing in supplied boats, to college racing, and to club rotation.

- **The event's boats.** An `EventBoats` list holds each boat's name or number, an optional set
  (such as "Blue"), and whether it's in use.
  - It belongs to the event, not the club.
  - A boat that breaks down is marked not in use and stays on past races.
  - When a boat is swapped, the scorer adds the replacement and changes the rotation from that race
    on.
- **The rotation** is the race entries: `RaceEntries` (race, competitor, boat). A crew has one boat
  per race, and a boat has one crew per race.
- **Entering results.** The race form's boat picker (shared with Divide the fleet) looks up a typed
  number in the race's rotation first, the way it already matches alternative sail numbers. Then it
  tries the competitors' own numbers.
  - The quick-add buttons read "12 - Babson A".
  - The score saves to the competitor, and the entry keeps the boat.
- **Suggesting a rotation, one flight at a time.** The scorer starts with three inputs:
  - the crews sailing in this flight, chosen the way Divide the fleet chooses boats (typed or
    pasted);
  - the boats in use for this flight;
  - in team racing, the teams and the boat sets.
  SailScores then proposes the boats:
  - each crew gets the boat it has sailed least in the series' earlier flights, so crews get
    different boats from week to week even when different crews come each week;
  - boats that aren't in use are skipped;
  - in team racing, each team gets the set it has had least, with its crews kept in one set.
  The organizer can edit the proposal, and saving it writes the flight's entries.
- **No rotation.** When sailors bring their own boats, as in the example, there's no event boat
  list and no rotation. Sail numbers are the competitors' own.

## The other formats

- **Club boat rotation (a likely pilot).** These are ordinary races, with no RaceSet. The rotation
  is as above. This isn't alternative sail numbers: that feature is a second number for the crew's
  own boat.
- **Split fleet qualifying.**
  - This is like HMS Race 1. Each race is a RaceSet with one start per group (`StartName`
    "Yellow"), each group scored on its own.
  - Entries assign the groups, from the event's table or by re-splitting on the standings.
- **College and high school fleet racing (A and B divisions).**
  - Each race number is a RaceSet with one start per division (`StartName` "A", "B").
  - The competitors are "Babson A" and "Babson B", members of team Babson. The boats rotate as
    above.
  - The results are division standings and team standings (the A and B totals and the overall
    total), usually with no discards.

## The schema, by format

| Table or column | Team racing | HMS | Split fleet | Club rotation | College A/B |
|---|---|---|---|---|---|
| `RaceSets`, `Races.RaceSetId`, `StartName`, `StartRank` | not used | race and heat | race and group | not used | race and division |
| `Scores.RaceSetPlace` | not used | place across the heats | place in the group | not used | place in the division |
| `RaceEntries` (competitor, order, reason) | the rotation, when boats rotate | the heat lists | the group lists | the rotation | the rotation |
| new `RaceEntries.BoatId` (nullable) | the boat sailed | null | null | the boat sailed | the boat sailed |
| new `EventBoats` (event, name or number, set, in use) | supplied boats | | | the boats | the boats |
| new `Teams` (regatta, name, short name, seed) | teams | | | | schools |
| new `TeamMembers` (team, competitor) | each team's crews | | | | "Babson A", "Babson B" |
| new `RaceTeams` (race, team, side) | each match's sides | | | | |
| new `Pairings` and `Races.PairingId` | finals and tie-breakers | | | | |
| new `Races.Flight` (nullable number in the series) | flights of matches | | | flights | flights |

`RaceEntries.Reason` is stored as text, so new values (such as `Assigned`) don't need a migration.

## What this means for HMS

- **HMS needs no changes.** Team racing doesn't use the HMS columns, and the other formats use them
  as they are, so nothing has to be renamed or reshaped.
- **The additions are cheap to add later.** Everything new is a new table or a nullable column. The
  one extra index is a filtered unique index on (`RaceId`, `BoatId`), so a boat has one crew per
  race.
- **The migrations can still be merged.** HMS hasn't shipped, so its three migrations can still
  become one before it does.

## Open questions

1. **Club rotation in ordinary races.** Where is the boat list kept when there's no regatta: on the
   series, or a list for each race day? This is to settle with potential users, and is expected to
   be rare.
   - An example: boats rotate each race day (weekly), so crews get different boats each week.
   - Who comes each week isn't known ahead, which is why rotations are worked out flight by flight.
2. **Flight storage.** A number on each race is enough while a flight has no data of its own. If
   flights need names, or a stored boat-set pattern for the generator, they become a `Flights`
   table.
