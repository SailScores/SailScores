-- BFD (disqualification under rule 30.4) can be excluded from a boat's series score, like most
-- codes. A boat that sails in a restarted or resailed race after a black flag disqualification
-- (the last sentence of rule 30.4) can't have it excluded: the scorer records DNE for that.
--
-- Changes BFD in the sitewide base systems, where it wasn't discardable. VARC 2026 already
-- discards it. Club systems that define their own BFD keep theirs; clubs listed in @KeepBfdClubs get
-- their own (below).
--
-- One-time release script; safe to run more than once. Results change when each series is next
-- scored, where a BFD is a boat's worst score and the series excludes one.

SET XACT_ABORT ON;

-- Initials of the clubs that keep BFD non-discardable. Set before running, one row per club; for
-- none, delete the INSERT.
DECLARE @KeepBfdClubs TABLE ([Initials] NVARCHAR(50) NOT NULL);
INSERT INTO @KeepBfdClubs ([Initials]) VALUES (N'SET-ME');

IF EXISTS (SELECT 1 FROM @KeepBfdClubs WHERE [Initials] = N'SET-ME')
    THROW 50000, 'Set the clubs in @KeepBfdClubs before running this script.', 1;

BEGIN TRANSACTION;

UPDATE sc
SET sc.[Discardable] = 1
FROM [ScoreCodes] sc
INNER JOIN [ScoringSystems] ss ON ss.[Id] = sc.[ScoringSystemId]
WHERE ss.[ClubId] IS NULL AND sc.[Name] = 'BFD' AND sc.[Discardable] = 0;

-- The listed clubs keep BFD non-discardable: each club system built on a sitewide base gets its own
-- BFD, copied from the base with Discardable off. Their other systems are built on these and
-- inherit it.
INSERT INTO [ScoreCodes]
    ([Id], [Name], [Description], [PreserveResult], [Discardable], [Started],
     [FormulaValue_Decimal], [AdjustOtherScores], [CameToStart], [Finished], [Formula], [ScoreLike],
     [CountAsParticipation], [IncludeInAverage], [ScoringSystemId])
SELECT NEWID(), src.[Name], src.[Description], src.[PreserveResult], 0, src.[Started],
    src.[FormulaValue_Decimal], src.[AdjustOtherScores], src.[CameToStart], src.[Finished], src.[Formula],
    src.[ScoreLike], src.[CountAsParticipation], src.[IncludeInAverage], ss.[Id]
FROM [ScoringSystems] ss
INNER JOIN [Clubs] c ON c.[Id] = ss.[ClubId]
INNER JOIN [ScoringSystems] base ON base.[Id] = ss.[ParentSystemId] AND base.[ClubId] IS NULL
INNER JOIN [ScoreCodes] src ON src.[ScoringSystemId] = base.[Id] AND src.[Name] = 'BFD'
WHERE c.[Initials] IN (SELECT [Initials] FROM @KeepBfdClubs)
    AND NOT EXISTS (
        SELECT 1 FROM [ScoreCodes] existing
        WHERE existing.[ScoringSystemId] = ss.[Id] AND existing.[Name] = 'BFD');

COMMIT;
