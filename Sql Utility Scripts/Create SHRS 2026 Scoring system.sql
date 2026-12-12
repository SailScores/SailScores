-- Creates the sitewide SHRS 2026 base scoring system (CalculatorType 21): the Simple Heat Racing
-- System, version 2026-1 (Anzam), for events run in heats with a Qualifying and a Final Series.
-- Safe to run more than once: skipped when it exists.
--
-- It starts restricted while SHRS is piloted (docs/Features-ClubFeatureFlags.md): only clubs listed
-- in Site Admin > Shared Scoring Systems can use it. Set @PilotClubInitials to give a club access
-- now, or leave it NULL and add clubs there. Untick "restricted" there to open it to every club.
-- Rules, clause map and decisions: docs/ScoringSystems/Shrs2026.md.
--
-- Discards (SHRS 5.4), in each series: 1 after 4 races, 2 after 8, one more for every further 8.
-- The pattern below covers 96 races. The calculator applies it to the Qualifying Series and to
-- each finals fleet on its own.
--
-- Score codes: the codes SHRS 3.1(iii) and 5.3 name, with their flags copied from the sitewide
-- Appendix A base system that scores by A5.2 (its DNS scores SER+), every one scoring the
-- largest heat + 1 (5.2):
--   DNF, RET, NSC, OCS, DNS, DNC, UFD, BFD, DSQ, DNE   HEAT+ 1
--   RDG (MAN), RDGAve (AVE), RDGAveP (AVE P), TIE: redress and ties at the line.
-- Withdrawn boats are recorded RET or DNC (decision 2 in the doc), so there's no WTH code.
-- DNE and BFD aren't discardable, as in the Appendix A base system. Penalty codes (ZFP, SCP,
-- DPI) aren't copied, as for HMS.

SET XACT_ABORT ON;

DECLARE @PilotClubInitials NVARCHAR(50) = NULL;  -- optional: a club to give access now

DECLARE @PilotClubId UNIQUEIDENTIFIER = (
    SELECT [Id] FROM [Clubs] WHERE [Initials] = @PilotClubInitials);

IF @PilotClubInitials IS NOT NULL AND @PilotClubId IS NULL
    THROW 50002, 'Set @PilotClubInitials to the initials of an existing club, or to NULL.', 1;

BEGIN TRANSACTION;

DECLARE @SystemId UNIQUEIDENTIFIER = '7b7c876b-e0a4-44a1-9b8f-4293ce05b830';

DECLARE @SourceSystemId UNIQUEIDENTIFIER = (
    SELECT TOP 1 ss.[Id] FROM [ScoringSystems] ss
    WHERE ss.[ClubId] IS NULL AND ss.[ParentSystemId] IS NULL AND ss.[CalculatorType] = 1
        AND EXISTS (
            SELECT 1 FROM [ScoreCodes] sc
            WHERE sc.[ScoringSystemId] = ss.[Id] AND sc.[Name] = 'DNS' AND sc.[Formula] = 'SER+')
    ORDER BY ss.[Name]);

IF @SourceSystemId IS NULL
    THROW 50000, 'No sitewide Appendix A base system (CalculatorType 1) scoring DNS as SER+ found.', 1;

IF NOT EXISTS (
    SELECT 1 FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 21)
BEGIN
    INSERT INTO [ScoringSystems]
        ([Id], [ClubId], [Name], [DiscardPattern], [ParentSystemId], [ParticipationPercent],
         [IsSiteDefault], [CalculatorType], [DiscardMethod], [Settings], [IsRestrictedToClubs])
    VALUES
        (@SystemId, NULL, 'SHRS 2026-1',
         '0,0,0,1,1,1,1,2,2,2,2,2,2,2,2,3,3,3,3,3,3,3,3,4,4,4,4,4,4,4,4,5,5,5,5,5,5,5,5,6,6,6,6,6,6,6,6,7,7,7,7,7,7,7,7,8,8,8,8,8,8,8,8,9,9,9,9,9,9,9,9,10,10,10,10,10,10,10,10,11,11,11,11,11,11,11,11,12,12,12,12,12,12,12,12,13',
         NULL, NULL, 0, 21, NULL, NULL, 1);

    IF @PilotClubId IS NOT NULL
        INSERT INTO [ScoringSystemClubAccess] ([ScoringSystemId], [ClubId]) VALUES (@SystemId, @PilotClubId);

    DECLARE @Formulas TABLE ([Name] NVARCHAR(20), [Formula] NVARCHAR(20), [FormulaValue] INT);
    INSERT INTO @Formulas VALUES
        ('DNF', 'HEAT+', 1), ('RET', 'HEAT+', 1), ('NSC', 'HEAT+', 1), ('OCS', 'HEAT+', 1),
        ('DNS', 'HEAT+', 1), ('DNC', 'HEAT+', 1), ('UFD', 'HEAT+', 1), ('BFD', 'HEAT+', 1),
        ('DSQ', 'HEAT+', 1), ('DNE', 'HEAT+', 1),
        ('RDG', NULL, NULL), ('RDGAve', NULL, NULL), ('TIE', NULL, NULL);

    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started], [FormulaValue],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    SELECT NEWID(), sc.[Name], sc.[Description], sc.[PreserveResult], sc.[Discardable], sc.[Started],
        COALESCE(f.[FormulaValue], sc.[FormulaValue]),
        COALESCE(CAST(f.[FormulaValue] AS DECIMAL(18, 3)), sc.[FormulaValue_Decimal]),
        sc.[AdjustOtherScores], sc.[CameToStart], sc.[Finished],
        COALESCE(f.[Formula], sc.[Formula]), sc.[ScoreLike], sc.[CountAsParticipation],
        sc.[IncludeInAverage], @SystemId
    FROM [ScoreCodes] sc
    INNER JOIN @Formulas f ON f.[Name] = sc.[Name]
    WHERE sc.[ScoringSystemId] = @SourceSystemId;

    -- RDGAveP: redress, the average of the races before this one.
    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started], [FormulaValue],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    SELECT NEWID(), 'RDGAveP', 'Redress: average of previous races', sc.[PreserveResult],
        sc.[Discardable], sc.[Started], sc.[FormulaValue], sc.[FormulaValue_Decimal],
        sc.[AdjustOtherScores], sc.[CameToStart], sc.[Finished], 'AVE P', NULL,
        sc.[CountAsParticipation], sc.[IncludeInAverage], @SystemId
    FROM [ScoreCodes] sc
    WHERE sc.[ScoringSystemId] = @SourceSystemId AND sc.[Name] = 'RDGAve';

    IF (SELECT COUNT(*) FROM [ScoreCodes] WHERE [ScoringSystemId] = @SystemId) <> 14
        THROW 50001, 'Expected 14 SHRS 2026 score codes; the Appendix A source system is missing some.', 1;
END

COMMIT;
