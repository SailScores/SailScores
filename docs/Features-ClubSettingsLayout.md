# Club Settings and Scorekeeping layout

Club administration is split across two pages. This layout was trialed with a few clubs behind
`Clubs.UseExperimentalFeatures` in October and November 2026, then given to every club (#508).

## The two pages

- **Club Settings** (`Admin/Edit`, club admins only) has the club settings form, then lists of classes,
  seasons, scoring systems, handicap systems and scorekeepers below it. Those lists are outside the form,
  so they don't use its Save button. Handicap systems show only while Enable Handicap Scoring is ticked.
- **Scorekeeping** (`Admin/Index`, the page once called Club Admin) has a Club Settings panel for club
  admins, with links to the lists above (handicap systems only when handicap scoring is on). Then come
  buttons for New Race, Races, Competitors and Reports, and tabs for Series, Fleets and Regattas.
  The open tab is kept in the address (`#series`, `#fleets`, `#regattas`), and the old section
  fragments still open the right tab. Old fragments for the moved sections (`#classes`,
  `#handicapsystems` and so on) go to Club Settings.
- The club home page's editing buttons are ordered New Race, Manage Competitors, Scorekeeping,
  Club Settings, Reports. Club Settings shows only to club admins.
- Regatta pages have a Club Settings button for club admins, since a regatta may need a new scoring
  system or results view.

After creating, editing or deleting a class, season, scoring system, handicap system or scorekeeper,
and from those pages' Cancel and Back buttons, users go to `Admin/Edit` with the matching section
fragment.

## Settled

- Names: "Scorekeeping" and "Club Settings". "Club Setup" was considered and set aside, since the page
  has much that gets revisited after setup.
- Fleets stay on Scorekeeping.
- Handicap systems are on Club Settings, next to scoring systems. Ratings stay on classes and
  competitors.

## Still open

- [ ] Consider whether the `/[club]/admin` address should change to match the new name. Old links and
      bookmarks would need a redirect.
- [x] `UseExperimentalFeatures` was replaced by `Clubs.Features`, and the trial clubs' values were
      dropped (see [Features-ClubFeatureFlags.md](Features-ClubFeatureFlags.md)).
