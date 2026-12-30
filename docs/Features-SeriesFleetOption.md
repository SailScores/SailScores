# Series fleet option

A series can be limited to one fleet ([#150](https://github.com/SailScores/SailScores/issues/150)).
Without it, a series' results include every competitor in its races. With it, they include only
the fleet's competitors, so the same races can feed a main series and, for example, a women's
series.

## Settings

Both are on the series Create, Edit and Create Multiple forms.

- **Fleet** (`Series.FleetId`, optional). A competitor is in the fleet by the fleet's type: every
  boat for "All boats in club", the boat's class for "Selected classes", and fleet membership
  for "Selected boats". A boat scored in a race assigned to the series' own fleet, even only as
  DNC, is included too: she is an entrant, so results don't lose her when she leaves the fleet
  or changes class, and DNC still scores one more than the boats entered (RRS A5.2).
- **Use Original Race Positions** (`Series.UseFullRaceScores`), shown only when a fleet is chosen.
  - Unticked (the default): places are recounted among the fleet's boats. A woman who finished
    4th behind three boats, only one of them in the fleet, scores 2.
  - Ticked: she keeps her place in the whole race and scores 4.

## Behavior

- **Scoring.** `SeriesService.PopulateCompetitorsAsync` limits the series' competitors to the
  fleet (`ApplyFleetFilterToList`), and the scoring pipeline scores only their results
  (`ScoringPipeline.GetScoresForCalculation`). A series with no fleet also counts the boats
  ahead, so boats behind a retired or disqualified boat move up (RRS A6.1). Between March and
  December 2026 low point systems scored the place entered instead. Whether a place is
  recounted is decided by the workspace's `UseOriginalPlace` and `UseFullRaceScores` flags,
  read by each race points rule (`Scoring/RacePoints`).
- **Results page.** A fleet series says "Filtered to {fleet} competitors." under its heading.
- **New Race** from a fleet series defaults the race's fleet to the series' fleet; otherwise it
  takes the fleet of the series' latest race (`RaceService`).
- A series still holds any races it is given, from any fleet. Competitors outside the fleet are
  left out of its results, unless the race was sailed for the series' own fleet.
- **Merging competitors** (`MergeService`) adds the kept competitor to the removed one's fleets, so
  she stays in series limited to those fleets, including series of races assigned to another fleet.

Tests: `SailScores.Test.Unit/Core/Services/SeriesServiceFleetFilteringTests.cs`.
