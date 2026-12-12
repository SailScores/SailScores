
--Declare @SailNumber NVARCHAR(30)
--set @SailNumber = '2169'
--Declare @ClubInitials nvarchar(30)
--set @ClubInitials = 'lhyc'



DECLARE @ClubId UNIQUEIDENTIFIER
SET @ClubId = (
SELECT Id
FROM Clubs
WHERE Initials = @ClubInitials
)
DECLARE @CompetitorId UNIQUEIDENTIFIER
SET @CompetitorId = (SELECT
    Id
FROM Competitors
WHERE SailNumber LIKE @SailNumber
    AND ClubId = @ClubId)

-- The boat's results, read once: the joins below would read them for each rank. Races
-- without heats, then RaceSet starts (HMS heats), kept apart so that only heats read
-- Scores.RaceSetPlace, which isn't in the index the first part uses.
DECLARE @Results TABLE (CompetitorId UNIQUEIDENTIFIER, Place INT NULL, Code NVARCHAR(20) NULL, [Date] DATETIME2 NULL)

INSERT INTO @Results (CompetitorId, Place, Code, [Date])
SELECT s.CompetitorId, s.Place, s.Code, r.[Date]
FROM Scores s
LEFT OUTER JOIN Races r ON r.Id = s.RaceId
WHERE s.CompetitorId = @CompetitorId
    AND r.RaceSetId IS NULL
    AND s.RaceId NOT IN (SELECT sr2.RaceId
        FROM SeriesRace sr2
        INNER JOIN Series s2 ON sr2.SeriesId = s2.Id
        WHERE s2.ExcludeFromCompetitorStats = 1)
UNION ALL
SELECT s.CompetitorId, s.RaceSetPlace, s.Code, r.[Date]
FROM Scores s
INNER JOIN Races r ON r.Id = s.RaceId
WHERE s.CompetitorId = @CompetitorId
    AND r.RaceSetId IS NOT NULL
    -- Only the score each boat was scored on: its place in the RaceSet (Scores.RaceSetPlace),
    -- or its code when it has no result in a higher heat. A promoted boat's result in the
    -- heat below isn't scored, whether placed or coded (TIE).
    AND (s.RaceSetPlace IS NOT NULL
        OR (ISNULL(s.Code, '') <> '' AND NOT EXISTS (
            SELECT 1 FROM Scores higher INNER JOIN Races higherRace ON higherRace.Id = higher.RaceId
            WHERE higherRace.RaceSetId = r.RaceSetId AND higher.CompetitorId = s.CompetitorId
                AND higherRace.StartRank < r.StartRank)))
    AND s.RaceId NOT IN (SELECT sr2.RaceId
        FROM SeriesRace sr2
        INNER JOIN Series s2 ON sr2.SeriesId = s2.Id
        WHERE s2.ExcludeFromCompetitorStats = 1)

DECLARE @Joined TABLE (Season NVARCHAR(200), SeasonStart DATETIME2, Rank INT NULL, Place INT NULL,
    Code NVARCHAR(20) NULL, Count INT)

;
WITH
    Ranks
    AS
    (
                    SELECT 1 AS Rank
        UNION ALL
            SELECT Rank +1
            FROM Ranks
            WHERE Ranks.Rank < 100
    ),
    RanksWithNull
    AS
    (
                    SELECT NULL AS Rank
        UNION ALL
            SELECT *
            FROM Ranks
    ),
    RanksAndSeasons
    AS
    (
        SELECT
            RanksWithNull.Rank AS Rank,
            Seasons.Name,
            Seasons.Id AS SeasonId,
            Seasons.[Start] AS SeasonStart,
            Seasons.[End] AS SeasonEnd
        FROM
            RanksWithNull CROSS JOIN Seasons
        WHERE  seasons.ID IN (SELECT TOP 2
            Seasons.ID
        FROM Seasons
        WHERE Seasons.[Start] < GETDATE()
            AND Seasons.ClubId = @ClubId
        ORDER BY [Start] DESC)
    ),
    JoinedWithResults
    AS
    (
        SELECT
            RanksAndSeasons.Name AS Season,
            RanksAndSeasons.SeasonStart ,
            RanksAndSeasons.Rank,
            Results.Place,
            Results.Code,
            count(results.CompetitorId) AS Count
        FROM
            RanksAndSeasons
            LEFT OUTER JOIN
            @Results AS results
            ON results.[Date] >= RanksAndSeasons.[SeasonStart] AND results.[Date] <= RanksAndSeasons.[SeasonEnd]
                AND ( results.Place = RanksAndSeasons.Rank OR ( ISNULL(Code, '') <> '' AND RanksAndSeasons.Rank IS NULL))


        GROUP BY
 RanksAndSeasons.Name ,
 RanksAndSeasons.Rank ,
 RanksAndSeasons.SeasonStart ,
 Results.Place ,
 results.Code
    )
INSERT INTO @Joined (Season, SeasonStart, Rank, Place, Code, Count)
SELECT Season, SeasonStart, Rank, Place, Code, Count
FROM JoinedWithResults

-- The highest place, worked out once: a subquery in the WHERE below would build the list
-- again for each row.
DECLARE @MaxPlace INT = (SELECT MAX(Place) FROM @Joined)

SELECT
    Season As SeasonName,
    SeasonStart,
    Rank as Place,
    Code,
    Count
FROM @Joined
WHERE
 Rank <= @MaxPlace
    OR Rank IS NULL
ORDER BY
  SeasonStart,
  Rank


