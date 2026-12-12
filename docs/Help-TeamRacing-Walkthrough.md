# Team racing: an end-to-end walkthrough

> **Draft (2026-12-01).** Written for scorekeepers, to become a page in the site's Help section
> (`SailScores.Web/Pages/Help`). For now it's also the overview for reviewing the feature: it walks
> through every team racing screen in the order a scorer meets them. Notes for the review pass
> are in quoted blocks like this one; drop them for the Help page. The design and decisions are in
> [Features-EventFormats-Teams.md](Features-EventFormats-Teams.md).

SailScores scores team racing under the Racing Rules of Sailing, Appendix D. Two teams sail each
race, usually three boats a side (a "3v3"). Each boat scores their finishing place, each team's
points are added, and the team with the lower total wins the race. Teams are then ranked by the
races they've won.

A team racing event is a regatta. You set up its teams once. For each race, you say which two
teams sailed and enter the finishing order, as for any race. SailScores works out who won each
race, the standings, the tie-breaks and a team-against-team grid.

## Before you start

- **The scoring system.** Your club must have a scoring system based on the shared **Team Racing (Appendix D)** scoring
  system. While team racing is being piloted, a club can use it only once SailScores has given
  the club access, so ask for access first.
  
  > Site admins grant access in Site Admin > Shared Scoring Systems. The system is created by
  > `Sql Utility Scripts/Create Team Racing Appendix D Scoring system.sql`.
- **Boats per team.** Team scoring defaults to 3v3. If you need to score 2v2 or 4v4, make sure your club has a scoring system set for the appropriate team size. Club Settings => Scoring Systems.
- **A season** must exist for the regatta's dates, as for any regatta.

## 1. Create the regatta

1. On the Scorekeeping page, open the **Regattas** tab and click **New Regatta**.
2. Give its name and dates, and choose your club's previously created Team scoring system for regatta scoring.
3. SailScores adds the regatta's **one fleet**, named "{season} {regatta} Teams" and shown as
   **Teams** on the regatta's page. Click **Edit Fleet** under it to add all the boats in the
   event.

The event's first **stage** is usually its round robin. Name it on the Team Racing page, under
Stages, such as "Round Robin 1"; or skip that, and the fleet's series made when the first race is
entered becomes the first stage. Later rounds, such as a final, are added as more stages
(section 7).

**Competitors are boats' crews.** Add one competitor for each boat and crew, with the sail
number the race committee will call. A few things to know:

- A team can have more boats than sail in a race, such as four boats for a 3v3. Any three of them can
  sail.
- A boat belongs to one team in a regatta. A substitute who sails for two teams needs to be  entered as two
  competitors.
- In club events where boats are swapped between teams, add a competitor for each crew rather
  than each hull.
  
  > Boat rotation, where the boats move between teams flight by flight, is a separate feature for
  > later.

## 2. Set up the teams

On the regatta's page, click **Team Racing** under the fleet's name (up top, until the regatta
has a fleet). The button shows only for a regatta scored as team racing.

1. Click **Add team** for each team, usually in seed or draw order. A team's place in the list
   is its seed.
2. Give it a **name** ("Royal Thames") and, if you like, a **short name** ("RTYC"). The short
   name is used on race cards and grids.
3. Tick its **boats** from the regatta's competitors. A boat that's already on another team is
   greyed out, with that team's name beside it.

The Team Racing page lists each team's boats. It warns when a team has fewer boats than a race needs,
and lists any competitors that aren't on a team yet under **On no team**. A team can't be
deleted while it sails in a race.

## 3. Plan the races (optional)

You can enter races one at a time as they're sailed (section 4). To have SailScores draw up a
round robin first, click **Suggest a round robin** on the Team Racing page.

- **Stage**: the series the races go in. Before the regatta has one, the page asks for the first
  stage's name instead, such as "Round Robin 1".
- **Fleet** and **date**: where and when the races are scheduled.
- **Round robins**: how many times each team sails each other team. A second round robin swaps
  port and starboard. When the stage already has round robins between these teams (day one's,
  or those it carries forward), the suggestion carries on from them: it's numbered after them,
  and each pair swaps sides from before. The page says how many it found.
- **Races at once**: how many races make up a flight, all sailed at the same time. It defaults
  to half the teams, so that every team sails in every flight.
- **First flight**: the number of the first flight, when some have been sailed already.
- **Seed the teams from**: an earlier stage, by default the one sailed most recently. Its
  standings show on the page, and the teams are listed in their order with their places, so
  you can tick the top teams for a final. Choose Nothing for the teams' own order.
- **Teams**: the teams in the round robin, in seed order.

Click **Suggest** to see the plan:

- each flight's races, port team first;
- for each team, how many races it sails on port and on starboard, and how often it sails twice
  in a row.

Sides are shared evenly. A team sails in two flights in a row only when there's no other way to
fill a flight. Change any choice and click **Suggest** again to compare.

**Create these races** adds the races to the stage as scheduled races, each with its two teams
and flight. They show on the results page as "To sail", ready for results. The plan is only a
suggestion: you can change, add or delete races afterwards as usual.

