-- Changes to high point systems:
--
--   - Top X High Point (CalculatorType 10): the number of scores to count moves from
--     ParticipationPercent to the ScoresToCount setting, for the sitewide base system and every
--     club system built on it. ParticipationPercent is then cleared, so a child system still
--     inherits its parent's number.
--   - Top X High Point base system: BFD, DNE, DNF, DNS, DSQ, OCS and UFD score CTS+ 1, one place
--     behind the boats that came to the start. They were FIX 0, which Top X ignored to score one
--     place behind the last starter; now it scores codes by their formula. Club systems that
--     define their own codes keep theirs.
--   - Linear High Point (22) and VARC Linear High Point (23) base systems: DNF scores CTS+ 1,
--     one place behind the boats that came to the start, as RET does. It was FIX 0, which scored
--     the minimum score. Club systems that define their own DNF keep theirs.
--
-- One-time release script; safe to run more than once. Run it right after deploying the release
-- that reads ScoresToCount for Top X: until then, a Top X series scored with the new release
-- counts every score, and scores codes such as DNF 0. Results change when each series is next scored.

SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;

BEGIN TRANSACTION;

WITH TopX AS (
    SELECT [Id] FROM [ScoringSystems]
    WHERE [ParentSystemId] IS NULL AND [CalculatorType] = 10
    UNION ALL
    SELECT child.[Id] FROM [ScoringSystems] child
    INNER JOIN TopX parent ON child.[ParentSystemId] = parent.[Id])
UPDATE ss
SET ss.[Settings] = JSON_MODIFY(COALESCE(NULLIF(ss.[Settings], ''), '{}'), '$.ScoresToCount',
        CAST(ss.[ParticipationPercent] AS INT)),
    ss.[ParticipationPercent] = NULL
FROM [ScoringSystems] ss
INNER JOIN TopX ON TopX.[Id] = ss.[Id]
WHERE ss.[ParticipationPercent] >= 1
    AND JSON_VALUE(COALESCE(NULLIF(ss.[Settings], ''), '{}'), '$.ScoresToCount') IS NULL;

UPDATE sc
SET sc.[Formula] = 'CTS+', sc.[FormulaValue_Decimal] = 1
FROM [ScoreCodes] sc
INNER JOIN [ScoringSystems] ss ON ss.[Id] = sc.[ScoringSystemId]
WHERE ss.[ClubId] IS NULL AND ss.[ParentSystemId] IS NULL AND ss.[CalculatorType] = 10
    AND sc.[Name] IN ('BFD', 'DNE', 'DNF', 'DNS', 'DSQ', 'OCS', 'UFD')
    AND sc.[Formula] = 'FIX' AND sc.[FormulaValue_Decimal] = 0;

UPDATE sc
SET sc.[Formula] = 'CTS+', sc.[FormulaValue_Decimal] = 1
FROM [ScoreCodes] sc
INNER JOIN [ScoringSystems] ss ON ss.[Id] = sc.[ScoringSystemId]
WHERE ss.[ClubId] IS NULL AND ss.[ParentSystemId] IS NULL AND ss.[CalculatorType] IN (22, 23)
    AND sc.[Name] = 'DNF' AND sc.[Formula] = 'FIX';

COMMIT;
