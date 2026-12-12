-- Creates the sitewide Team Racing (Appendix D) base scoring system (CalculatorType 20): team
-- racing under RRS Appendix D, races between two teams.
-- Safe to run more than once: skipped when it exists.
--
-- It starts restricted while team racing is piloted (docs/Features-ClubFeatureFlags.md): only clubs
-- listed in Site Admin > Shared Scoring Systems can use it. Set @PilotClubInitials to give a club
-- access now, or leave it NULL and add clubs there. Untick "restricted" there to open it to every club.
-- Design and rules: docs/Features-EventFormats-Teams.md.
--
-- Boats per team: 3 (a 3v3); clubs make a child system for 2v2 or 4v4. Boats that don't finish
-- score twice this, the number of boats entitled to race (D3.1(a)).
--
-- Score codes, all with the TR+ formula (the boat's place when the code keeps it, otherwise the
-- boats entitled to race, plus the Formula Value):
--   DNC, DNS, DNF, RET, DSQ   boats entitled to race (D3.1(a)). They adjust other scores (don't
--                             hold a place), so the boats behind a boat retired after finishing
--                             move up (D3.1(e)).
--   OCS                       her place + 10: OCS without returning or retiring (D3.1(b))
--   NSC                       her place + 6: finished without sailing the course (D3.1(c))
--   PEN                       her place + 6: a protest committee penalty (D3.3(b))
--   OCS, NSC and PEN keep the boat's place and don't adjust other scores.
-- Nothing is discarded: teams are ranked by race wins (D4.3), not boats' totals.

SET XACT_ABORT ON;

DECLARE @PilotClubInitials NVARCHAR(50) = NULL;  -- optional: a club to give access now

DECLARE @PilotClubId UNIQUEIDENTIFIER = (
    SELECT [Id] FROM [Clubs] WHERE [Initials] = @PilotClubInitials);

IF @PilotClubInitials IS NOT NULL AND @PilotClubId IS NULL
    THROW 50002, 'Set @PilotClubInitials to the initials of an existing club, or to NULL.', 1;

BEGIN TRANSACTION;

DECLARE @SystemId UNIQUEIDENTIFIER = '37d45f6e-a122-4184-a7cb-8c65970e1a4c';

IF NOT EXISTS (
    SELECT 1 FROM [ScoringSystems]
    WHERE [ClubId] IS NULL AND [ParentSystemId] IS NULL AND [CalculatorType] = 20)
BEGIN
    INSERT INTO [ScoringSystems]
        ([Id], [ClubId], [Name], [DiscardPattern], [ParentSystemId], [ParticipationPercent],
         [IsSiteDefault], [CalculatorType], [DiscardMethod], [Settings], [IsRestrictedToClubs])
    VALUES
        (@SystemId, NULL, 'Team Racing (Appendix D)', '0', NULL, NULL, 0, 20, NULL,
         '{"BoatsPerTeam":3}', 1);

    IF @PilotClubId IS NOT NULL
        INSERT INTO [ScoringSystemClubAccess] ([ScoringSystemId], [ClubId]) VALUES (@SystemId, @PilotClubId);

    DECLARE @Codes TABLE (
        [Name] NVARCHAR(20), [Description] NVARCHAR(1000), [PreserveResult] BIT,
        [AdjustOtherScores] BIT, [CameToStart] BIT, [Started] BIT, [Finished] BIT,
        [FormulaValue] INT);
    INSERT INTO @Codes VALUES
        ('DNC', 'Did not come to the starting area', 0, 1, 0, 0, 0, 0),
        ('DNS', 'Did not start', 0, 1, 1, 0, 0, 0),
        ('DNF', 'Did not finish', 0, 1, 1, 1, 0, 0),
        ('RET', 'Retired; boats behind a boat retired after finishing move up', 0, 1, 1, 1, 0, 0),
        ('DSQ', 'Disqualified', 0, 1, 1, 1, 0, 0),
        ('OCS', 'On the course side and didn''t return or retire: place + 10', 1, 0, 1, 1, 1, 10),
        ('NSC', 'Finished without sailing the course: place + 6', 1, 0, 1, 1, 1, 6),
        ('PEN', 'Protest committee penalty: place + 6', 1, 0, 1, 1, 1, 6);

    INSERT INTO [ScoreCodes]
        ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started], [FormulaValue],
         [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
         [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
    SELECT NEWID(), c.[Name], c.[Description], c.[PreserveResult], 0, c.[Started], c.[FormulaValue],
        CAST(c.[FormulaValue] AS DECIMAL(18, 3)), c.[AdjustOtherScores], c.[CameToStart], c.[Finished],
        'TR+', NULL, NULL, NULL, @SystemId
    FROM @Codes c;

    IF (SELECT COUNT(*) FROM [ScoreCodes] WHERE [ScoringSystemId] = @SystemId) <> 8
        THROW 50001, 'Expected 8 Team Racing (Appendix D) score codes.', 1;
END

COMMIT;
