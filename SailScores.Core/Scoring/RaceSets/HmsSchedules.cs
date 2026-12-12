using System;
using System.Collections.Generic;
using System.Linq;

namespace SailScores.Core.Scoring.RaceSets;

// The HMS schedules: how many boats each heat gets when the fleet is divided for the next race.
// A4 and A6 are for Race 2 only (HMS 3.1), B4 and B6 for Race 3 and later (3.5); the number is
// the boats promoted from each heat (3.2, 3.6).
public enum HmsSchedule
{
    A4,
    A6,
    B4,
    B6
}

// The schedules' tables, from the HMS 2022 v2 rules (docs/ScoringSystems/Hms2022.md, "Heat
// division"). Each row is a number of boats, then the heat sizes for each number of heats the
// schedule lists, top heat (A) first, separated by "/": the number of sizes is the number of
// heats. Higher heats' sizes leave out the boats promoted into them (the note under each table).
//
// Transcribed with pdftotext -table and checked by sums (every row's sizes add up to its
// boats). One printed cell doesn't add up: B4, 39 boats, 2 heats reads 16 21; this uses 18 21, as
// in A4 (whose rows B4 repeats from 37 to 44 boats).
public static class HmsSchedules
{
    // HMS 1.1(b).
    public const int MaxBoatsPerHeat = 24;
    public const int MaxBoats = 84;
    public const int MaxHeats = 5;

    private const string A4 = """
        12:  4  8
        13:  4  9
        14:  4 10
        15:  6  9
        16:  6 10
        17:  6 11
        18:  6 12
        19:  8 11
        20:  8 12
        21:  8 13
        22:  8 14 /  6  6 10
        23: 10 13 /  6  6 11
        24: 10 14 /  6  6 12
        25: 10 15 /  9  6 10
        26: 10 16 /  9  6 11
        27: 12 15 /  9  6 12
        28: 12 16 /  9  9 10 /  8  4  4 12
        29: 12 17 /  9  9 11 /  8  8  4  9
        30: 12 18 /  9  9 12 /  8  8  4 10
        31: 14 17 /  9  9 13 /  8  8  4 11
        32: 14 18 /  9  9 14 /  8  8  4 12
        33: 14 19 /  9  9 15 /  8  8  8  9
        34: 14 20 / 12  9 13 /  8  8  8 10 /  5  5  5  5 14
        35: 16 19 / 12  9 14 /  8  8  8 11 /  5  5  5  5 15
        36: 16 20 / 12  9 15 /  8  8  8 12 / 10  5  5  5 11
        37: 16 21 / 12 12 13 /  8  8  8 13 / 10  5  5  5 12
        38: 16 22 / 12 12 14 /  8  8  8 14 / 10  5  5  5 13
        39: 18 21 / 12 12 15 /  8  8  8 15 / 10  5  5  5 14
        40: 18 22 / 12 12 16 /  8  8  8 16 / 10  5  5  5 15
        41: 18 23 / 12 12 17 / 12  8  8 13 / 10 10  5  5 11
        42: 18 24 / 12 12 18 / 12  8  8 14 / 10 10  5  5 12
        43: 20 23 / 15 12 16 / 12  8  8 15 / 10 10  5  5 13
        44: 20 24 / 15 12 17 / 12  8  8 16 / 10 10  5  5 14
        45: 15 12 18 / 12 12  8 13 / 10 10  5  5 15
        46: 15 15 16 / 12 12  8 14 / 10 10 10  5 11
        47: 15 15 17 / 12 12  8 15 / 10 10 10  5 12
        48: 15 15 18 / 12 12  8 16 / 10 10 10  5 13
        49: 15 15 19 / 12 12 12 13 / 10 10 10  5 14
        50: 15 15 20 / 12 12 12 14 / 10 10 10  5 15
        51: 15 15 21 / 12 12 12 15 / 10 10 10 10 11
        52: 15 15 22 / 12 12 12 16 / 10 10 10 10 12
        53: 15 15 23 / 12 12 12 17 / 10 10 10 10 13
        54: 15 15 24 / 12 12 12 18 / 10 10 10 10 14
        55: 18 15 22 / 12 12 12 19 / 10 10 10 10 15
        56: 18 15 23 / 12 12 12 20 / 10 10 10 10 16
        57: 18 15 24 / 16 12 12 17 / 10 10 10 10 17
        58: 18 18 22 / 16 12 12 18 / 10 10 10 10 18
        59: 18 18 23 / 16 12 12 19 / 10 10 10 10 19
        60: 18 18 24 / 16 12 12 20 / 10 10 10 10 20
        61: 16 16 12 17 / 15 10 10 10 16
        62: 16 16 12 18 / 15 10 10 10 17
        63: 16 16 12 19 / 15 10 10 10 18
        64: 16 16 12 20 / 15 10 10 10 19
        65: 16 16 16 17 / 15 10 10 10 20
        66: 16 16 16 18 / 15 15 10 10 16
        67: 16 16 16 19 / 15 15 10 10 17
        68: 16 16 16 20 / 15 15 10 10 18
        69: 16 16 16 21 / 15 15 10 10 19
        70: 16 16 16 22 / 15 15 10 10 20
        71: 16 16 16 23 / 15 15 15 10 16
        72: 16 16 16 24 / 15 15 15 10 17
        73: 20 16 16 21 / 15 15 15 10 18
        74: 20 16 16 22 / 15 15 15 10 19
        75: 20 16 16 23 / 15 15 15 10 20
        76: 20 16 16 24 / 15 15 15 15 16
        77: 20 20 16 21 / 15 15 15 15 17
        78: 20 20 16 22 / 15 15 15 15 18
        79: 20 20 16 23 / 15 15 15 15 19
        80: 20 20 16 24 / 15 15 15 15 20
        81: 20 20 20 21 / 20 15 15 15 16
        82: 20 20 20 22 / 20 15 15 15 17
        83: 20 20 20 23 / 20 15 15 15 18
        84: 20 20 20 24 / 20 15 15 15 19
        """;

