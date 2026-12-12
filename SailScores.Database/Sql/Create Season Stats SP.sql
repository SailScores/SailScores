/****** Object:  StoredProcedure [dbo].[SS_SP_GetSeasonSummary]    Script Date: 2/17/2026 7:49:49 PM ******/
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO



-- =============================================
-- Author:		Jamie Fraser
-- Create date: April 30th, 2020
-- Modified:    BFeb 16, 2026 for perrformance
-- Description:	For more speed on Competitor Stats pages
-- =============================================
CREATE PROCEDURE [dbo].[SS_SP_GetSeasonSummary]
    @CompetitorId UniqueIdentifier,
    @ClubId UniqueIdentifier
AS
BEGIN
    SET NOCOUNT ON;

-- 1. Identify the 5 most recent seasons up to the most recent season the competitor competed in
-- Includes seasons the competitor didn't participate in if they fall before the most recent competed season
;WITH TargetSeasons AS (
    SELECT TOP 5
        s.Name, s.UrlName, s.[Start], s.[End]
    FROM Seasons s
    WHERE s.ClubId = @ClubId
      AND s.[Start] <= (
          -- Find the most recent season where this competitor competed
          SELECT MAX(s2.[Start])
          FROM Seasons s2
          INNER JOIN Races r ON s2.ClubId = r.ClubId
              AND r.Date >= s2.[Start]
              AND r.Date <= s2.[End]
          INNER JOIN Scores sc ON r.Id = sc.RaceId
          WHERE s2.ClubId = @ClubId
            AND sc.CompetitorId = @CompetitorId
      )
      AND s.[Start] < GETDATE()
      AND s.[Start] < (SELECT MAX(Date) FROM Races WHERE ClubId = @ClubId)
    ORDER BY s.[Start] DESC
),

    -- 2. Identify Races to exclude based on Series settings
    ExcludedRaces AS (
        SELECT sr.RaceId
        FROM SeriesRace sr
        INNER JOIN Series s ON sr.SeriesId = s.Id
        WHERE s.ExcludeFromCompetitorStats = 1
    ),

    -- 3. Calculate stats for EVERY race the competitor was in
    -- We do this as a standalone set so the math is clean
    RaceStats AS (
        SELECT
            r.Id AS RaceId,
            r.Date AS RacedDate,
            CASE WHEN r.RaceSetId IS NULL THEN racerScore.Place ELSE racerScore.RaceSetPlace END AS Place,
            -- Boats raced against and beaten. In a race: its finishers (the subquery counts
            -- each once). In a RaceSet (HMS heats), the boats placed in it (Scores.RaceSetPlace)
            -- that the boat is compared with: its own heat when heats are scored separately
            -- (Race 1: places start again in each heat), the whole RaceSet when they run on.
            -- Beaten counts the boats placed behind it, because run-on places also count the
            -- coded boats in the heats above.
            CASE WHEN r.RaceSetId IS NULL
                THEN (SELECT COUNT(*) FROM Scores s WHERE s.RaceId = r.Id AND s.Code IS NULL) - 1
                ELSE (SELECT COUNT(*) FROM Scores s INNER JOIN Races r2 ON r2.Id = s.RaceId
                      WHERE s.RaceSetPlace IS NOT NULL
                        AND (r2.Id = r.Id OR (r2.RaceSetId = r.RaceSetId AND heats.Separate = 0))) - 1
            END AS BoatsRacedAgainst,
            CASE WHEN r.RaceSetId IS NULL
                THEN (SELECT COUNT(*) FROM Scores s WHERE s.RaceId = r.Id AND s.Code IS NULL) - racerScore.Place
                ELSE (SELECT COUNT(*) FROM Scores s INNER JOIN Races r2 ON r2.Id = s.RaceId
                      WHERE s.RaceSetPlace > racerScore.RaceSetPlace
                        AND (r2.Id = r.Id OR (r2.RaceSetId = r.RaceSetId AND heats.Separate = 0)))
            END AS BoatsBeat
        FROM Races r
        INNER JOIN Scores racerScore ON r.Id = racerScore.RaceId
        LEFT JOIN RaceSets raceSet ON raceSet.Id = r.RaceSetId
        -- How the RaceSet's heats are scored (RaceSetSettings.HeatScoring); when it isn't
        -- stored, the first RaceSet is scored separately and later ones run on.
        CROSS APPLY (SELECT CASE WHEN COALESCE(
                CASE WHEN ISJSON(raceSet.Settings) = 1 THEN JSON_VALUE(raceSet.Settings, '$.HeatScoring') END,
                CASE WHEN raceSet.Number <= 1 THEN 'Separately' ELSE 'RunOn' END) = 'Separately'
            THEN 1 ELSE 0 END AS Separate) heats
        WHERE r.ClubId = @ClubId
          AND racerScore.CompetitorId = @CompetitorId
          AND CASE WHEN r.RaceSetId IS NULL THEN racerScore.Place ELSE racerScore.RaceSetPlace END > 0
          -- RaceSet starts (HMS heats): the boat's place in the RaceSet comes from the
          -- score it was scored on (Scores.RaceSetPlace) and is checked above.
          AND NOT EXISTS (
              SELECT 1 FROM ExcludedRaces er WHERE er.RaceId = r.Id
          )
    )

    -- 4. Final Join: Map the pre-calculated race stats to the seasons
    SELECT
        ts.Name AS SeasonName,
        ts.UrlName AS SeasonUrlName,
        ts.[Start] AS [SeasonStart],
        ts.[End] AS [SeasonEnd],
        COUNT(rs.RaceId) AS RaceCount,
        AVG(CAST(rs.Place AS FLOAT)) AS AverageFinishRank,
        COUNT(DISTINCT rs.RacedDate) AS DaysRaced,
        SUM(rs.BoatsRacedAgainst) AS BoatsRacedAgainst,
        SUM(rs.BoatsBeat) AS BoatsBeat,
        MAX(rs.RacedDate) AS LastRacedDate
    FROM TargetSeasons ts
    LEFT OUTER JOIN RaceStats rs
        ON rs.RacedDate >= ts.[Start]
        AND rs.RacedDate <= ts.[End]
    GROUP BY
        ts.Name, ts.UrlName, ts.[Start], ts.[End]
    ORDER BY ts.[Start] DESC;

END
GO


