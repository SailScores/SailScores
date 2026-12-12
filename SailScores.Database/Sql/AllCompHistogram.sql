--Declare @ClubId UniqueIdentifier;
--set @ClubId = (Select Id from Clubs where Initials = @ClubInitials)

; WITH

base AS (
    -- Races without heats, then RaceSet starts (HMS heats). Kept apart so that only heats
    -- read Scores.RaceSetPlace, which isn't in the index the first part uses.
    SELECT
        CompetitorId,
        Competitors.Name AS CompetitorName,
        Competitors.SailNumber,
        Seasons.Id as SeasonId,
        Seasons.Name AS SeasonName,
        Scores.RaceId,
        Races.Date,
        Code,
        Scores.Place AS Place
    FROM Scores
    INNER JOIN Races   ON Scores.RaceId = Races.Id
    INNER JOIN Competitors ON Scores.CompetitorId = Competitors.Id
    INNER JOIN Seasons     ON Races.Date BETWEEN Seasons.[Start] AND Seasons.[End]
        AND Seasons.ClubId = Races.ClubId
    WHERE Races.ClubId = @ClubId
    AND Races.RaceSetId IS NULL
    AND Races.Id NOT IN (Select RaceId from SeriesRace
    inner join Series on SeriesRace.SeriesId = Series.Id
    where Series.ExcludeFromCompetitorStats = 1 AND Series.ClubId = @ClubId)
    AND ( @StartDate is null OR Races.Date >= @StartDate )
    AND ( @EndDate is null OR Races.Date <= @EndDate )
    UNION ALL
    SELECT
        CompetitorId,
        Competitors.Name AS CompetitorName,
        Competitors.SailNumber,
        Seasons.Id as SeasonId,
        Seasons.Name AS SeasonName,
        Scores.RaceId,
        Races.Date,
        Code,
        Scores.RaceSetPlace AS Place
    FROM Scores
    INNER JOIN Races   ON Scores.RaceId = Races.Id
    INNER JOIN Competitors ON Scores.CompetitorId = Competitors.Id
    INNER JOIN Seasons     ON Races.Date BETWEEN Seasons.[Start] AND Seasons.[End]
        AND Seasons.ClubId = Races.ClubId
    WHERE Races.ClubId = @ClubId
    AND Races.RaceSetId IS NOT NULL
    -- Only the score each boat was scored on: its place in the RaceSet (Scores.RaceSetPlace),
    -- or its code when it has no result in a higher heat. A promoted boat's result in the
    -- heat below isn't scored, whether placed or coded (TIE).
    AND (Scores.RaceSetPlace IS NOT NULL
        OR (ISNULL(Scores.Code, '') <> '' AND NOT EXISTS (
            SELECT 1 FROM Scores higher INNER JOIN Races higherRace ON higherRace.Id = higher.RaceId
            WHERE higherRace.RaceSetId = Races.RaceSetId AND higher.CompetitorId = Scores.CompetitorId
                AND higherRace.StartRank < Races.StartRank)))
    AND Races.Id NOT IN (Select RaceId from SeriesRace
    inner join Series on SeriesRace.SeriesId = Series.Id
    where Series.ExcludeFromCompetitorStats = 1 AND Series.ClubId = @ClubId)
    AND ( @StartDate is null OR Races.Date >= @StartDate )
    AND ( @EndDate is null OR Races.Date <= @EndDate )
),

-- Race-level counts (one row per race)
race_counts AS (
    SELECT
        CompetitorName,
        SailNumber,
        SeasonName,
        CompetitorId,
        SeasonId,
        Code,
        Place,
--        ScoreType,
        'Races' AS AggregationType
    FROM base
),
-- Date-level counts (one row per date)
date_counts AS (
    SELECT DISTINCT  -- DISTINCT IS DOING THE GROUPING BY DATE
        CompetitorName,
        SailNumber,
        SeasonName,
        CompetitorId,
        SeasonId,
        Code,
        Place,
        --ScoreType,
        'Days' AS AggregationType,
        Date
    FROM base
),
combined AS (
    SELECT
        CompetitorName,
        CompetitorId,
        SailNumber,
        SeasonName,
        Code,
        Place,
        AggregationType
    FROM race_counts
    UNION ALL
    SELECT
        CompetitorName,
        CompetitorId,
        SailNumber,
        SeasonName,
        Code,
        Place,
        AggregationType
    FROM date_counts
)

SELECT 
    CompetitorName,
    CompetitorId,
    SailNumber,
    SeasonName,
    --SeasonId,
    AggregationType
    ,
    Code,
    Place,
    COUNT(*) AS CountOfDistinct
FROM combined
GROUP BY
    CompetitorName,
    CompetitorId,
    SailNumber,
    SeasonName,
    AggregationType,
    Code,
    Place
ORDER BY
    CompetitorName,
    CompetitorId,
    SailNumber,
    SeasonName desc,
    AggregationType,
    Code,
    Place
;




