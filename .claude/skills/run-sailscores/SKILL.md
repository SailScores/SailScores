---
name: run-sailscores
description: Run, start, launch, stop, or screenshot the SailScores web app locally (Windows, Git Bash) against the SailScoreSql Docker database; fetch pages with curl, take light/dark/phone screenshots, apply a branch's migrations to a scratch database copy. Use to confirm a change works in the real app, not just tests.
---

# Run SailScores.Web

SailScores.Web is an ASP.NET Core MVC site. Agents drive it with
`.claude/skills/run-sailscores/driver.sh`, a Bash script for Git Bash on Windows. It copies
the database, builds, starts the app in the background, and then uses `curl` for pages and
the test project's bundled Playwright CLI for screenshots. Run every command from the repo
(or worktree) root. Paths here are relative to it.

## Prerequisites

The script expects these on the developer's Windows machine:

- Docker Desktop running the `SailScoreSql` container (SQL Server, `sa` / `P@ssw0rd`, the
  same as `SailScores.Web/appsettings.json`) with a populated `SailScores` database.
- .NET SDK with the `dotnet-ef` tool, Node/npm, PowerShell 7 (`pwsh`), Microsoft Edge.

## First run in a checkout

```bash
D=.claude/skills/run-sailscores/driver.sh
bash $D db        # copies SailScores -> sailscores_<branch>, e.g. sailscores_social_sharing
bash $D migrate   # applies this branch's EF migrations to that copy only
bash $D build     # npm ci (once) + dotnet build + npm run build (gulp: CSS + TypeScript)
bash $D start     # background launch on http://localhost:5010, waits until it answers
```

The copy keeps your main `SailScores` database untouched by the branch's migrations and
test edits. Running `db` again reuses the copy, and `db --refresh` recopies it.

## Drive it (agent path)

```bash
bash $D status                                       # answering? which processes?
bash $D get /LHYC/2026/mc-season-champ | head -20    # status line, headers, start of the body
bash $D shot /LHYC/2026/mc-season-champ out.png               # desktop 1280x1600, light
bash $D shot /LHYC/2026/mc-season-champ out.png dark phone    # Pixel 7 viewport, dark
bash $D sql "SELECT Initials, Name FROM Clubs WHERE Initials IN ('LHYC','LSC')"
bash $D stop
```

- Save screenshots to the scratchpad, then **open the PNG and look at it**. `full` adds a
  whole-page capture.
- The app log is `SailScores.Web/bin/run-sailscores.log`.
- After changing C# code: `stop`, `dotnet build SailScores.Web/SailScores.Web.csproj`, `start`.
  After changing SCSS or `Scripts/*.ts`: run `build` again, and there's no need to restart.
- `PORT`, `DB`, `SRC_DB` and `SA_PASSWORD` environment variables override the defaults.
- Useful real pages in the local data: `/LHYC`, `/LHYC/2026/mc-season-champ`, and
  `/LSC/2026/ilca4` (Chinese names).

## Run (human path)

Run the `SailScores.Web` profile from Visual Studio (https://localhost:5001). It uses
the `sailscores` database from `appsettings.json` and runs the gulp tasks through Task
Runner Explorer.

## Tests

```bash
dotnet test --project SailScores.Test.Unit/SailScores.Test.Unit.csproj
dotnet test --project SailScores.Test.Unit/SailScores.Test.Unit.csproj -- --filter-class "*SeriesControllerTests"
```

## Gotchas

- **`dotnet build` and `dotnet run` don't run gulp.** Only Visual Studio's Task Runner
  reads the gulpfile bindings. Without `npm run build`, pages have no site CSS or compiled
  TypeScript. `wwwroot/js` and `custom.css` are gitignored, so a fresh worktree has none.
- **A running app locks `bin/`.** Then `dotnet build` fails with MSB3027 "file is locked by
  SailScores.Web (PID)", and `migrate` just says "Build failed". Run `stop` first.
  `stop` only kills processes whose exe is under *this* checkout, so other worktrees'
  apps survive.
- **Finding the app by port isn't reliable here.** `netstat -ano` and
  `Get-NetTCPConnection` both came back missing the listening socket at random. The script
  finds the app by exe path and checks whether it's up with `curl`.
- **Plain headless Edge makes bad screenshots.** `msedge --headless --screenshot` won't
  go below a 496px viewport, so "phone" shots were really 496px wide with the navbar toggle
  cut off. It also follows the Windows theme, so "light" shots came out dark. The script
  uses `playwright.ps1 screenshot --channel msedge --color-scheme ... --device "Pixel 7"`
  from `SailScores.Test.Playwright/bin`, and builds that project if needed.
- **Playwright devices.** `--device "iPhone 13"` picks WebKit, and
  `--channel msedge` then fails with `Unsupported webkit channel "msedge"`. Use a Chromium
  device such as Pixel 7.
- **Docker paths in Git Bash.** Git Bash rewrites `/opt/...` into a Windows path, so
  `docker exec ... sqlcmd` needs `MSYS_NO_PATHCONV=1`. The script sets it.
- **Minified HTML.** Attributes in page source are often unquoted (`name=description`), so
  allow for optional quotes when grepping it.

## Troubleshooting

| Symptom | Fix |
|---|---|
| `start` says something already answers | `bash $D status`, then `bash $D stop`. If another worktree's app is on 5010, use `PORT=5011 bash $D start` (and the same `PORT` for later commands). |
| `migrate`: "Build failed. Use dotnet build to see the errors." | The app is running and locking `bin/`. Run `stop`, then try again. |
| Unstyled page in a screenshot | Run `bash $D build` (gulp output is missing). |
| `Unsupported webkit channel "msedge"` | You used a WebKit device. Use `phone` (Pixel 7). |
