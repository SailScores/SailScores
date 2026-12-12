-- Creates the sitewide HMS 2022 base scoring system (CalculatorType 19): the MYA Heat Management
-- System 2022 v2 for radio sailing events run in heats.
-- Safe to run more than once: skipped when it exists.
--
-- It starts restricted while HMS is piloted (docs/Features-ClubFeatureFlags.md): only clubs listed in
-- Site Admin > Shared Scoring Systems can use it. Set @PilotClubInitials to give a club access now,
-- or leave it NULL and add clubs there. Untick "restricted" there to open it to every club.
-- Rules, clause map and differences from the MYA workbook: docs/ScoringSystems/Hms2022.md.
--
-- Discards (HMS 1.6): 1 after 4 races, 2 after 8, 3 after 16 and one more for every further 8.
-- The pattern below covers 96 races (the MYA workbook takes 41).
--
-- Promote count: 4 (schedules A4 and B4); each race can change it.
--
-- Score codes: the codes HMS 2.3 and 3.3(b) name, with their flags copied from the sitewide
-- Appendix A base system that scores by A5.2 (its DNS scores SER+), and the HMS formulas:
--   DNF, NSC, RET, OCS, DNS   HEAT+ 1      (2.4; 3.4(a), (b))
--   DNC                       HEAT+ LOW 1  (2.4; 3.4(a), (d))
--   UFD, BFD, DSQ, DNE        EVT+ 1       (2.4; 3.4(c), (d))
--   WDN                       EVT+ 1       withdrawn from those scheduled to sail (1.3)
--   RDG (MAN), RDGAve (AVE), RDGAveP (AVE P), TIE: redress and ties at the line; HMS leaves
--   Race 1 out of the averages (1.8(c)).
-- DNE and BFD aren't discardable, as in the Appendix A base system (BFD: open question 3 in
-- the doc). Penalty codes (ZFP, SCP, DPI) aren't copied: HMS doesn't place them.

SET XACT_ABORT ON;

DECLARE @PilotClubInitials NVARCHAR(50) = NULL;  -- optional: a club to give access now

DECLARE @PilotClubId UNIQUEIDENTIFIER = (
    SELECT [Id] FROM [Clubs] WHERE [Initials] = @PilotClubInitials);

IF @PilotClubInitials IS NOT NULL AND @PilotClubId IS NULL
    THROW 50002, 'Set @PilotClubInitials to the initials of an existing club, or to NULL.', 1;

BEGIN TRANSACTION;

DECLARE @SystemId UNIQUEIDENTIFIER = '0753ebbd-2fd9-4331-b058-e73eaf07b25c';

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
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 19)
BEGIN
    INSERT INTO [ScoringSystems]
        ([Id], [ClubId], [Name], [DiscardPattern], [ParentSystemId], [ParticipationPercent],
         [IsSiteDefault], [CalculatorType], [DiscardMethod], [Settings], [IsRestrictedToClubs])
    VALUES
        (@SystemId, NULL, 'HMS 2022',
         '0,0,0,1,1,1,1,2,2,2,2,2,2,2,2,3,3,3,3,3,3,3,3,4,4,4,4,4,4,4,4,5,5,5,5,5,5,5,5,6,6,6,6,6,6,6,6,7,7,7,7,7,7,7,7,8,8,8,8,8,8,8,8,9,9,9,9,9,9,9,9,10,10,10,10,10,10,10,10,11,11,11,11,11,11,11,11,12,12,12,12,12,12,12,12,13',
         NULL, NULL, 0, 19, NULL, '{"PromoteCount":4}', 1);

    IF @PilotClubId IS NOT NULL
        INSERT INTO [ScoringSystemClubAccess] ([ScoringSystemId], [ClubId]) VALUES (@SystemId, @PilotClubId);

    DECLARE @Formulas TABLE ([Name] NVARCHAR(20), [Formula] NVARCHAR(20), [FormulaValue] INT);
    INSERT INTO @Formulas VALUES
        ('DNF', 'HEAT+', 1), ('NSC', 'HEAT+', 1), ('RET', 'HEAT+', 1), ('OCS', 'HEAT+', 1),
        ('DNS', 'HEAT+', 1), ('DNC', 'HEAT+ LOW', 1),
        ('UFD', 'EVT+', 1), ('BFD', 'EVT+', 1), ('DSQ', 'EVT+', 1), ('DNE', 'EVT+', 1),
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

    -- WDN: scored like DSQ, but the boat isn't scheduled to sail, came to no start and is
    -- recorded in the lowest heat (HMS 1.3).
    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started], [FormulaValue],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    VALUES
        (NEWID(), 'WDN', 'Withdrawn from those scheduled to sail', 0, 1, 0, 1, 1.000, 1, 0, 0,
         'EVT+', NULL, NULL, NULL, @SystemId);

    -- RDGAveP: redress, the average of the races before this one (the workbook's RDGave).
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

    IF (SELECT COUNT(*) FROM [ScoreCodes] WHERE [ScoringSystemId] = @SystemId) <> 15
        THROW 50001, 'Expected 15 HMS 2022 score codes; the Appendix A source system is missing some.', 1;
END

COMMIT;
