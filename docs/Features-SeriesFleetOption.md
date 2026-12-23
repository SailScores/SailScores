# Series fleet option

A series can be limited to one fleet ([#150](https://github.com/SailScores/SailScores/issues/150)).
Without it, a series' results include every competitor in its races. With it, they include only
the fleet's competitors, so the same races can feed a main series and, for example, a women's
series.

## Settings

Both are on the series Create, Edit and Create Multiple forms.

- **Fleet** (`Series.FleetId`, optional). A competitor is in the fleet by the fleet's type: every
  boat for "All boats in club", the boat's class for "Selected classes", and fleet membership
  for "Selected boats".
- **Use Original Race Positions** (`Series.UseFullRaceScores`), shown only when a fleet is chosen.
  - Unticked (the default): places are recounted among the fleet's boats. A woman who finished
    4th behind three boats, only one of them in the fleet, scores 2.
  - Ticked: she keeps her place in the whole race and scores 4.

## Behavior

- **Scoring.** `SeriesService.PopulateCompetitorsAsync` limits the series' competitors to the
  fleet (`ApplyFleetFilterToList`), and the scoring pipeline scores only their results
  (`ScoringPipeline.GetScoresForCalculation`). Whether a place is recounted is decided by the
  workspace's `UseOriginalPlace` and `UseFullRaceScores` flags, read by each race points rule
  (`Scoring/RacePoints`).
- **Results page.** A fleet series says "Filtered to {fleet} competitors." under its heading.
- **New Race** from a fleet series defaults the race's fleet to the series' fleet; otherwise it
  takes the fleet of the series' latest race (`RaceService`).
- A series still holds any races it is given, from any fleet. Competitors outside the fleet are
  left out of its results.

Tests: `SailScores.Test.Unit/Core/Services/SeriesServiceFleetFilteringTests.cs`.
