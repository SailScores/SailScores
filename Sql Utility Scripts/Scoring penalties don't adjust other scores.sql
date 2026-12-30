-- Scoring penalties (PLC% and PLC+ codes: ZFP, SCP, DPI) in the shared scoring systems no longer
-- adjust other scores. RRS 44.3(c): a scoring penalty doesn't change other boats' scores.
--
-- Scoring follows each code's Adjust Other Scores setting, so the setting has to be right. ZFP
-- was set to adjust in seven shared systems (Appendix A For Regatta, Appendix A Regatta pre-2025,
-- the three Appendix A alternatives, PWA Standard and Wawasee 2026), so a boat behind a ZFP moved
-- up a place.
--
-- Run it before the dec-27 code goes live: from dec-27 on, the setting decides for every code.
-- Club systems inherit the codes of their shared base system, so they follow. Club systems with
-- codes of their own are listed but not changed: those are the club's choice.
-- Safe to run more than once. Changes results only when each series is next scored.

SET XACT_ABORT ON;

-- 1. What will change (shared systems), and club codes set the same way (not changed).
SELECT ISNULL(c.Initials, '(shared)') AS Club, ss.Name AS ScoringSystem, sc.Name AS Code,
       sc.Formula, sc.AdjustOtherScores
FROM ScoreCodes sc
JOIN ScoringSystems ss ON ss.Id = sc.ScoringSystemId
LEFT JOIN Clubs c ON c.Id = ss.ClubId
WHERE sc.Formula IN ('PLC%', 'PLC+')
  AND ISNULL(sc.AdjustOtherScores, 1) = 1
ORDER BY CASE WHEN ss.ClubId IS NULL THEN 0 ELSE 1 END, Club, ss.Name, sc.Name;

-- 2. The change.
BEGIN TRANSACTION;

UPDATE sc
SET sc.AdjustOtherScores = 0
FROM ScoreCodes sc
JOIN ScoringSystems ss ON ss.Id = sc.ScoringSystemId
WHERE ss.ClubId IS NULL
  AND sc.Formula IN ('PLC%', 'PLC+')
  AND ISNULL(sc.AdjustOtherScores, 1) = 1;

SELECT @@ROWCOUNT AS SharedCodesChanged;

COMMIT;

-- 3. Check: no shared scoring penalty adjusts other scores.
SELECT COUNT(*) AS SharedPenaltiesStillAdjusting -- 0
FROM ScoreCodes sc
JOIN ScoringSystems ss ON ss.Id = sc.ScoringSystemId
WHERE ss.ClubId IS NULL
  AND sc.Formula IN ('PLC%', 'PLC+')
  AND ISNULL(sc.AdjustOtherScores, 1) = 1;
