--Declare @ClubId UniqueIdentifier;
--set @ClubId = (Select Id from Clubs where Initials = @ClubInitials)

SELECT
    Code,
    MAX(CASE WHEN CODE IS NULL THEN Place ELSE NULL END) as MaxPlace
FROM (
    -- Races without heats, then RaceSet starts (HMS heats). Kept apart so that only heats
    -- read Scores.RaceSetPlace, which isn't in the index the first part uses.
    SELECT Code, Scores.Place AS Place
    FROM Scores
    INNER JOIN Races   ON Scores.RaceId = Races.Id
    INNER JOIN Competitors ON Scores.CompetitorId = Competitors.Id
    INNER JOIN Seasons     ON Races.Date BETWEEN Seasons.[Start] AND Seasons.[End]
        AND Seasons.ClubId = Races.ClubId
    WHERE Races.ClubId = @ClubId
    AND Races.RaceSetId IS NULL
    AND Races.Id NOT IN (
        Select RaceId from SeriesRace
        inner join Series on SeriesRace.SeriesId = Series.Id
        where Series.ExcludeFromCompetitorStats = 1 AND Series.ClubId = @ClubId)
    AND ( @StartDate is null OR Races.Date >= @StartDate )
    AND ( @EndDate is null OR Races.Date <= @EndDate )
    UNION ALL
    SELECT Code, Scores.RaceSetPlace AS Place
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
    AND Races.Id NOT IN (
        Select RaceId from SeriesRace
        inner join Series on SeriesRace.SeriesId = Series.Id
        where Series.ExcludeFromCompetitorStats = 1 AND Series.ClubId = @ClubId)
    AND ( @StartDate is null OR Races.Date >= @StartDate )
    AND ( @EndDate is null OR Races.Date <= @EndDate )
) AS results
GROUP BY
    Code





