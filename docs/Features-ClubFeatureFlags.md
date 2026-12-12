# Club feature flags: piloting features with chosen clubs

New features can be deployed before every club gets them, and piloted with a few clubs. There are
two ways to gate a feature. Both are light, and both are meant to be removed soon after.

## Formats from a scoring system: limit the shared scoring system

HMS, SHRS, team racing and other event formats appear only when a series is scored by a system
with that calculator: the heats or team pages, buttons and boards all follow from it. So they need
no flag.

- **Pilot:** create the format's shared base system with `IsRestrictedToClubs = 1` in its setup
  script. Then list the pilot clubs in Site Admin > Shared Scoring Systems. Only those clubs are
  offered the system as a parent.
- **Graduate:** untick "restricted" on the same page. There's no code to remove.
- **Not a permission check:** the limit decides what a club is offered, not what its scorers may
  do. A club's own scorer who types the URL of a format's page for one of its series gets it, and
  that's accepted (decided 2026-11-27).

## Other features: `Clubs.Features`

A feature that doesn't come from a scoring system (boat rotation, say) is turned on per club by a
key in `Clubs.Features`: comma-separated keys such as `BoatRotation`.

- **Declare it** in `SailScores.Core/Model/ClubFeature.cs`. `ClubFeature.All` lists every feature
  being piloted, each with a key (letters only), a description and a remove-by date.
- **Check it** with `club.HasFeature(ClubFeature.BoatRotation)`. Controllers already load the club
  (`GetMinimalClub`) where they read club settings, so the check costs no extra query. Unknown keys
  are ignored.
- **Turn it on** for a club, with SQL for now:

  ```sql
  UPDATE Clubs SET Features = CONCAT_WS(',', NULLIF(Features, ''), 'BoatRotation')
  WHERE Initials = 'LHYC';
  ```

  A checkbox list on Site Admin's club page can come with the first feature that needs one.
- **Backups:** `Features` is a site admin setting, like `UseAdvancedFeatures`. It isn't written to
  or restored from club backups, so a backup can't turn a feature on.

## Keeping flags short-lived

- **Gate entry points only:** menus, buttons and controller actions. Tables, migrations and
  scoring ship to every club, keyed by their data, so removing a flag only touches a few lines.
- **Help pages are unlisted, not gated.** Help pages are site-wide and readable without signing
  in, so there's no club to check. A piloted feature's help page ships as a normal page under
  `Pages/Help/`, but it's left out of `_HelpNav.cshtml` and `Help/Index.cshtml` and has
  `<meta name="robots" content="noindex,nofollow" />`. Link to it only from the feature's own UI,
  which is already gated. The page isn't secret, so its link can be emailed to pilot clubs. For a
  short addition to an existing help page, hold the text back until the feature graduates.
  With the first such page, have it set `ViewData["PilotFeature"] = ClubFeature.BoatRotation`
  and let `_HelpLayout` add the `noindex` tag when that's set. Then deleting the feature's entry
  makes the compiler point at the help page too.
- **Every feature has a remove-by date.** `ClubFeatureTests` fails once a date passes. Then
  graduate the feature, drop it, or move the date on purpose.
- **To graduate a feature:**
  1. Delete its entry from `ClubFeature.All`. The compiler then lists every check.
  2. Remove those checks.
  3. List its help page, if it has one: add it to `_HelpNav.cshtml` and `Help/Index.cshtml`, and
     remove its `noindex` tag.
  4. Optionally strip the key from `Clubs.Features`. Leftover keys do nothing.
- **Merge early.** Gated features can go to `main` as each phase is reviewed, instead of waiting
  on long-lived branches.

## History

`Clubs.UseExperimentalFeatures` (a single on/off column) gated the Club Settings layout trial in
October and November 2026 (#508). Nothing read it after that trial, and it was replaced by
`Clubs.Features` (migration `ReplaceExperimentalFlagWithClubFeatures`). Its old values were
dropped, so no feature starts out on for the trial clubs.
