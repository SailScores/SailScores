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

## Converting between layers (AutoMapper is being removed)

AutoMapper is being replaced, a group of types at a time, by hand-written conversions. The work is on the `remove-automapper` branch until it merges. A branch has the replacements if `SailScores.Core/Mapping/MappingHelpers.cs` exists.

- **Don't add AutoMapper maps** (`CreateMap`) or new `IMapper` calls. Calls that already exist for a type with no replacement yet can stay; the migration converts them.
- **Write static extension methods** in a `<Type>Mappings` class: `SailScores.Core/Mapping/` for database ↔ Core model and DTOs, `SailScores.Web/Mapping/` for view models. Name them by target: `ToModel()`, `ToDb()`, `ToDto()`, `ToViewModel()`, and `CopyTo(target)` to update an existing object such as a tracked EF entity. Null in gives null out. If the class already exists, add to it.
- **Lists:** `source.MapList(x => x.ToModel())`. A null list, such as an EF navigation that wasn't loaded, gives an empty list, as AutoMapper did. On a branch without `MapList`, write `source?.Select(x => x.ToModel()).ToList() ?? new List<T>()`.
- **`ToDb()` sets foreign-key ids, not navigation properties:** a filled-in navigation makes EF insert a duplicate row.
- **Replacing an AutoMapper map:** add a parity test in `SailScores.Test.Unit/Mapping/` with `MappingParity.AssertSame` (`Mapping/Parity/`), which maps an object filled by `ParityObjectFactory` both ways and compares the results. Leave the profile entry: the parity tests need it until AutoMapper is removed.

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
- **`SailScores.Test.Unit/Utilities/MapperBuilder.cs`** — Creates a configured `IMapper` (AutoMapper) with all four mapping profiles, for services that still take one. Reuse this rather than building a new `MapperConfiguration` in each test. Services whose conversions have been replaced no longer take an `IMapper`; it goes away with AutoMapper.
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
