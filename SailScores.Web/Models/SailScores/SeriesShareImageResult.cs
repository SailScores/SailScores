namespace SailScores.Web.Models.SailScores;

// IsRequestedVersion is false when an old or unknown version got the current image instead.
public record SeriesShareImageResult(byte[] Png, bool IsRequestedVersion);
