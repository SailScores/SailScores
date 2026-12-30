using System;
using System.Collections.Generic;
using System.Linq;
using SailScores.Api.Enumerations;
using SailScores.Core.Model;
using SailScores.Core.Scoring.Systems;
using SailScores.Core.Services;

namespace SailScores.Core.Scoring
{
    // One entry per base scoring calculator: how to build it, which settings fields it
    // uses, which discard methods it supports, and which extra results columns it produces. Adding a new base system means adding
    // a calculator class and a registration here.
    public class ScoringCalculatorRegistration
    {
        public ScoringCalculatorType CalculatorType { get; init; }
        public Func<ScoringSystem, IScoringCalculator> Create { get; init; }
        public IReadOnlyList<ScoringFieldDescriptor> Fields { get; init; } = Array.Empty<ScoringFieldDescriptor>();
        public IReadOnlyList<DiscardMethod> AllowedDiscardMethods { get; init; } =
            ScoringCalculatorRegistry.PatternDiscardMethods;
        // Columns this calculator adds to ScoringColumns.Standard.
        public IReadOnlyList<ScoringColumnDescriptor> Columns { get; init; } = Array.Empty<ScoringColumnDescriptor>();
        // Optional partial view for settings that the generic field renderer can't handle.
        public string CustomSettingsPartial { get; init; }
        // Heading of the results' total column.
        public string TotalHeader { get; init; } = ScoringCalculatorRegistry.DefaultTotalHeader;
        // An unranked competitor's total column shows its points earned (greyed), not its average.
        public bool UnrankedShowsPoints { get; init; }
        // The total is a percentage of the points possible, worked out from the boats in
        // each race. A child series score used as a race score doesn't fit that, so these
        // systems can't score a summary series with SummaryRollupMode.ChildScoreAsRace.
        public bool TotalIsPercentOfPossible { get; init; }
        // DNC counts in the total when it is not discarded.
        public bool DncCountsWhenNotDiscarded { get; init; }
        // How the series' races are run: one start each, or RaceSets of heats (HMS), each
        // RaceSet one results column. See docs/Features-EventFormats.md.
        public RaceStructure RaceStructure { get; init; } = RaceStructure.SingleStart;
        // The format's words for a RaceSet and for one of its races ("Race", "Heat"). Null for
        // single-start systems.
        public string RaceSetLabel { get; init; }
        public string RaceLabel { get; init; }
        // The format's limits on heats and boats, which Verify notes when passed. Null for none.
        public RaceSets.RaceSetLimits RaceSetLimits { get; init; }
        // The format divides the fleet into heats by the HMS schedules (HmsDivision), so the
        // scorer pages offer "Divide the fleet".
        public bool HmsHeatDivision { get; init; }
        // The format is SHRS (docs/ScoringSystems/Shrs2026.md): every heat scored separately, boats
        // moved between qualifying heats by the Heat Movement Table (ShrsMovement), and a Final
        // Series in fleets. The scorer pages offer SHRS's division and hide promotion.
        public bool ShrsHeatDivision { get; init; }

        // The format moves boats up from a heat to the one above (HMS).
        public bool Promotes => HmsHeatDivision;
    }

    public static class ScoringCalculatorRegistry
    {
        public const ScoringCalculatorType DefaultCalculatorType = ScoringCalculatorType.AppendixA;
        public const string DefaultTotalHeader = "Total";

        // Methods that apply the discard pattern to groups of races (see DiscardRaceGroups).
        public static readonly IReadOnlyList<DiscardMethod> PatternDiscardMethods = new[]
        {
            DiscardMethod.RaceCountPattern,
            DiscardMethod.PerDay,
            DiscardMethod.PerChildSeries
        };

        private static readonly ScoringFieldDescriptor ScoresToCountField = new(
            nameof(ScoringSystemSettings.ScoresToCount),
            "Scores to count",
            "Each boat's best this many scores make up its series total. The others show as discards.",
            ScoringFieldType.Integer,
            required: true);