To score them, open a race's pencil and enter its results. **Save & Next** saves it and opens
the next race to sail. New Race points to a scheduled race when you choose its two teams.

> The suggestion ignores races already in the stage, and says how many there are.

## 4. Enter a race's results

To enter a race, either:

- click the **pencil** on a scheduled race's card on the results page, or
- click **Next Race** under the fleet on the regatta's page, or on the Team Racing page, for
  the next scheduled race, or **New Race** from its menu (just New Race when nothing is
  scheduled). A stage's own page has the same button, for that stage's races.

The race form has a **Teams** section above the results:

- **Stage**: shown only for a new race when the regatta has more than one stage. It starts at
  the stage you came from, or the latest one. An existing race's stage is on the form's Series
  list instead.
- **Port** and **Starboard**: the two teams. Once both are chosen, the quick-add buttons show only
  their boats, in sail number order, each with its team. The finishing order then shows each
  boat's place, or its code, in its team's column. You can still type a boat from another team, and the form warns you. The ⇄
  button between them swaps the two teams, such as when a race was entered with the sides the
  wrong way round. Save to keep the change: the race is rescored, and the boats' finishes stay.
- **Flight**: the flight the race was sailed in. A new race starts with the previous race's
  flight. Races in a flight are numbered in the order entered: race 3.2 is the second race of
  flight 3.

Then enter the boats in finishing order, with codes for those that didn't finish, as for any
race. Saving takes you back to where you started, such as the regatta's page.

**How boats score (D3.1):**

| Result | Points |
|---|---|
| Finished | Her finishing place |
| DNC, DNS, DNF, RET, DSQ | The number of boats in the race (6 in a 3v3). Boats behind a boat retired after finishing move up a place. |
| OCS (didn't return) | Her place + 10 |
| NSC (finished without sailing the course) | Her place + 6 |
| PEN (protest committee penalty) | Her place + 6 |

**How a race is decided (D3.4):** each team's points are added, and the lower total wins. If the
totals are equal, the team that didn't have first place wins.

A few cases are handled for you:

- **A boat on neither team** (entered by mistake, or a boat from another team) doesn't count. The
  team boats behind her move up a place. She's shown on the race card, greyed, with no points.
- **A race nobody finished** doesn't count. The card asks for it to be resailed or its results
  corrected. Its resail takes its place in the round robin.
- **A race without teams** doesn't count. Scorers see a warning listing such races, with links
  to edit them.

## 5. Read the results

The results show on the regatta's page, and on each stage's series page. The regatta's page
shows each stage's standings and notes, with its grids and race cards in sections that open with
a click. On a stage's own page those sections are open. Each stage has the following sections.

**Standings.**

| Column | Meaning |
|---|---|
| Rank | "=" when a tie couldn't be broken from the results (it's for a sail-off or a game of chance). |
| Sailed | Races sailed. |
| Wins | Races won, after any deducted wins, shown beside it as "(−0.5)". |
| Won | The percentage of races won. |
| Points, Average | Total and average points per race (hidden on phones). |

**Notes under the standings** explain the ranking in a line or two, such as "In progress.
Counts complete round robins." Hover over a note for its rule.

- **What it's ranked on.** While a stage is in progress, only complete round robins count, where
  every team has sailed every other team. Until one is complete, the standings use every race
  sailed so far, and say so. A completed stage uses the 80% rule (section 8).
- **Wins or percentage.** Teams are ranked by races won. When they haven't sailed the same number
  of races, they're ranked by the percentage won instead (D4.3(a)), and the note says so.
- **Tie-breaks**, only when there's a tie, with the step used and each team's value (D4.4),
  such as "Tie for 1st, on races won between them: Cedar Lake 100%, Harbor Point 0%":
  1. the percentage of races won between the tied teams;
  2. their average points in those races;
  3. the winner of the last race between two teams still tied;
  4. average points against common opponents.
- **Round-robin progress**, such as "Round robin 2: 4 of 6 sailed, counts once complete".
- **Races carried forward** from an earlier stage, and **race wins deducted**, when there are any
  (section 8).

**Team against team.** A grid shows each row team's wins out of the races sailed against the
column team ("2/3"), as its corner says ("Wins ↓ against →"). Pointing at a cell says it in
full. When a round robin in progress isn't counted yet, there are two grids:

- **Complete round robins**: the races the ranking counts.
- **All races sailed**: including round robins still in progress.

**Competitors.** The regatta page's Competitors tab lists each team's boats under the team's name,
then any boats on no team. Before the teams are set up, it lists every boat. Team racing has no
Chart tab.

**Races.** A card for each race, labeled by flight ("Race 3.2"):

- the two teams, the winner in bold;
- each team's short name with a small dot for its side, P (red) for port and S (green) for
  starboard, and its total under it, the winner's in bold;
- the boats in finishing order, each boat's points in its team's column (port, then starboard),
  with any code beside them ("OCS 14").

A race tied on points says which team won it without first place.

