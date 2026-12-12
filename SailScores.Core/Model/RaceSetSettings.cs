using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using SailScores.Core.Scoring.RaceSets;

namespace SailScores.Core.Model
{
    // Format values for one RaceSet, stored as JSON in RaceSet.Settings. Every property is
    // nullable: null uses the format's default.
    public class RaceSetSettings
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        // HMS: boats to move up from each heat (1.1(c)). A default for heat entry, heat
        // division and Verify; scoring takes promotion from the results, not from this.
        public int? PromoteCount { get; set; }

        // How the RaceSet's heats are scored: Separately (HMS Race 1, seeded) or RunOn (HMS
        // Race 2 and later, promotion). Stored, not worked out from Number, so deleting or
        // re-entering Race 1 doesn't change how the others score. Set when the RaceSet is
        // created; null (not expected) is read by DefaultHeatScoring.
        [JsonConverter(typeof(JsonStringEnumConverter<HeatScoring>))]
        public HeatScoring? HeatScoring { get; set; }

        // SHRS: the stage the RaceSet belongs to, Qualifying or Final. Stored, set when the
        // RaceSet is created; null is Qualifying (and every HMS RaceSet).
        [JsonConverter(typeof(JsonStringEnumConverter<RaceSetStage>))]
        public RaceSetStage? Stage { get; set; }

        // SHRS: how the boats were moved into this race's heats from the race before, the
        // Heat Movement Table or, with two heats, odd and even places (Part II). Set when the
        // heats are divided; the next race's division and heat entry start from it. Null is
        // the table.
        [JsonConverter(typeof(JsonStringEnumConverter<ShrsMovementMethod>))]
        public ShrsMovementMethod? Movement { get; set; }

        [JsonIgnore]
        public bool IsFinal => Stage == RaceSetStage.Final;

        [JsonIgnore]
        public bool IsEmpty => PromoteCount == null && HeatScoring == null && Stage == null && Movement == null;

        // The format's default for a new RaceSet (HMS): the first is scored separately, the
        // later ones run on.
        public static HeatScoring DefaultHeatScoring(int number) =>
            number <= 1 ? Scoring.RaceSets.HeatScoring.Separately : Scoring.RaceSets.HeatScoring.RunOn;

        public static RaceSetSettings FromJson(string json)
        {
            if (String.IsNullOrWhiteSpace(json))
            {
                return new RaceSetSettings();
            }
            return JsonSerializer.Deserialize<RaceSetSettings>(json, _jsonOptions)
                ?? new RaceSetSettings();
        }

        // Null when there is nothing to store.
        public static string ToJson(RaceSetSettings settings) =>
            settings == null || settings.IsEmpty
                ? null
                : JsonSerializer.Serialize(settings, _jsonOptions);
    }
}
