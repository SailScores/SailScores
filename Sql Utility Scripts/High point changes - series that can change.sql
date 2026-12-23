-- Read-only, one query. Series whose results can change with the high point scoring changes of
-- December 2026 when they are next scored, for deciding on the release. Run it BEFORE
-- "Top X and Linear High Point changes.sql", which changes the codes it looks at.
--
--   In release = 'Yes'  High point percentage and Linear High Point: a code scored FIN+, CTS+, STR+ or
--                       SER+ now scores the points for a place. Linear High Point: the shared DNF
--                       changes from FIX 0 to CTS+ 1. Top X: every series (scores that don't count
--                       show as discards; codes score by their formula).
--   In release = 'No'   Cox-Sprague still scores every code that came to the start one place behind
--                       the last starter. These series would change if it used the codes' formulas.
--                       The shared FIX 0 codes (DNF, DNS, RET, DSQ...) aren't listed: they would have
--                       to become STR+ 1 to keep their scores. A club's own FIX 0 code is listed.
--                       Average codes (RDGAve) aren't either: Cox-Sprague leaves them unscored.
--
-- It over-counts: a listed series can change, but might not. Codes shows "code formula value xN",
-- N being the scores with that code. A summary series includes its child series' races.

WITH SeriesSystem AS (
    -- The series' own system, else its regatta's, else the season default, else the club default.
    SELECT s.Id AS SeriesId,
        COALESCE(s.ScoringSystemId,
            (SELECT TOP 1 r.ScoringSystemId FROM RegattaSeries rs JOIN Regattas r ON r.Id = rs.RegattaId
             WHERE rs.SeriesId = s.Id AND r.ScoringSystemId IS NOT NULL),
            se.DefaultScoringSystemId, c.DefaultScoringSystemId) AS SystemId
    FROM Series s
    JOIN Clubs c ON c.Id = s.ClubId
    LEFT JOIN Seasons se ON se.Id = s.SeasonId
),
Chain AS (
    -- Each system with its ancestors, from the high point base systems down.
    SELECT ss.Id AS SystemId, ss.Id AS AncestorId, ss.CalculatorType, 0 AS Level
    FROM ScoringSystems ss
    WHERE ss.ParentSystemId IS NULL AND ss.CalculatorType IN (8, 9, 10, 22, 23)
    UNION ALL
    SELECT child.Id, child.Id, ch.CalculatorType, ch.Level + 1
    FROM Chain ch JOIN ScoringSystems child ON child.ParentSystemId = ch.SystemId
),
Ancestors AS (
    SELECT SystemId, SystemId AS AncestorId, CalculatorType, 0 AS Depth FROM Chain
    UNION ALL
    SELECT a.SystemId, ss.ParentSystemId, a.CalculatorType, a.Depth + 1
    FROM Ancestors a JOIN ScoringSystems ss ON ss.Id = a.AncestorId
    WHERE ss.ParentSystemId IS NOT NULL
),
Codes AS (
    -- Each system's codes: the nearest definition of each name.
    SELECT * FROM (
        SELECT a.SystemId, a.CalculatorType, sc.Name, UPPER(sc.Formula) AS Formula,
            sc.FormulaValue_Decimal AS Value, sc.CameToStart, owner.ClubId AS OwnerClubId,
            ROW_NUMBER() OVER (PARTITION BY a.SystemId, sc.Name ORDER BY a.Depth) AS Nearest
        FROM Ancestors a
        JOIN ScoreCodes sc ON sc.ScoringSystemId = a.AncestorId
        JOIN ScoringSystems owner ON owner.Id = a.AncestorId
    ) x WHERE Nearest = 1
),
ChangedCodes AS (
    SELECT SystemId, Name, Formula, Value FROM Codes
    WHERE (CalculatorType IN (8, 22, 23) AND Formula IN ('FIN+', 'CTS+', 'STR+', 'SER+'))
        OR (CalculatorType IN (22, 23) AND Name = 'DNF' AND Formula = 'FIX' AND OwnerClubId IS NULL)
        OR (CalculatorType = 10 AND Formula <> 'TIE')
        OR (CalculatorType = 9 AND CameToStart = 1 AND (
            Formula IN ('PLC%', 'PLC+', 'MAN', 'COD', 'FIN+', 'CTS+', 'STR+', 'SER+')
            OR (Formula = 'FIX' AND (Value <> 0 OR OwnerClubId IS NOT NULL))))
),
HighPointSeries AS (
    SELECT sys.SeriesId, sys.SystemId, ch.CalculatorType
    FROM SeriesSystem sys JOIN Chain ch ON ch.SystemId = sys.SystemId
),
Scored AS (
    -- Each series with itself and its child series.
    SELECT SeriesId, SeriesId AS SourceId, 0 AS Level FROM HighPointSeries
    UNION ALL
    SELECT sc.SeriesId, l.ChildSeriesId, sc.Level + 1
    FROM Scored sc JOIN SeriesToSeriesLink l ON l.ParentSeriesId = sc.SourceId
    WHERE sc.Level < 4
),
SeriesRaces AS (
    SELECT DISTINCT sc.SeriesId, sr.RaceId
    FROM Scored sc JOIN SeriesRace sr ON sr.SeriesId = sc.SourceId
),
CodeCounts AS (
    SELECT h.SeriesId, cc.Name, cc.Formula, cc.Value, COUNT(*) AS Scores
    FROM HighPointSeries h
    JOIN SeriesRaces sr ON sr.SeriesId = h.SeriesId
    JOIN Scores x ON x.RaceId = sr.RaceId
    JOIN ChangedCodes cc ON cc.SystemId = h.SystemId AND cc.Name = x.Code
    GROUP BY h.SeriesId, cc.Name, cc.Formula, cc.Value
),
SeriesCodes AS (
    SELECT SeriesId, SUM(Scores) AS Scores,
        STRING_AGG(CONCAT(Name, ' ', Formula, ' ' + FORMAT(Value, '0.###'), ' x', Scores), ', ')
            WITHIN GROUP (ORDER BY Name) AS Codes
    FROM CodeCounts
    GROUP BY SeriesId
)
SELECT CASE WHEN h.CalculatorType = 9 THEN 'No' ELSE 'Yes' END AS [In release],
    CASE h.CalculatorType WHEN 8 THEN 'High Point Percentage' WHEN 9 THEN 'Cox-Sprague'
        WHEN 10 THEN 'Top X' WHEN 22 THEN 'Linear High Point' ELSE 'VARC Linear High Point' END AS Calculator,
    cl.Initials AS Club, se.Name AS Season, s.Name AS Series, ss.Name AS ScoringSystem,
    sc.Scores AS CodedScores, sc.Codes,
    (SELECT CAST(MAX(r.Date) AS date) FROM SeriesRaces sr JOIN Races r ON r.Id = sr.RaceId
     WHERE sr.SeriesId = s.Id) AS LastRace,
    s.ResultsLocked, s.Id AS SeriesId
FROM HighPointSeries h
JOIN Series s ON s.Id = h.SeriesId
JOIN Clubs cl ON cl.Id = s.ClubId
JOIN ScoringSystems ss ON ss.Id = h.SystemId
LEFT JOIN Seasons se ON se.Id = s.SeasonId
LEFT JOIN SeriesCodes sc ON sc.SeriesId = h.SeriesId
WHERE sc.SeriesId IS NOT NULL OR h.CalculatorType = 10
ORDER BY [In release] DESC, Calculator, Club, LastRace DESC, Series
OPTION (MAXRECURSION 50);
