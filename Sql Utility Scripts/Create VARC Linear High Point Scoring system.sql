-- Creates the sitewide VARC Linear High Point base scoring system (CalculatorType 23).
-- It scores like Linear High Point (CalculatorType 22) and adds "Reduce small-fleet
-- scores" and "Normalize division championships for BOTY", for a Boat of the Year summary over
-- division championships. Score codes are copied from the sitewide Linear High Point base system,
-- so run "Create Linear High Point Scoring system.sql" first.
-- Safe to run more than once: an existing VARC Linear High Point base system is left in place.
--
-- The new system starts restricted: only the club named in @AccessClubInitials can use it.
-- Set it before running (VARC, or a test club). To open it to more clubs later, add them in
-- Site Admin > Shared Scoring Systems.

SET XACT_ABORT ON;

DECLARE @AccessClubInitials NVARCHAR(50) = N'SET-ME';  -- the one club allowed to use the new system

DECLARE @AccessClubId UNIQUEIDENTIFIER = (
    SELECT [Id] FROM [Clubs] WHERE [Initials] = @AccessClubInitials);

IF @AccessClubId IS NULL
    THROW 50000, 'Set @AccessClubInitials to the initials of an existing club.', 1;

BEGIN TRANSACTION;

DECLARE @SystemId UNIQUEIDENTIFIER = '4e17f25c-b230-4460-926c-13c520a3e97c';
DECLARE @SourceSystemId UNIQUEIDENTIFIER = (
    SELECT TOP 1 [Id] FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 22
    ORDER BY [Name]);

IF @SourceSystemId IS NULL
    THROW 50000, 'No sitewide "Linear High Point" base system (CalculatorType 22) found.', 1;

IF NOT EXISTS (
    SELECT 1 FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 23)
BEGIN
    INSERT INTO [ScoringSystems]
        ([Id], [ClubId], [Name], [DiscardPattern], [ParentSystemId], [ParticipationPercent],
         [IsSiteDefault], [CalculatorType], [DiscardMethod], [Settings], [IsRestrictedToClubs])
    VALUES
        (@SystemId, NULL, 'VARC Linear High Point', '0', NULL, NULL, 0, 23, 0,
         '{"ScoresToCount":3,"MinimumStarters":2,"MinimumScore":40,'
         + '"LinearPointStep":1,"ReduceForSmallFleets":true,"NormalizeDivisionChampionships":false}', 1);

    INSERT INTO [ScoringSystemClubAccess] ([ScoringSystemId], [ClubId])
    VALUES (@SystemId, @AccessClubId);

    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    SELECT NEWID(), sc.[Name], sc.[Description], sc.[PreserveResult], sc.[Discardable], sc.[Started],
        sc.[FormulaValue_Decimal], sc.[AdjustOtherScores], sc.[CameToStart],
        sc.[Finished], sc.[Formula], sc.[ScoreLike], sc.[CountAsParticipation], sc.[IncludeInAverage], @SystemId
    FROM [ScoreCodes] sc
    WHERE sc.[ScoringSystemId] = @SourceSystemId;
END;

COMMIT;
