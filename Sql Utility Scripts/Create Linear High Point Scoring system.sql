-- Creates the sitewide Linear High Point base scoring system.
-- Score codes are copied from the sitewide Top X High Point base system (CalculatorType 10).
-- Safe to run more than once: an existing Linear High Point base system is left in place.
-- Club systems inherit the calculator and may override scores to count and optional settings.
-- The small-fleet reduction and Boat of the Year scoring are in VARC Linear High Point (CalculatorType 23), restricted to clubs.

SET XACT_ABORT ON;
BEGIN TRANSACTION;

DECLARE @SystemId UNIQUEIDENTIFIER = '0b877fad-4bdb-4768-b998-197f41dd512d';
DECLARE @SourceSystemId UNIQUEIDENTIFIER = (
    SELECT TOP 1 [Id] FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 10
    ORDER BY [Name]);

IF @SourceSystemId IS NULL
    THROW 50000, 'No sitewide "Top X High Point" base system (CalculatorType 10) found.', 1;

IF NOT EXISTS (
    SELECT 1 FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 22)
BEGIN
    INSERT INTO [ScoringSystems]
        ([Id], [ClubId], [Name], [DiscardPattern], [ParentSystemId], [ParticipationPercent],
         [IsSiteDefault], [CalculatorType], [DiscardMethod], [Settings], [IsRestrictedToClubs])
    VALUES
        (@SystemId, NULL, 'Linear High Point', '0', NULL, NULL, 0, 22, 0,
         '{"ScoresToCount":3,"MinimumStarters":2,"MinimumScore":40,'
         + '"LinearPointStep":1}', 0);

    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    SELECT NEWID(), sc.[Name], sc.[Description], sc.[PreserveResult], sc.[Discardable], sc.[Started],
        sc.[FormulaValue_Decimal], sc.[AdjustOtherScores], sc.[CameToStart],
        sc.[Finished], sc.[Formula], sc.[ScoreLike], sc.[CountAsParticipation], sc.[IncludeInAverage], @SystemId
    FROM [ScoreCodes] sc
    WHERE sc.[ScoringSystemId] = @SourceSystemId;

    -- Missing results and the two no-start codes default to zero.
    UPDATE [ScoreCodes]
    SET [Formula] = 'FIX', [FormulaValue_Decimal] = 0,
        [PreserveResult] = 0, [AdjustOtherScores] = 1,
        [Started] = 0, [CameToStart] = 0, [Finished] = 0
    WHERE [ScoringSystemId] = @SystemId AND [Name] IN ('DNC', 'DNS');

    -- These score the minimum score, whatever Top X scores them.
    UPDATE [ScoreCodes]
    SET [Formula] = 'FIX', [FormulaValue_Decimal] = 0
    WHERE [ScoringSystemId] = @SystemId AND [Name] IN ('BFD', 'DNE', 'DSQ', 'OCS', 'UFD');

    -- DNF scores one place behind the boats that came to the start, as RET does.
    UPDATE [ScoreCodes]
    SET [Formula] = 'CTS+', [FormulaValue_Decimal] = 1
    WHERE [ScoringSystemId] = @SystemId AND [Name] = 'DNF';
END;

COMMIT;