    private const string A6 = """
        24: 10 14
        25: 10 15
        26: 10 16
        27: 12 15
        28: 12 16
        29: 12 17
        30: 12 18
        31: 14 17
        32: 14 18
        33: 14 19 /  9  9 15
        34: 14 20 / 12  9 13
        35: 16 19 / 12  9 14
        36: 16 20 / 12  9 15
        37: 16 21 / 12 12 13
        38: 16 22 / 12 12 14
        39: 18 21 / 12 12 15
        40: 18 22 / 12 12 16
        41: 18 23 / 12 12 17
        42: 18 24 / 12 12 18 / 12  8  8 14
        43: 15 12 16 / 12  8  8 15
        44: 15 12 17 / 12  8  8 16
        45: 15 12 18 / 12 12  8 13
        46: 15 15 16 / 12 12  8 14
        47: 15 15 17 / 12 12  8 15
        48: 15 15 18 / 12 12  8 16
        49: 15 15 19 / 12 12 12 13
        50: 15 15 20 / 12 12 12 14 / 10 10 10 10 10
        51: 15 15 21 / 12 12 12 15 / 10 10 10 10 11
        52: 18 15 19 / 12 12 12 16 / 10 10 10 10 12
        53: 18 15 20 / 12 12 12 17 / 10 10 10 10 13
        54: 18 15 21 / 12 12 12 18 / 10 10 10 10 14
        55: 18 15 22 / 12 12 12 19 / 10 10 10 10 15
        56: 18 15 23 / 12 12 12 20 / 10 10 10 10 16
        57: 18 15 24 / 16 12 12 17 / 10 10 10 10 17
        58: 18 18 22 / 16 12 12 18 / 10 10 10 10 18
        59: 18 18 23 / 16 12 12 19 / 10 10 10 10 19
        60: 18 18 24 / 16 12 12 20 / 10 10 10 10 20
        61: 16 16 12 17 / 15 10 10 10 16
        62: 16 16 12 18 / 15 10 10 10 17
        63: 16 16 12 19 / 15 10 10 10 18
        64: 16 16 12 20 / 15 10 10 10 19
        65: 16 16 16 17 / 15 10 10 10 20
        66: 16 16 16 18 / 15 15 10 10 16
        67: 16 16 16 19 / 15 15 10 10 17
        68: 16 16 16 20 / 15 15 10 10 18
        69: 16 16 16 21 / 15 15 10 10 19
        70: 16 16 16 22 / 15 15 10 10 20
        71: 15 15 15 10 16
        72: 15 15 15 10 17
        73: 15 15 15 10 18
        74: 15 15 15 10 19
        75: 15 15 15 10 20
        76: 15 15 15 15 16
        77: 15 15 15 15 17
        78: 15 15 15 15 18
        79: 15 15 15 15 19
        80: 15 15 15 15 20
        81: 15 15 15 15 21
        82: 15 15 15 15 22
        83: 15 15 15 15 23
        84: 15 15 15 15 24
        """;

