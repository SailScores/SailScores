# Event formats: heats, split fleets and team racing

Most SailScores series are a set of races, each a single start of one fleet. Some events need
more structure: the fleet is split across several starts that together make one result. This
page describes the shared model for those formats, so that each new one uses the same data,
words and screens.

| Format | Status | Scoring page |
|---|---|---|
| MYA Heat Management System (HMS 2022) | built | [ScoringSystems/Hms2022.md](ScoringSystems/Hms2022.md) |
| Simple Heat Racing System (SHRS 2026) | built | [ScoringSystems/Shrs2026.md](ScoringSystems/Shrs2026.md) |
| Team racing (RRS Appendix D) | built | [Features-EventFormats-Teams.md](Features-EventFormats-Teams.md) |
| Split fleet with rotation (A/B groups) | future | |
| Club boat rotation, college A/B divisions | design sketch | [Features-EventFormats-Teams.md](Features-EventFormats-Teams.md#not-built-yet) |

## Terminology

The code uses neutral names. Each format's scoring system registration supplies the words
users see, so HMS screens say "Race 3, Heat B" and a standard series keeps today's wording.

| Level | Code | HMS (MYA) | Split fleet with rotation | Team racing | Standard series |
|---|---|---|---|---|---|
| Event | `Regatta` | event | regatta | event | regatta |
| Stage: races scored together | `Series` | the event | qualifying / final series | round (round robin), knockout | series |
| Starts that form one result | **`RaceSet`** | **race** | **race** (Race 3) | none: each match scores by itself | none |
| Races run under one boat assignment | **flight** (`Races.Flight`) | not used | not used | **flight** ("Match 1.1" is flight 1's first match) | not used |
| One start and finish | `Race` | **heat** | one group's race | race (match) | race |
| All the boats | `Fleet` | fleet | fleet | teams | fleet |

- **MYA's "race" is a `RaceSet`, and MYA's "heat" is a `Race`.** The entity comment and the
  [glossary](SailingGlossary.md) say so, because the names are the reverse of each other.
- **"Round" isn't used in code**, because in team racing a round is a stage (a whole round
  robin), which is a `Series`.
- **A `Race` is always one start and finish of a group of boats.** Race entry, finish times,
  weather and race state work the same in every format.

## Data model

- **Event = Regatta.** There is no separate event entity. A regatta's classes are separate
  fleets and series; a class can use an event format while another class in the same regatta
  doesn't.
- **The format comes from the series' scoring system.** The calculator registration declares a
  race structure (`SingleStart` for every existing system, `Heats` for HMS, later `Groups` and
  `Matches`) and the labels above. The UI adapts to it.
- **`RaceSet` belongs to one series** and is one results column in it. Classes in a regatta can
  have different numbers of RaceSets. It has a `Number` (its column, from 1), an optional
  `Name`, and `Settings`: format values as JSON (`RaceSetSettings`; HMS: `PromoteCount` and
  `HeatScoring`). A RaceSet's kind is stored, not inferred from its number: HMS stores whether
  its heats are scored separately (Race 1, seeded) or run on (later races, promotion), set when
  it is created and changeable by the scorer. Other formats add their own RaceSet values the
  same way. Kinds of stage (team racing round robin or knockout, split-fleet qualifying or
  final) belong to the Series, not the RaceSet. It has
  no state of its own; its races have theirs. Deleting a RaceSet keeps its races as ordinary
  races and moves later RaceSets up a number. `RaceSetService` creates, lists and deletes them.
- **`Race` gets an optional `RaceSetId`**, with `StartName` (HMS: the heat letter, "A") and
  `StartRank` (1 = top; HMS: heat A). The rank is not the sailing order: HMS heats sail lowest
  first, and a re-sailed heat keeps its rank. The sailing order is `Order` and `StartTime`, as
  for any race. For formats without ranked starts (split fleets) it is just the display order. A start is still in its series through
  `SeriesRace`, like any race. Races without a RaceSet are unchanged.
- **Scores stay one per competitor per race.** A boat that sails twice in one RaceSet (an HMS
  promotion) has a score in each of the two races.
- **Assignment: `RaceEntry`** (race, competitor, `Order`, `Reason`: `Seeded`, `Divided`,
  `Returned` or `Withdrawn`) records who a confirmed heat division scheduled in each start. It's
  optional: without it a start's scores are its scheduled list, as before. Entries are who should
  sail; scores are still who did, and scoring reads only scores. Withdrawn boats are entries in
  the lowest start. Entries go with their race (cascade), are moved by a competitor merge and
  removed when a competitor or club is deleted, and are in club backups (nested in the race).
  `HeatDivisionService` proposes the next RaceSet's division from the race before and stores the
  confirmed one (HMS: [Hms2022.md](ScoringSystems/Hms2022.md#heat-division)).

## RaceSets and flights

Both group races, for different reasons. A RaceSet is about scoring, and a flight is about running
the races. Team racing uses flights, and boat rotation would too
([Features-EventFormats-Teams.md](Features-EventFormats-Teams.md)).

| | RaceSet | Flight |
|---|---|---|
| What it is | The starts that score as one result | A block of races run under one boat assignment |
| Changes scores | Yes. Its starts make one results column | Never. Each race scores as it would without it |
| Each competitor | Has one result in it, from the start it's scored in (DNC when it has none) | Keeps one boat for the whole flight, and in team racing usually sails once |
| Belongs to | One series | One series |
| Number | Its results column ("Race 3") | Its place in the running order ("Flight 2"; "Match 2.1" is its first match) |
| Used by | HMS, SHRS, split fleet, college A/B divisions | Team racing, college racing and club rotation, whenever boats rotate. With sailors' own boats it only numbers and groups the races |
| Read by | The format's calculator | Rotation suggestions, result entry and the pages that group matches. Never by scoring |

Rules:

1. **The test.** If removing the grouping would change any score, it's a RaceSet. If not, it's a
   flight.
2. **One of each.** A race is in at most one RaceSet and at most one flight.
3. **Flights hold whole RaceSets.** When both are used, all of a RaceSet's starts are in the same
   flight. For example, college Race 3's A and B starts sail in the same boats.
4. **Boats change between flights.** The rotation gives each crew one boat, or each team one set,
   per flight. A boat that breaks down mid-flight is the exception, recorded on that race's entry.
5. **No state of its own.** A flight has no state or results, as for a RaceSet; its races have
   theirs.

## Scoring

A format's calculator first combines each RaceSet's races into one result per competitor (HMS:
the order of finishing places and HMS 2.4 / 3.4 points). Then the usual pipeline (discards,
totals, ranking) scores the series with one column per RaceSet. Each format adds its RaceSet
step and, where needed, its own discard and tie-break rules; see
[Scoring-AddingACalculator.md](Scoring-AddingACalculator.md).

## How starts appear in existing features

Audit for phase 2 of HMS. Each start of a RaceSet is an ordinary race, so every feature that
lists races shows each heat as a race, with its places within the heat. No RaceSets exist until
an event format's scoring system does (HMS: phase 3), so nothing changes yet. A promoted HMS
boat has a result in two heats of the same RaceSet.

| Feature | What a start does today | Plan |
|---|---|---|
| Series scoring | Each heat scores as a separate race | Done (phase 3): the format's calculator (`ScoringRecipe.RaceSets`) combines a RaceSet into one column; other calculators still score heats as races |
| Summary series (child races mode) | Each heat of the child becomes a race | Done (phase 3): one result per RaceSet from the child, whatever the summary's scoring system (`RaceSetCombining.ForSummary`) |
| Competitor season stats (`SS_SP_GetSeasonSummary`, handicap version): race count, average place, boats beat | Each heat counts; places are within the heat, so a heat B win counts as a 1st | Done (phase 3): each boat counts once per RaceSet, with its RaceSet place. `Scores.RaceSetPlace` holds it on the score the boat was scored on, written when the RaceSet's own series is scored; a calculator that scores heats as races stores each heat place. Boats raced against and beaten compare the boat with its own heat when heats are scored separately (Race 1: places start again in each heat) and with the whole RaceSet when they run on, counting the boats placed behind it (run-on places also count coded boats in the heats above). The handicap version still leaves heats out (corrected places within a heat mean little). `ExcludeFromCompetitorStats` (default false) still turns a series off entirely |
| Rank counts and histograms (`RankCounts*`, `AllCompHistogram*`) | As above: heat places counted as finishing places | Done (phase 3): as above, one row per boat per RaceSet, its RaceSet place or its code; a promoted boat's lower-heat result isn't counted, placed or coded (a code counts only when the boat has no result in a higher heat). `RankCountsByIdHandicap` leaves heats out |
| Club stats (`ClubStats`): races, starters, boats per race | Each heat counts as a race | Keep: heats are starts the club ran. Revisit if it reads oddly |
| Series participation, competitor active dates, deletable competitors | Count competitors and dates | No change needed |
| Wind histogram, race weather | Per race | No change: each heat has its own weather |
| Club home recent races, race list, calendar (`GetRecentRacesAsync`, `GetRaceSummariesAsync`) | Each heat is a row under its race name | Done (phase 4): heats created on the RaceSet page are named "Race 3 Heat B" from the format's labels |
| New race number (`GetNewRaceNumberAsync`) | Counts heats, so later race numbers jump | Done (phase 4): heats are created from the RaceSet page, after the fleet's races that day, lowest heat first |
| Series page, regatta page | Results by RaceSet column | Done (phase 5): a fleet board link per heats series, prominent while the event is under way. Each regatta fleet that scores heats has the scorer's "Divide the fleet" and "Races and heats" buttons, which create the fleet's series if no race has been saved yet |
| Series and regatta edit (scoring system) | A system without RaceSets scores each heat as a race, with DNC for the boats in other heats | Done: changing to such a system when a series has RaceSets asks the scorer to confirm |
| Race page, race edit | Works; edit keeps `RaceSetId`, `StartName`, `StartRank` (not in `RaceDto`) | Done (phase 4): the race page links to its RaceSet's page; the edit form shows the heat, keeps its RaceSet and series, and adds no regatta DNCs for other heats' boats |
| IndexNow, sitemap | Each heat's race page is submitted | No change: heat pages are real pages |
| Series results page, CSV export, chart | One column per heat | Done (phase 3): one column per RaceSet headed "Race 3" (the format's label), each score followed by the heat it was scored in (`12 B`); the chart steps back a RaceSet at a time. Saved results show this after the series is recalculated |
| Public API v1 (series `races` include, race detail) | Each heat is a race | Done (phase 3, revised 2026-11-21): series `races` are the results columns; a RaceSet item has `raceSetId`, `raceSetNumber`, its heats in `starts` and no race url; competitor results add `startName`; race detail adds `raceSetId`, `startName`, `startRank`. See `PublicApi-v1-Contracts.md` |
| Backup and restore | RaceSets and the start fields are backed up (`docs/BackupSchema.md`) | Done |
| Series delete | Deletes its RaceSets; their races stay as ordinary races (as races do today) | Done |
| Club reset, backup restore delete | Delete RaceSets after races | Done |
| Club copy | Doesn't copy series or races | No change |
| Race delete | Removes the start from its RaceSet | No change |

## What stays outside

Running order is the organizers' choice: classes may sail concurrently on separate courses or
take turns on one course. SailScores doesn't schedule starts across classes. It only needs to make
switching between classes quick for a scorer.

## UI principles

- **Mobile first and dense**, like the race entry form: usable on a phone at the pond, and still
  a good density on a large screen.
- **Paper first is normal.** Results often reach the scorer on a heat record sheet, so entry
  must be fast for transcription: sail numbers typed in finishing order, codes added after.
- **Automation is optional.** Heat setup, schedules and the fleet board propose; the race
  officer can adjust, or skip them and enter results only.
