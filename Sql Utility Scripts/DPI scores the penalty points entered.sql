-- DPI (discretionary penalty) scores the boat's place plus the penalty points the scorer enters
-- (formula PLC+; nothing added when none are entered), instead of the place plus 20% of the DNF
-- score (PLC%). The protest committee decides the size of a discretionary penalty, so the
-- scorer enters it. In high point systems PLC+ takes the points off instead.
--
--   - Changes DPI in the sitewide base systems that score it PLC%. VARC 2026 and VARC 2026
--     Shorthanded score DPI as DNC (the club's decision) and keep it. Club systems that define
--     their own DPI keep theirs.
--   - Adds DPI to the HMS 2022 and SHRS 2026 base systems, with the flags of the Appendix A
--     base system's DPI: the boat keeps its place, plus the points entered.
--
-- One-time release script; safe to run more than once. Needs the release with the PLC+ formula:
-- run it after that release is deployed. Results change when each series is next scored.

SET XACT_ABORT ON;

BEGIN TRANSACTION;

UPDATE sc
SET sc.[Formula] = 'PLC+', sc.[FormulaValue_Decimal] = NULL
FROM [ScoreCodes] sc
INNER JOIN [ScoringSystems] ss ON ss.[Id] = sc.[ScoringSystemId]
WHERE ss.[ClubId] IS NULL AND sc.[Name] = 'DPI' AND sc.[Formula] = 'PLC%';

DECLARE @SourceSystemId UNIQUEIDENTIFIER = (
    SELECT TOP 1 ss.[Id] FROM [ScoringSystems] ss
    WHERE ss.[ClubId] IS NULL AND ss.[ParentSystemId] IS NULL AND ss.[CalculatorType] = 1
        AND EXISTS (
            SELECT 1 FROM [ScoreCodes] sc
            WHERE sc.[ScoringSystemId] = ss.[Id] AND sc.[Name] = 'DNS' AND sc.[Formula] = 'SER+')
    ORDER BY ss.[Name]);

IF NOT EXISTS (
    SELECT 1 FROM [ScoreCodes]
    WHERE [ScoringSystemId] = @SourceSystemId AND [Name] = 'DPI' AND [Formula] = 'PLC+')
    THROW 50000, 'No sitewide Appendix A base system (CalculatorType 1) with DPI scored PLC+ found.', 1;

-- HMS 2022 (CalculatorType 19) and SHRS 2026 (21) base systems, when they exist.
INSERT INTO [ScoreCodes]
    ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started],
     [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
     [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
SELECT NEWID(), src.[Name], src.[Description], src.[PreserveResult], src.[Discardable], src.[Started],
    NULL, src.[AdjustOtherScores], src.[CameToStart], src.[Finished], 'PLC+', NULL,
    src.[CountAsParticipation], src.[IncludeInAverage], target.[Id]
FROM [ScoringSystems] target
CROSS JOIN [ScoreCodes] src
WHERE target.[ClubId] IS NULL AND target.[ParentSystemId] IS NULL AND target.[CalculatorType] IN (19, 21)
    AND src.[ScoringSystemId] = @SourceSystemId AND src.[Name] = 'DPI'
    AND NOT EXISTS (
        SELECT 1 FROM [ScoreCodes] existing
        WHERE existing.[ScoringSystemId] = target.[Id] AND existing.[Name] = 'DPI');

COMMIT;
