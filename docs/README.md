# SailScores developer documentation

Help for scorekeepers is on the site itself (`SailScores.Web/Pages/Help`). These pages are for
developers and coding agents. Agents should start with
[`.github/copilot-instructions.md`](../.github/copilot-instructions.md) and
[`CLAUDE.md`](../CLAUDE.md).

## Getting started

- [Development.md](Development.md): setting up a development environment.
- [SailingGlossary.md](SailingGlossary.md): sailing terms as SailScores uses them.
- [StyleGuide.md](StyleGuide.md): UI styling conventions.

## Data

- [DatabaseSchema.md](DatabaseSchema.md) and [DatabaseSchema-QuickRef.md](DatabaseSchema-QuickRef.md):
  the database schema.
- [BackupSchema.md](BackupSchema.md): the club backup file format.
- [PublicApi-v1-Contracts.md](PublicApi-v1-Contracts.md): the public JSON API.

## Scoring

- [Scoring-AddingACalculator.md](Scoring-AddingACalculator.md): adding a scoring calculator or
  base scoring system.
- [Scoring-Quirks.md](Scoring-Quirks.md): calculator behavior that saved results depend on.
- [ScoringSystems/](ScoringSystems/README.md): the rules of each club and event scoring system, and
  where each is implemented.
- [Features-HandicapScoring.md](Features-HandicapScoring.md): handicap race scoring.

## Features

- [Features-EventFormats.md](Features-EventFormats.md): heats, split fleets and the shared event
  model.
- [Features-EventFormats-Teams.md](Features-EventFormats-Teams.md): team racing, and designs for boat
  rotation and divisions.
- [Features-SeriesFleetOption.md](Features-SeriesFleetOption.md): limiting a series to one fleet.
- [Features-SeriesResultsTemplates.md](Features-SeriesResultsTemplates.md): series results views.
- [Features-CustomCompetitorFields.md](Features-CustomCompetitorFields.md): club-defined competitor
  fields.
- [Features-InactiveCompetitorsInRace.md](Features-InactiveCompetitorsInRace.md): adding inactive
  competitors to a race.
- [Features-ClubSettingsLayout.md](Features-ClubSettingsLayout.md): the Club Settings and
  Scorekeeping pages.
- [Features-ClubFeatureFlags.md](Features-ClubFeatureFlags.md): piloting features with chosen clubs.
- [SystemAlertBanner.md](SystemAlertBanner.md): site-wide alert banners.

## Operations

- [ExternalAuthentication.md](ExternalAuthentication.md): Google, Microsoft, Apple and Facebook
  sign-in.
- [ApplicationInsights-BestPractices.md](ApplicationInsights-BestPractices.md): telemetry.
- [IndexNow.md](IndexNow.md): notifying search engines of updated results.

## Tests

- [`SailScores.Test.Unit/Core/Scoring/Characterization/README.md`](../SailScores.Test.Unit/Core/Scoring/Characterization/README.md):
  scoring snapshot tests on real series.
- [`SailScores.FixtureTool/README.md`](../SailScores.FixtureTool/README.md): turning club backups into
  scoring fixtures.
- [`SailScores.Test.Playwright/TESTING.md`](../SailScores.Test.Playwright/TESTING.md): browser tests.
- [`SailScores.Test.Integration/Services/README.BackupIntegrationTests.md`](../SailScores.Test.Integration/Services/README.BackupIntegrationTests.md):
  backup integration tests against SQL Server.
