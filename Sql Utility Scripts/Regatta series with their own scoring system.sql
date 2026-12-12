-- Regatta series with a scoring system of their own: run before deploying the change that lets a
-- regatta fleet's series use its own scoring system.
--
-- Until now the regatta's scoring system scored every series in the regatta, whatever the series'
-- own ScoringSystemId said. Now the series' own system comes first, then the regatta's, then
-- the season default, then the club default. A regatta series whose own system differs from the
-- regatta's will score by its own system the next time it is recalculated, so its results can
-- change.
--
-- Such a series got its own system when a scorer chose one on the series edit page (where it
-- had no effect), or from a backup or copy. Regattas with no scoring system are left out: their
-- series already used their own.
--
-- Part 1 is read-only. Part 2 fixes the series you pick, so they keep scoring as they do now.

SET NOCOUNT ON;

-- 1. Regatta series whose own scoring system isn't the regatta's.
--    Races: races in the series. A series with none has no results to change.
--    Decide for each: if the scorer meant the series' own system, leave it and recalculate the
--    series after the deploy (Site Admin, Recalculate series). Otherwise list it in part 2.
SELECT
    c.Initials AS Club,
    se.Name AS Season,
    r.Name AS Regatta,
    s.Name AS Series,
    rss.Name AS RegattaSystem,
    sss.Name AS SeriesOwnSystem,
    (SELECT COUNT(*) FROM SeriesRace sr WHERE sr.SeriesId = s.Id) AS Races,
    s.UpdatedDateUtc AS SeriesUpdatedUtc,
    s.UpdatedBy AS SeriesUpdatedBy,
    s.Id AS SeriesId
FROM Series s
JOIN RegattaSeries rs ON rs.SeriesId = s.Id
JOIN Regattas r ON r.Id = rs.RegattaId
JOIN Clubs c ON c.Id = s.ClubId
LEFT JOIN Seasons se ON se.Id = r.SeasonId
LEFT JOIN ScoringSystems rss ON rss.Id = r.ScoringSystemId
LEFT JOIN ScoringSystems sss ON sss.Id = s.ScoringSystemId
WHERE r.ScoringSystemId IS NOT NULL
  AND s.ScoringSystemId IS NOT NULL
  AND s.ScoringSystemId <> r.ScoringSystemId
ORDER BY c.Initials, se.Name, r.Name, s.Name;
GO

-- 2. Make the series you list follow their regatta's system again, as they score today.
--    Clearing the series' own system changes nothing in their results, so they need no
--    recalculation. Paste SeriesId values from part 1 into @SeriesToFollowRegatta, or set
--    @AllListed = 1 to fix every series part 1 lists. Run it with @Commit = 0 first to see
--    what would change; set @Commit = 1 to save.

SET XACT_ABORT ON;
SET NOCOUNT ON;

DECLARE @Commit BIT = 0;
DECLARE @AllListed BIT = 0;
DECLARE @SeriesToFollowRegatta TABLE (SeriesId UNIQUEIDENTIFIER PRIMARY KEY);
-- INSERT INTO @SeriesToFollowRegatta (SeriesId) VALUES
--     ('00000000-0000-0000-0000-000000000000'),
--     ('00000000-0000-0000-0000-000000000000');

BEGIN TRANSACTION;

UPDATE s
SET s.ScoringSystemId = NULL
OUTPUT
    c.Initials AS Club,
    r.Name AS Regatta,
    inserted.Name AS Series,
    deleted.ScoringSystemId AS ClearedSystemId,
    inserted.Id AS SeriesId
FROM Series s
JOIN RegattaSeries rs ON rs.SeriesId = s.Id
JOIN Regattas r ON r.Id = rs.RegattaId
JOIN Clubs c ON c.Id = s.ClubId
WHERE r.ScoringSystemId IS NOT NULL
  AND s.ScoringSystemId IS NOT NULL
  AND s.ScoringSystemId <> r.ScoringSystemId
  AND (@AllListed = 1 OR s.Id IN (SELECT SeriesId FROM @SeriesToFollowRegatta));

PRINT CONCAT(@@ROWCOUNT, ' series now follow their regatta''s scoring system.');

IF @Commit = 1
BEGIN
    COMMIT;
    PRINT 'Saved.';
END
ELSE
BEGIN
    ROLLBACK;
    PRINT 'Not saved: set @Commit = 1 to save.';
END;
GO