The **Races for** buttons at the top of the races section show one team's races, on the
regatta's page and on each stage's page. On a stage's page the address then ends in `?team=`
and the team's short name (`?team=HPT`): copy it to send a team straight to its races.

Races still to sail say "To sail" in their title, with the two teams below it. Scorers get a pencil on each card to edit the race.

## 6. Common formats

| Format | How to set it up |
|---|---|
| Single round robin | One stage. Suggest a round robin with 1 round robin. |
| Double round robin | One stage. Suggest 2 round robins: sides swap in the second. |
| Round robin, then a final four | Add a stage "Final four" (section 7). Suggest a round robin in it for the top four teams. To count the round-robin races between those four, set it to carry forward from the round robin (section 8). |
| Round robin, then a best-of-three final | Add a stage "Final". Suggest a round robin with the top two teams and 3 round robins: 3 races, sides alternating. Delete the races that aren't needed once a team has won two. |
| Petit-final for third | The same, as another stage ("Third place") with the third and fourth teams. |
| Gold and silver groups | A stage for each group, after the first round robin. Each can carry forward from the first round robin; only races between teams in the same group come across. |

> Knockout matches (first to N wins), the petit-final as a placing, and one overall ranking across
> stages aren't built. Until they are, each round is its own stage with only the races actually
> needed, and each stage has its own standings.

## 7. Add a later round as a stage

On the Team Racing page, under **Stages**, click **Add a stage**. Give it a name such as "Final
four" and, if you like, the stage it carries forward from and its order on the results page.
SailScores creates a new series of the regatta for it, with the same fleet, scoring system and
teams.

- New races go into the stage you choose on the race form.
- The regatta's page shows every stage that has races, each with its own standings, grids and
  race cards. The stage sailed most recently comes first, unless you number the stages
  (section 8).
- Suggest a round robin works for any stage: choose the stage and the teams in it.

A stage's teams are the teams that sail, or are scheduled to sail, one of its races.

## 8. Stage settings

On the Team Racing page, each stage has a **Settings** link. The stage list also says which stages are
completed, which carry results forward, how many penalties each has, and each one's place on the
results page.

**Stage name.** The name shown on the regatta's page, such as "Round robin" or "Final". The first
stage starts with the fleet's name, so rename it here. Names needn't be unique, and the stage's
web address doesn't change, so links to it keep working.

**The stage is completed.** Tick this when the stage has ended. From then on, a round robin
counts when at least 80% of its races were sailed (RRS D4.3(b)). One with fewer is used only to
break ties between teams that all sailed each other in it. If no round robin reaches 80%, the
standings use every race sailed, and the note says so. While the box isn't ticked, only complete
round robins count.

**Carry forward results from.** Choose this only when the notice of race or sailing
instructions say an earlier stage's results carry forward.

- **What comes across:** the races sailed in the chosen stage between two of this stage's teams.
  They count as this stage's first round robins.
- **How they're shown:** under **Carried forward from …** on the results page.
- **Chains:** if the chosen stage carried races forward itself, those come too.
- **Updates:** a correction in the earlier stage updates this stage's results as well.
- **Loops:** a stage can't carry from a stage that carries from it.

**Order on the results page.** Number the stages to set the order the regatta's page shows them
in: 1 first. Usually that's the final, then the petit-final, the semi-finals and the round robin.
Stages without a number come after those numbered, the one sailed most recently first.

**Race wins deducted.** A protest committee can deduct half a race win or more from a team (RRS
D3.3(a)). Choose the team, the wins deducted and the race and reason ("Race 3.2: rule 14,
damage"), and click **Deduct**.

- The standings show the wins after the deduction, with the deduction beside them.
- A note lists each penalty.
- Deducted wins aren't given to another team.
- A penalty applies to its stage only. **Remove** takes it off.

## 9. Good to know

- **Saving a race** updates its stage's results straight away, and those of any stage carrying
  results forward from it.
- **Deleting a team** isn't possible while it sails in a race. Change or delete those races
  first.
- **Deleting a stage**, with the trash button by its name on the Team Racing page, is only
  possible while it has no races, scheduled ones included.
- **Deleting the regatta** deletes its teams. Its races stay, as ordinary races.
- **Club backups** include the teams, each race's teams, stage settings and penalties.

> Not built yet, in rough order: knockout matches and an overall event ranking; boat rotation; a
> Swiss league. The presentation of results is due a review pass of its own.

## Rules reference

| Rule | What SailScores does |
|---|---|
| D3.1 | Scores each boat: her place, or the number of boats in the race, plus 10 (OCS) or 6 (NSC, PEN). |
| D3.3(a) | Race wins deducted from a team, on the stage's settings. |
| D3.4 | Decides each race by the lower total, then by who didn't have first place. |
| D4.3(a) | Ranks by race wins, or by the percentage won when teams sailed different numbers of races. |
| D4.3(b) | For a completed stage, counts round robins with at least 80% of their races sailed. |
| D4.3 | Carries an earlier stage's results forward when a stage is set to. |
| D4.4 | Breaks ties with the races between the tied teams, then common opponents. |