        private static readonly ScoringFieldDescriptor[] LinearHighPointFields =
        [
            new ScoringFieldDescriptor(
                nameof(ScoringSystemSettings.ScoresToCount),
                "Scores to count",
                "Each boat's best this many eligible event scores make up its total.",
                ScoringFieldType.Integer,
                required: true,
                minimumValue: 1m),
            new ScoringFieldDescriptor(
                nameof(ScoringSystemSettings.LinearPointStep),
                "Points per place",
                "Points lost for each place after first. Leave blank for 1 point per place.",
                ScoringFieldType.Integer,
                required: false,
                minimumValue: 1m),
            new ScoringFieldDescriptor(
                nameof(ScoringSystemSettings.MinimumStarters),
                "Minimum starters",
                "A race counts only when at least this many boats started; otherwise it is excluded.",
                ScoringFieldType.Integer,
                required: false,
                minimumValue: 1m),
            new ScoringFieldDescriptor(
                nameof(ScoringSystemSettings.MinimumScore),
                "Minimum score",
                "Floor for all results other than DNC and DNS, including fixed scores.",
                ScoringFieldType.Integer,
                required: false)
        ];

        private static readonly IReadOnlyDictionary<ScoringCalculatorType, ScoringCalculatorRegistration> _registrations =
            new[]
            {
                Simple(ScoringCalculatorType.AppendixA, Pipeline(AppendixA.Standard)),
                Simple(ScoringCalculatorType.AppendixAPre2025, Pipeline(AppendixA.Pre2025)),
                Simple(ScoringCalculatorType.AppAAltFirstIsZero, Pipeline(AppendixA.FirstIsZero)),
                Simple(ScoringCalculatorType.AppAAltFirstIsPoint7, Pipeline(AppendixA.FirstIsPoint7)),
                Simple(ScoringCalculatorType.AppAAltFirstIsPoint75, Pipeline(AppendixA.FirstIsPoint75)),
                Simple(ScoringCalculatorType.LowPointAverageInclDnc, Pipeline(LowPointAverages.IncludingDnc)),
                Simple(ScoringCalculatorType.LowPointAverageExclDnc, Pipeline(LowPointAverages.ExcludingDnc)),
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.HighPointPercentage,
                    Create = Pipeline(HighPointPercentages.Create),
                    TotalIsPercentOfPossible = true
                },
                // Cox-Sprague chooses discards across the whole series.
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.CoxSprague,
                    Create = Pipeline(CoxSprague.Create),
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern },
                    TotalIsPercentOfPossible = true
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.TopXHighPoint,
                    Create = Pipeline(TopX.Create),
                    Fields = new[] { ScoresToCountField },
                    // Only the best scores count, so the discard pattern isn't used.
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern }
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.LinearHighPoint,
                    Create = Pipeline(LinearHighPoint.Create),
                    DncCountsWhenNotDiscarded = true,
                    Fields = LinearHighPointFields,
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern }
                },
                // Linear High Point, plus VARC's small-fleet reduction and Boat of the Year from
                // division championships.
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.VarcLinearHighPoint,
                    Create = Pipeline(LinearHighPoint.Varc),
                    DncCountsWhenNotDiscarded = true,
                    Fields =
                    [
                        .. LinearHighPointFields,
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.ReduceForSmallFleets),
                            "Reduce small-fleet scores",
                            "Subtract one point for each starter below five.",
                            ScoringFieldType.Boolean,
                            required: false),
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.NormalizeDivisionChampionships),
                            "Normalize division championships for BOTY",
                            "Compare division championship totals as percentages of their available points.",
                            ScoringFieldType.Boolean,
                            required: false)
                    ],
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern }
                },
                Simple(ScoringCalculatorType.PwaStandard, Pipeline(PwaStandard.Create)),
                Simple(ScoringCalculatorType.AppendixBWindsurfing, Pipeline(AppendixB.Windsurfing)),
                // Keeps child series discards in a summary series; uses the discard pattern
                // in any other series.
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Pbg,
                    Create = Pipeline(LowPointAverages.Pbg),
                    AllowedDiscardMethods = new[] { DiscardMethod.ChildSeriesDiscardsOrPattern },
                    Columns = new[] { ScoringColumns.NetPoints, ScoringColumns.NetRaces },
                    TotalHeader = "Score"
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Varc2026Shorthanded,
                    Create = Pipeline(TopX.Varc2026),
                    Fields = new[] { ScoresToCountField },
                    // Only the best scores count, so the discard pattern isn't used.
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern }
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Varc2026,
                    Create = Pipeline(TopX.Varc2026),
                    Fields = new[]
                    {
                        ScoresToCountField,
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.MinimumCompetitors),
                            "Minimum boats",
                            "A race counts only when at least this many boats in the series were scored (any score but DNC). Its scores show as discards otherwise. Leave blank to count every race.",
                            ScoringFieldType.Integer,
                            required: false),
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.TiesStandAfterA81),
                            "Ties stand after A8.1",
                            "Yes: a tie remaining after RRS A8.1 stands. No: it's broken by the last race (A8.2).",
                            ScoringFieldType.Boolean,
                            required: false)
                    },
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern }
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Wawasee2026,
                    Create = Pipeline(Wawasee2026.Create),
                    Fields = new[]
                    {
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.PenaltyThresholdPercent),
                            "Penalty threshold",
                            "Boats that sailed fewer than this percent of the races that count (rounded to the nearest race, a half up) get penalty points for each race short. Excused absences count as sailed.",
                            ScoringFieldType.Percent,
                            required: true),
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.PenaltyScoreValue),
                            "Penalty points",
                            "Points added for each race short of the penalty threshold. Usually last year's number of boats qualifying for awards, plus one.",
                            ScoringFieldType.Decimal,
                            required: true),
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.MinimumCompetitors),
                            "Minimum boats per day",
                            "A day's races count only when at least this many boats in the series started a race that day. Otherwise their scores show as discards. Leave blank to count every race.",
                            ScoringFieldType.Integer,
                            required: false)
                    },
                    // Only races that don't count are discarded.
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern },
                    Columns = new[]
                    {
                        ScoringColumns.Penalties,
                        ScoringColumns.AverageFinish,
                        ScoringColumns.AverageWithPenalties
                    },
                    TotalHeader = "Points (with Penalties)",
                    UnrankedShowsPoints = true
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Hms2022,
                    Create = Pipeline(Hms2022.Create),
                    Fields = new[]
                    {
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.PromoteCount),
                            "Boats promoted",
                            "Boats moved up from each heat to the heat above (HMS 1.1(c): 4 or 6). Each race can change it. Scoring takes promotion from the results, so this only pre-marks boats in heat entry and division.",
                            ScoringFieldType.Integer,
                            required: true)
                    },
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern },
                    RaceStructure = RaceStructure.Heats,
                    RaceSetLabel = "Race",
                    RaceLabel = "Heat",
                    // HMS 1.1(a), (b).
                    RaceSetLimits = new RaceSets.RaceSetLimits(MaxHeats: 5, MaxBoatsPerHeat: 24, MaxBoats: 84),
                    HmsHeatDivision = true
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.Shrs2026,
                    Create = system => new ShrsCalculator(system),
                    Fields = new[]
                    {
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.QualifyingRaces),
                            "Qualifying races",
                            "The number of races in the Qualifying Series, from the Notice of Race (SHRS 1.4). Shown on the scorer pages; the Final Series starts when the scorer divides the fleet into finals fleets.",
                            ScoringFieldType.Integer,
                            required: false),
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.LetteredHeats),
                            "Heats lettered",
                            "Name qualifying heats A, B, C instead of 1, 2, 3. Anzam advises numbers, so skippers don't confuse SHRS heats with HMS heats.",
                            ScoringFieldType.Boolean,
                            required: false)
                    },
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern },
                    Columns = new[] { Shrs2026.QualifyingColumn, Shrs2026.FinalColumn },
                    RaceStructure = RaceStructure.Heats,
                    RaceSetLabel = "Race",
                    RaceLabel = "Heat",
                    // SHRS 2.3: 20 boats a heat. The tables go to 5 heats; more is "the same
                    // principle", so the event limit is only what 5 heats hold.
                    RaceSetLimits = new RaceSets.RaceSetLimits(MaxHeats: 5, MaxBoatsPerHeat: 20, MaxBoats: 100),
                    ShrsHeatDivision = true
                },
                new ScoringCalculatorRegistration
                {
                    CalculatorType = ScoringCalculatorType.TeamRacingAppendixD,
                    Create = Pipeline(TeamRacingAppendixD.Create),
                    Fields = new[]
                    {
                        new ScoringFieldDescriptor(
                            nameof(ScoringSystemSettings.BoatsPerTeam),
                            "Boats per team",
                            "Boats on each team in a race: 2, 3 or 4 (a 3v3 is 3). Boats that don't finish score twice this, the number of boats entitled to race (RRS D3.1).",
                            ScoringFieldType.Integer,
                            required: true)
                    },
                    // Team racing ranks teams by race wins; boats' scores aren't discarded.
                    AllowedDiscardMethods = new[] { DiscardMethod.RaceCountPattern },
                    RaceStructure = RaceStructure.Matches,
                    RaceLabel = "Race"
                }
            }.ToDictionary(r => r.CalculatorType);

        public static IEnumerable<ScoringCalculatorRegistration> All => _registrations.Values;

        // Null (an unset base system) is supported: it uses the default calculator.
        // A type with no registration (for example one added by a newer build sharing this
        // database) is not.
        public static bool IsSupported(ScoringCalculatorType? calculatorType)
        {
            return !calculatorType.HasValue || _registrations.ContainsKey(calculatorType.Value);
        }

        // Null (an unset base system) uses the default calculator, as name matching did.
        // Throws UnsupportedScoringCalculatorException for an unregistered type: scoring it
        // with another calculator would give wrong results.
        public static ScoringCalculatorRegistration Get(ScoringCalculatorType? calculatorType)
        {
            var type = calculatorType ?? DefaultCalculatorType;
            return _registrations.TryGetValue(type, out var registration)
                ? registration
                : throw new UnsupportedScoringCalculatorException(type);
        }

        // Like Get, but null for an unregistered type. For pages that only ask about a
        // calculator's shape (heats, labels): they treat an unknown calculator as an
        // ordinary one rather than failing, and scoring still refuses it through Get.
        public static ScoringCalculatorRegistration Find(ScoringCalculatorType? calculatorType)
        {
            return _registrations.GetValueOrDefault(calculatorType ?? DefaultCalculatorType);
        }

        // "What if" rescoring only works between single-start systems: heats (HMS, SHRS) and
        // team racing organize races too differently. An unregistered type isn't allowed.
        public static bool AllowsWhatIf(ScoringCalculatorType? calculatorType)
        {
            return Find(calculatorType)?.RaceStructure == RaceStructure.SingleStart;
        }

        public static IScoringCalculator CreateCalculator(
            ScoringCalculatorType? calculatorType,
            ScoringSystem scoringSystem)
        {
            return Get(calculatorType).Create(scoringSystem);
        }

        // The standard columns followed by the calculator's own, in display order.
        public static IEnumerable<ScoringColumnDescriptor> GetColumns(ScoringCalculatorType? calculatorType)
        {
            return ScoringColumns.Standard.Concat(Get(calculatorType).Columns);
        }

        // Every column the edit form might show, for any calculator.
        public static IEnumerable<ScoringColumnDescriptor> AllColumns =>
            ScoringColumns.Standard.Concat(_registrations.Values.SelectMany(r => r.Columns))
                .GroupBy(c => c.Key)
                .Select(g => g.First());

        // Every field the edit form might show, for any calculator.
        public static IEnumerable<ScoringFieldDescriptor> AllFields =>
            _registrations.Values.SelectMany(r => r.Fields)
                .GroupBy(f => f.PropertyName)
                .Select(g => g.First());

        // The discard pattern applies to the whole series for RaceCountPattern, and to
        // each day's or child series' races for PerDay and PerChildSeries.
        public static bool UsesDiscardPattern(DiscardMethod discardMethod)
        {
            return PatternDiscardMethods.Contains(discardMethod)
                || discardMethod == DiscardMethod.ChildSeriesDiscardsOrPattern;
        }

        public const string UnsupportedCalculatorMessage =
            "The {0} scoring system uses a calculator this version of SailScores doesn't support, "
            + "so it can't be used or changed here.";

        public const string ChildScoreAsRaceNotAllowedMessage =
            "The {0} scoring system can't use \"scored by its series score\". It works out a "
            + "percentage from the number of boats in each race, so series scores give wrong "
            + "results. Choose \"scored by rank\" or a different scoring system.";

        // A message if this summary series setup can't be scored, else null.
        // scoringSystem is the system that will score the summary (may be null if unknown).
        public static string GetSummaryRollupError(
            SummaryRollupMode mode,
            ScoringSystem scoringSystem)
        {
            if (mode != SummaryRollupMode.ChildScoreAsRace || scoringSystem == null)
            {
                return null;
            }
            if (!IsSupported(scoringSystem.CalculatorType))
            {
                return String.Format(UnsupportedCalculatorMessage, scoringSystem.Name);
            }
            if (!Get(scoringSystem.CalculatorType).TotalIsPercentOfPossible)
            {
                return null;
            }
            return String.Format(ChildScoreAsRaceNotAllowedMessage, scoringSystem.Name);
        }

        // Validates a system's own values combined with what it inherits from its parent.
        // parent may be null for a base system. Returns (property name, message) pairs;
        // property name is a ScoringSystem or ScoringSystemSettings property.
        public static IEnumerable<(string PropertyName, string Message)> GetValidationErrors(
            ScoringSystem system,
            ScoringSystem parent)
        {
            var calculatorType = parent?.CalculatorType ?? system.CalculatorType;
            if (!IsSupported(calculatorType))
            {
                yield return (nameof(ScoringSystem.CalculatorType),
                    String.Format(UnsupportedCalculatorMessage, parent?.Name ?? system.Name));
                yield break;
            }
            var registration = Get(calculatorType);
            var effectiveMethod = system.DiscardMethod
                ?? parent?.EffectiveDiscardMethod
                ?? DiscardMethod.RaceCountPattern;
            var ownSettings = system.Settings ?? new ScoringSystemSettings();
            var effectiveSettings = ownSettings.MergeOver(parent?.EffectiveSettings);

            if (!registration.AllowedDiscardMethods.Contains(effectiveMethod))
            {
                yield return (nameof(ScoringSystem.DiscardMethod),
                    $"This scoring system type does not support the \"{effectiveMethod}\" discard method.");
            }

            if (UsesDiscardPattern(effectiveMethod)
                && !String.IsNullOrWhiteSpace(system.DiscardPattern))
            {
                var patternErrors = ScoringService.GetDiscardSequenceErrors(system.DiscardPattern).ToList();
                if (patternErrors.Count > 0)
                {
                    yield return (nameof(ScoringSystem.DiscardPattern),
                        $"Discard pattern is not valid: {String.Join("; ", patternErrors)}");
                }
            }

            foreach (var (key, visibility) in ownSettings.ColumnVisibilities
                ?? new Dictionary<string, ColumnVisibility?>())
            {
                if (visibility.HasValue && !Enum.IsDefined(visibility.Value))
                {
                    yield return (nameof(ScoringSystemSettings.ColumnVisibilities),
                        $"Column visibility for \"{key}\" is not valid.");
                }
            }

            foreach (var field in registration.Fields)
            {
                var value = effectiveSettings.GetValue(field.PropertyName);
                if (value == null)
                {
                    if (field.Required)
                    {
                        yield return (field.PropertyName, $"{field.Label} is required.");
                    }
                    continue;
                }
                if (field.FieldType == ScoringFieldType.Boolean)
                {
                    continue;
                }
                var number = Convert.ToDecimal(value);
                if (field.FieldType == ScoringFieldType.Percent && (number < 0m || number > 100m))
                {
                    yield return (field.PropertyName, $"{field.Label} must be between 0 and 100.");
                }
                else if (field.MinimumValue.HasValue && number < field.MinimumValue.Value)
                {
                    yield return (field.PropertyName,
                        $"{field.Label} must be at least {field.MinimumValue.Value}.");
                }
                else if (field.FieldType == ScoringFieldType.Integer && number < 0m)
                {
                    yield return (field.PropertyName, $"{field.Label} cannot be negative.");
                }
            }
        }

        // Drops settings and column visibilities the system's calculator doesn't use, so
        // stale values don't linger after the parent system is changed.
        public static ScoringSystemSettings RemoveUnusedSettings(
            ScoringSystemSettings settings,
            ScoringCalculatorType? calculatorType)
        {
            if (settings == null)
            {
                return new ScoringSystemSettings();
            }
            if (!IsSupported(calculatorType))
            {
                // Can't tell which settings the calculator uses, so don't drop any.
                return settings;
            }
            return settings.KeepOnly(
                Get(calculatorType).Fields.Select(f => f.PropertyName),
                GetColumns(calculatorType).Select(c => c.Key));
        }

        // A system scored by ScoringPipeline with the recipe from Scoring/Systems.
        private static Func<ScoringSystem, IScoringCalculator> Pipeline(Func<ScoringSystem, ScoringRecipe> recipe)
        {
            return system => new ScoringPipeline(system, recipe(system));
        }

        private static ScoringCalculatorRegistration Simple(
            ScoringCalculatorType type,
            Func<ScoringSystem, IScoringCalculator> create,
            params DiscardMethod[] allowedDiscardMethods)
        {
            return new ScoringCalculatorRegistration
            {
                CalculatorType = type,
                Create = create,
                AllowedDiscardMethods = allowedDiscardMethods.Length > 0
                    ? allowedDiscardMethods
                    : PatternDiscardMethods
            };
        }
    }
}
