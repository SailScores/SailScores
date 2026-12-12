using Microsoft.AspNetCore.Mvc.ViewFeatures;
using System.Text.Json;

namespace SailScores.Web.Models.SailScores;

// After a race is saved: codes it uses that one of its series' scoring systems doesn't define.
// Passed to the next page in TempData (see _SavedRaceCodeWarnings).
public class RaceScoreCodeWarning
{
    public const string TempDataKey = "RaceScoreCodeWarnings";

    public Guid SeriesId { get; set; }
    public string SeriesName { get; set; }
    public string ScoringSystemName { get; set; }
    public IList<string> Codes { get; set; } = [];

    public string Message
    {
        get
        {
            var one = Codes.Count == 1;
            var codeList = one
                ? Codes[0]
                : String.Join(", ", Codes.Take(Codes.Count - 1)) + " and " + Codes[^1];
            return $"{codeList} {(one ? "isn't" : "aren't")} in the scoring system for "
                + $"{SeriesName} ({ScoringSystemName}), so that series scores "
                + $"{(one ? "it" : "them")} the same as a missing result (usually DNC).";
        }
    }

    public static void Save(ITempDataDictionary tempData, IList<RaceScoreCodeWarning> warnings)
    {
        tempData[TempDataKey] = JsonSerializer.Serialize(warnings);
    }

    // peek: read without using it up, for a page that the layout's message also appears on.
    public static IList<RaceScoreCodeWarning> Read(ITempDataDictionary tempData, bool peek = false)
    {
        var json = (peek ? tempData?.Peek(TempDataKey) : tempData?[TempDataKey]) as string;
        if (String.IsNullOrWhiteSpace(json))
        {
            return [];
        }
        try
        {
            return JsonSerializer.Deserialize<List<RaceScoreCodeWarning>>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