    private const string B4 = """
        12:  4  8
        13:  5  8
        14:  5  9
        15:  6  9
        16:  6 10
        17:  7 10
        18:  7 11
        19:  8 11
        20:  8 12
        21:  9 12
        22:  9 13 /  6  6 10
        23: 10 13 /  7  6 10
        24: 10 14 /  7  7 10
        25: 11 14 /  7  7 11
        26: 11 15 /  8  7 11
        27: 12 15 /  8  8 11
        28: 12 16 /  8  8 12 /  6  6  6 10
        29: 13 16 /  9  8 12 /  7  6  6 10
        30: 13 17 /  9  9 12 /  7  7  6 10
        31: 14 17 /  9  9 13 /  7  7  7 10
        32: 14 18 / 10  9 13 /  7  7  7 11
        33: 15 18 / 10 10 13 /  8  7  7 11
        34: 15 19 / 10 10 14 /  8  8  7 11 /  6  6  6  6 10
        35: 16 19 / 11 10 14 /  8  8  8 11 /  7  6  6  6 10
        36: 16 20 / 11 11 14 /  8  8  8 12 /  7  7  6  6 10
        37: 16 21 / 11 11 15 /  9  8  8 12 /  7  7  7  6 10
        38: 16 22 / 12 11 15 /  9  9  8 12 /  7  7  7  7 10
        39: 18 21 / 12 12 15 /  9  9  9 12 /  7  7  7  7 11
        40: 18 22 / 12 12 16 /  9  9  9 13 /  8  7  7  7 11
        41: 18 23 / 13 12 16 / 10  9  9 13 /  8  8  7  7 11
        42: 18 24 / 13 13 16 / 10 10  9 13 /  8  8  8  7 11
        43: 20 23 / 13 13 17 / 10 10 10 13 /  8  8  8  8 11
        44: 20 24 / 14 13 17 / 10 10 10 14 /  8  8  8  8 12
        45: 14 14 17 / 11 10 10 14 /  9  8  8  8 12
        46: 14 14 18 / 11 11 10 14 /  9  9  8  8 12
        47: 15 14 18 / 11 11 11 14 /  9  9  9  8 12
        48: 15 15 18 / 11 11 11 15 /  9  9  9  9 12
        49: 15 15 19 / 12 11 11 15 /  9  9  9  9 13
        50: 16 15 19 / 12 12 11 15 / 10  9  9  9 13
        51: 16 16 19 / 12 12 12 15 / 10 10  9  9 13
        52: 16 16 20 / 12 12 12 16 / 10 10 10  9 13
        53: 17 16 20 / 13 12 12 16 / 10 10 10 10 13
        54: 17 17 20 / 13 13 12 16 / 10 10 10 10 14
        55: 17 17 21 / 13 13 13 16 / 11 10 10 10 14
        56: 18 17 21 / 13 13 13 17 / 11 11 10 10 14
        57: 18 18 21 / 14 13 13 17 / 11 11 11 10 14
        58: 18 18 22 / 14 14 13 17 / 11 11 11 11 14
        59: 19 18 22 / 14 14 14 17 / 11 11 11 11 15
        60: 19 19 22 / 14 14 14 18 / 12 11 11 11 15
        61: 19 19 23 / 15 14 14 18 / 12 12 11 11 15
        62: 20 19 23 / 15 15 14 18 / 12 12 12 11 15
        63: 20 20 23 / 15 15 15 18 / 12 12 12 12 15
        64: 20 20 24 / 15 15 15 19 / 12 12 12 12 16
        65: 16 15 15 19 / 13 12 12 12 16
        66: 16 16 15 19 / 13 13 12 12 16
        67: 16 16 16 19 / 13 13 13 12 16
        68: 16 16 16 20 / 13 13 13 13 16
        69: 17 16 16 20 / 13 13 13 13 17
        70: 17 17 16 20 / 14 13 13 13 17
        71: 17 17 17 20 / 14 14 13 13 17
        72: 17 17 17 21 / 14 14 14 13 17
        73: 18 17 17 21 / 14 14 14 14 17
        74: 18 18 17 21 / 14 14 14 14 18
        75: 18 18 18 21 / 15 14 14 14 18
        76: 18 18 18 22 / 15 15 14 14 18
        77: 19 18 18 22 / 15 15 15 14 18
        78: 19 19 18 22 / 15 15 15 15 18
        79: 19 19 19 22 / 15 15 15 15 19
        80: 19 19 19 23 / 16 15 15 15 19
        81: 20 19 19 23 / 16 16 15 15 19
        82: 20 20 19 23 / 16 16 16 15 19
        83: 20 20 20 23 / 16 16 16 16 19
        84: 20 20 20 24 / 16 16 16 16 20
        """;

