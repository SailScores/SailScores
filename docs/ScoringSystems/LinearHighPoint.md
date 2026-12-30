# Linear High Point

Linear High Point is a shared scoring calculator with configurable defaults. It is not tied to a
club's published Sailing Instructions.

VARC Linear High Point (CalculatorType 23) scores the same way and adds two settings: "Reduce
small-fleet scores", and "Normalize division championships for BOTY", for a Boat of the Year
summary over division championships. It is restricted to VARC. The general system has neither, and
ignores either setting if one is stored.

## Rules implemented

- First scores 100; each lower place loses `LinearPointStep` points (default 1). Tied places
  provisionally average their occupied-place scores. Implemented by `RacePoints/LinearHighPointPoints`.
- VARC only: when enabled, subtract one point for each actual starter below five. The same
  reduction is reflected in each score's `PerfectScoreValue`. Implemented by
  `LinearHighPoint.SmallFleetReduction`, `Adjustments/LinearHighPointAdjustments` and `RacePoints/LinearHighPointPoints`.
- Scores other than DNC and DNS, including FIX values, are raised to `MinimumScore`. DNC/DNS use
  their code's fixed value (base defaults to 0); FIX values are not reduced for small fleets.
  Implemented by `Adjustments/LinearHighPointAdjustments`.
- `FIN+`, `CTS+`, `STR+` and `SER+` codes score the points for a place Formula Value places behind
  the last boat counted, and never ahead of the last finisher. The base systems' DNF and RET
  (`CTS+ 1`) score one place behind the boats that came to the start. Implemented by
  `Formulas/HighPointPlacesBehindFormula`, tested in `LinearHighPointFormulaTests`.
- Races with fewer than `MinimumStarters` are excluded from score selection and tiebreaks. Each
  boat independently counts its best `ScoresToCount` eligible results; missing results score 0.
  Implemented by `Discards/RacesNeedMinimumStarters`, `Discards/KeepBestScores`, and
  `Totals/LinearHighPointTotals`.
- High total wins; ties compare counted finishes by firsts, seconds, and so on, then the latest
  event counted by both boats. Implemented by `Tiebreaks/CountedFinishPlaces` and
  `Tiebreaks/LatestHeadToHeadCountedRace`.
- Summary series using `ChildRankAsRace` score each ranked child participant as an event finisher;
  tied ranks use the same provisional average. Implemented by `Model/SeriesAsRace` and
  `RacePoints/LinearHighPointPoints`.

Tests are in `LinearHighPointCalculatorTests`: ties and small-fleet perfect scores, configured step,
code floors and FIX values, minimum-starter exclusions, participation metadata, tiebreaks, and
rank-based summary events.

## Settings and shared system

`Sql Utility Scripts/Create Linear High Point Scoring system.sql` creates the sitewide base system
(CalculatorType 22), copying score codes from Top X High Point, with DNF changed to `CTS+ 1`. Defaults are three scores counted,
two minimum starters, a 40-point minimum, and one point per place.
Club child systems inherit these values; a championship child can, for example, set
`ScoresToCount` to 7.

`Sql Utility Scripts/Create VARC Linear High Point Scoring system.sql` creates VARC Linear High
Point, restricted to the club named in the script, copying the Linear High Point base system's
score codes, with the same defaults and small-fleet reduction enabled. Run it after the Linear High Point script.

## VARC Linear High Point: Boat of the Year

With `NormalizeDivisionChampionships` enabled on a VARC Linear High Point system, the calculator
switches to BOTY mode (`LinearHighPoint.IsBoatOfTheYear`). The general system ignores the setting. Use it on a
summary series whose children are division championship series, rolled up as **Child Score as Race**.
The parent uses the division totals normalized by each division's shared points-possible denominator;
it does not apply event minimum-starter exclusions, best-X discards, or score adjustments to those
child-division columns. Each division championship must first be recalculated with either Linear
High Point system.
The BOTY tiebreak then compares eligible event participation count and peak counted event score.

In normal mode, `PointsEarned` and `TotalScore` remain points, while `PointsPossible` is the same
sum of the best `ScoresToCount` eligible event perfect scores for every competitor in that division
(or all eligible events when fewer exist). Races excluded by minimum starters are omitted, and the
perfect score accounts for small-fleet reduction. Results also carry
`ColumnValues["linearParticipationCount"]` and `ColumnValues["linearPeakScore"]`; these metadata do not
change normal-mode totals.

## Series setup workflow

For an annual division result, create a summary series using **Child Races** over the division's
seasonal event series. This re-scores the underlying event races for the annual standings, independent
of the seasonal series' best-X discards. For BOTY, create a separate summary over the resulting
division championship series, use **Child Score as Race**, and a VARC Linear High Point system with
`NormalizeDivisionChampionships` enabled.
Enter each event participant's finish place or score code explicitly from the host results: starter
counts, small-fleet adjustments, and ties depend on the entered results. The calculator does not
infer regatta/event codes. See [VARC 2026](Varc2026.md) for an example event-per-division setup.

## Summary event-code limitation

`SeriesAsRace` in `ChildRankAsRace` mode currently emits a score only for a competitor with a
child-series rank, storing the rank as a place. It does not carry child event-level score codes or
their participation flags. Those codes therefore cannot affect the parent event's starter count
or scoring. An unranked participant is absent and is treated as a missing result. Supporting
event-level codes requires an explicit representation in `SeriesAsRace`/flattened child results and
is not included here. Direct event series are scored as ordinary series.

Refresh the shared-system fixture and characterization snapshots with the fixture tool after
running the SQL script against a configured development database. The focused tests construct an
explicit system and do not depend on that fixture.
