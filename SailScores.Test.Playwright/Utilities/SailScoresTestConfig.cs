

namespace SailScores.Test.Playwright.Utilities;

public class SailScoresTestConfig
{
    public string BaseUrl { get; set; }
    public string TestEmail { get; set; }
    public string TestPassword { get; set; }
    public string TestClubInitials { get; set; }
    // A series with heats, for tests that skip when the database has none.
    public string HeatSeriesPath { get; set; } = "CWTEST/2026/hms-test-1";
    public string RaceScorekeeperEmail { get; set; }
    public string SeriesScorekeeperEmail { get; set; }
    public string PermissionTestPassword { get; set; }
    public bool Headless { get; set; } = true;
    public bool CaptureScreenshots { get; set; } = true;
    public string ScreenshotPath { get; set; } = "bin/Debug/net10.0/screenshots";
}