    private const string B6 = """
        24:  9 15
        25: 10 15
        26: 10 16
        27: 11 16
        28: 11 17
        29: 12 17
        30: 12 18
        31: 13 18
        32: 13 19
        33: 14 19 /  9  9 15
        34: 14 20 / 10  9 15
        35: 15 20 / 10 10 15
        36: 15 21 / 10 10 16
        37: 16 21 / 11 10 16
        38: 16 22 / 11 11 16
        39: 17 22 / 11 11 17
        40: 17 23 / 12 11 17
        41: 18 23 / 12 12 17
        42: 18 24 / 12 12 18 /  9  9  9 15
        43: 13 12 18 / 10  9  9 15
        44: 13 13 18 / 10 10  9 15
        45: 13 13 19 / 10 10 10 15
        46: 14 13 19 / 10 10 10 16
        47: 14 14 19 / 11 10 10 16
        48: 14 14 20 / 11 11 10 16
        49: 15 14 20 / 11 11 11 16
        50: 15 15 20 / 11 11 11 17
        51: 15 15 21 / 12 11 11 17 /  9  9  9  9 15
        52: 16 15 21 / 12 12 11 17 / 10  9  9  9 15
        53: 16 16 21 / 12 12 12 17 / 10 10  9  9 15
        54: 16 16 22 / 12 12 12 18 / 10 10 10  9 15
        55: 17 16 22 / 13 12 12 18 / 10 10 10 10 15
        56: 17 17 22 / 13 13 12 18 / 10 10 10 10 16
        57: 17 17 23 / 13 13 13 18 / 11 10 10 10 16
        58: 18 17 23 / 13 13 13 19 / 11 11 10 10 16
        59: 18 18 23 / 14 13 13 19 / 11 11 11 10 16
        60: 18 18 24 / 14 14 13 19 / 11 11 11 11 16
        61: 14 14 14 19 / 11 11 11 11 17
        62: 14 14 14 20 / 12 11 11 11 17
        63: 15 14 14 20 / 12 12 11 11 17
        64: 15 15 14 20 / 12 12 12 11 17
        65: 15 15 15 20 / 12 12 12 12 17
        66: 15 15 15 21 / 12 12 12 12 18
        67: 16 15 15 21 / 13 12 12 12 18
        68: 16 16 15 21 / 13 13 12 12 18
        69: 16 16 16 21 / 13 13 13 12 18
        70: 16 16 16 22 / 13 13 13 13 18
        71: 17 16 16 22 / 13 13 13 13 19
        72: 17 17 16 22 / 14 13 13 13 19
        73: 17 17 17 22 / 14 14 13 13 19
        74: 17 17 17 23 / 14 14 14 13 19
        75: 18 17 17 23 / 14 14 14 14 19
        76: 18 18 17 23 / 14 14 14 14 20
        77: 18 18 18 23 / 15 14 14 14 20
        78: 18 18 18 24 / 15 15 14 14 20
        79: 15 15 15 14 20
        80: 15 15 15 15 20
        81: 15 15 15 15 21
        82: 16 15 15 15 21
        83: 16 16 15 15 21
        84: 16 16 16 15 21
        """;

