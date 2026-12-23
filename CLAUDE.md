# SailScores — Claude Code Guide

The primary agent reference is **`.github/copilot-instructions.md`**. Read it first. This file adds Claude-specific notes and test-project guidance.

---

## Quick-start checklist

| Step | Command |
|------|---------|
| Build | `dotnet build SailScores.slnx --configuration Release` |
| Unit tests | `dotnet test --project SailScores.Test.Unit/SailScores.Test.Unit.csproj` |
| Import/export tests | `dotnet test --project SailScores.ImportExport.Test/SailScores.ImportExport.Test.csproj` |
| Add EF migration | `dotnet ef migrations add <Name> --project SailScores.Database --startup-project SailScores.Web --context SailScoresContext` |
| Remove last migration | `dotnet ef migrations remove --project SailScores.Database --startup-project SailScores.Web --context SailScoresContext` |

**Never hand-edit** migration `.Designer.cs` files or the model snapshot — always use the EF CLI.

---

## Sailing domain glossary

See **`docs/SailingGlossary.md`** for a glossary of sailing terms as they apply to SailScores.

## Scoring calculators

To add a scoring calculator or base scoring system, follow **`docs/Scoring-AddingACalculator.md`**. Never change how an existing calculator scores: saved results are recalculated.

## Converting between layers

Conversions between the database, Core, API and view model types are hand-written static extension methods. SailScores doesn't use AutoMapper or another mapping library: don't add one.

- **Write static extension methods** in a `<Type>Mappings` class: `SailScores.Core/Mapping/` for database ↔ Core model and DTOs, `SailScores.Web/Mapping/` for view models. Name them by target: `ToModel()`, `ToDb()`, `ToDto()`, `ToViewModel()`, and `CopyTo(target)` to update an existing object such as a tracked EF entity. Null in gives null out. If the class already exists, add to it.
- **Lists:** `source.MapList(x => x.ToModel())`. A null list, such as an EF navigation that wasn't loaded, gives an empty list.
- **Linked types have two database → Core conversions.** For Club, Competitor, Fleet, Race, Score, Regatta, ScoringSystem, Season and Series, `ToModel()` copies the object's own fields and simple children (boat class, weather, score codes) and leaves the links to other linked types null. `ToModelGraph()` copies everything that was loaded and keeps shared objects shared: each score's `Race` is the race that holds it, which scoring relies on (it compares races by reference). Use `ToModelGraph()` only when the caller reads those links. For a list, call `list.ToModelGraph()`: `MapList(x => x.ToModelGraph())` gives each item its own copies of shared objects.
- **`ToDb()` sets foreign-key ids, not navigation properties:** a filled-in navigation makes EF insert a duplicate row. Where the id is a shadow property (a race's fleet, a series' or regatta's season), the caller sets the navigation to the tracked entity.
- **View models that inherit a Core model** call the Core type's `CopyTo(target)` (in `SailScores.Core/Mapping`), then set their own fields.
- **Add each new conversion to `MappingCoverageTests`** (`SailScores.Test.Unit/Mapping/Coverage/`), listing the target properties it leaves empty on purpose. The test fills every source property and fails when a target property is left empty and not listed, so a property added to a model later must be converted or listed. It also fails when a public `To…` or `CopyTo` method has no case. Test other behavior (parsing, shared objects in a graph) in `MappingBehaviorTests`.

---

## Testing: which project to use

| Scenario | Project | Pattern |
|----------|---------|---------|
| Core service logic (SeriesService, RaceService, etc.) | `SailScores.Test.Unit` | `InMemoryContextBuilder.GetContext()` for the DB context + `Moq` for non-DB dependencies (IScoringService, IMemoryCache, etc.) |
| Web controller behavior | `SailScores.Test.Unit` | Moq **all** dependencies (web services, auth service, UserManager). Use `ControllerTestUtilities` helpers for common mocks. |
| Scoring calculations | `SailScores.Test.Unit/Core/Scoring` | Pure unit tests, no DB or mocks. Build series with the scenario builder (`Scenarios/Scenario.cs`: `Scenario.With(...).Race("A:1 B:2 C:DNC").Score()`) and check with `ScenarioAssert`. |
| Scoring regressions on real data | `SailScores.Test.Unit/Core/Scoring/Characterization` | Snapshot tests over series from club backups. A snapshot change means scoring output changed; see its `README.md`. |
| Import/export (CSV/Excel parsing) | `SailScores.ImportExport.Test` | Use real file fixtures from the test project. |
| Scenarios that genuinely require a real SQL Server (e.g., backup/restore, raw SQL) | `SailScores.Test.Integration` | Requires a running database configured in `appsettings.IntegrationTests.json`. |
| End-to-end browser flows | `SailScores.Test.Playwright` | Requires a running application instance. |

### Key test utilities

- **`SailScores.Test.Unit/Utilities/InMemoryContextBuilder.cs`** — Creates a pre-seeded EF in-memory database with a club, fleet, competitor, season, scoring system, series, race, and regatta. Use this as the starting point for core service tests; add extra entities in the test constructor as needed.
- **`SailScores.Test.Unit/Mapping/Coverage/FilledObjectFactory.cs`** — Builds an object of any type with every property filled with a distinct value (collections get one item), for mapping tests.
- **`SailScores.Test.Unit/Web/Controllers/ControllerTestUtilities.cs`** — Factory methods for common web-layer mocks (`MakeCoreClubServiceMock()`, `MakeWebCompetitorServiceMock()`, etc.).

### Test naming convention

```
MethodName_StateUnderTest_ExpectedBehavior
```

Example: `GetSeries_WithValidClubAndSeriesUrl_ReturnsSeriesWithResults`

---

## Authorization — two-level rule

Every admin feature needs **both**:

1. **Controller/action level** — `[Authorize(Policy = AuthorizationPolicies.ClubAdmin)]` (or SeriesScorekeeper / RaceScorekeeper)
2. **View level** — hide UI elements using `Model.IsClubAdmin`, `Model.CanEditSeries`, etc.

Users with `UserClubPermission.CanEditAllClubs` are super-admins and bypass club-specific checks — do not introduce per-club checks that ignore this flag.

---

## Things to watch out for

- **`SeriesRace` is mandatory** — never add a race to a series by navigating `Series.Races` directly; always create a `SeriesRace` entity.
- **`Race.FleetId` is non-nullable** — every race must belong to exactly one fleet.
- **Multi-fleet series** — a series can contain races from different fleets; do not assume all races in a series share a fleet.
- **Shared scoring systems** — have `ClubId = null` and serve as base systems; never delete or modify them. These are carefully curated for rule compliance.
- **libman build errors (LIB002)** — network-related, safe to ignore for backend-only changes.
- **`wwwroot/js/`** is gitignored (except vendor files) — edit TypeScript/JS in `SailScores.Web/Scripts/` instead.