    private static readonly Dictionary<HmsSchedule, Dictionary<int, Dictionary<int, int[]>>> Tables = new()
    {
        [HmsSchedule.A4] = Parse(A4),
        [HmsSchedule.A6] = Parse(A6),
        [HmsSchedule.B4] = Parse(B4),
        [HmsSchedule.B6] = Parse(B6)
    };

    public static int PromoteCount(HmsSchedule schedule) =>
        schedule is HmsSchedule.A4 or HmsSchedule.B4 ? 4 : 6;

    // A4 and A6: the division for Race 2, from Race 1's heats (HMS 3.1).
    public static bool IsForRace2(HmsSchedule schedule) =>
        schedule is HmsSchedule.A4 or HmsSchedule.A6;

    // The schedule for the next race: Race 2's after a race of heats scored separately (Race 1),
    // and Race 3's otherwise, with the promote count given (4 or 6).
    public static HmsSchedule For(bool afterSeededRace, int promoteCount) =>
        (afterSeededRace, promoteCount >= 6) switch
        {
            (true, false) => HmsSchedule.A4,
            (true, true) => HmsSchedule.A6,
            (false, false) => HmsSchedule.B4,
            (false, true) => HmsSchedule.B6
        };

    // The numbers of heats the schedule lists for this many boats, fewest first. One heat (no
    // division) is an option for up to 24 boats.
    public static IReadOnlyList<int> HeatCounts(HmsSchedule schedule, int boats)
    {
        var counts = Tables[schedule].TryGetValue(boats, out var row)
            ? row.Keys.ToList()
            : [];
        if (boats > 0 && boats <= MaxBoatsPerHeat)
        {
            counts.Add(1);
        }
        return counts.Distinct().Order().ToList();
    }

    // The boats each heat gets, top heat first, not counting boats promoted into it. Null when
    // the schedule doesn't list that many heats for this many boats.
    public static IReadOnlyList<int> HeatSizes(HmsSchedule schedule, int boats, int heats)
    {
        if (heats == 1)
        {
            return boats > 0 && boats <= MaxBoatsPerHeat ? [boats] : null;
        }
        return Tables[schedule].TryGetValue(boats, out var row) && row.TryGetValue(heats, out var sizes)
            ? sizes
            : null;
    }

    // Every row of a schedule: boats, then heats -> sizes. For tests and the rules page.
    public static IReadOnlyDictionary<int, IReadOnlyDictionary<int, IReadOnlyList<int>>> Rows(HmsSchedule schedule) =>
        Tables[schedule].ToDictionary(
            kv => kv.Key,
            kv => (IReadOnlyDictionary<int, IReadOnlyList<int>>)kv.Value.ToDictionary(
                h => h.Key, h => (IReadOnlyList<int>)h.Value));

    private static Dictionary<int, Dictionary<int, int[]>> Parse(string table)
    {
        var rows = new Dictionary<int, Dictionary<int, int[]>>();
        foreach (var line in table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = line.Split(':');
            var heats = parts[1]
                .Split('/')
                .Select(g => g.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Int32.Parse).ToArray())
                .ToDictionary(sizes => sizes.Length);
            rows[Int32.Parse(parts[0])] = heats;
        }
        return rows;
    }
}
