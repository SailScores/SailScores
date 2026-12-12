#!/usr/bin/env bash
# Drives SailScores.Web locally on Windows (Git Bash) against the SailScoreSql Docker container.
# Run from the repo (or worktree) root:  bash .claude/skills/run-sailscores/driver.sh <command> [args]
#
# Commands:
#   db [--refresh]        Copy the local "SailScores" database to a per-branch scratch database.
#   migrate               Apply EF migrations to the scratch database.
#   build                 dotnet build + npm ci (first time) + npm run build (gulp: CSS and TypeScript).
#   start                 Launch the app in the background on $PORT and wait until it answers.
#   stop                  Stop SailScores.Web processes started from this checkout.
#   status                Show database, port, whether the app answers, and its processes.
#   get PATH              curl a path; prints headers, then the body.
#   shot PATH OUT [dark] [phone] [full]
#                         Screenshot a page in headless Edge. Light theme unless "dark";
#                         "phone" emulates a Pixel 7 (412px); "full" captures the whole page.
#   sql "QUERY"           Run a query against the scratch database.
#
# Environment overrides: PORT (5010), DB (sailscores_<branch>), SRC_DB (SailScores), SA_PASSWORD.
set -euo pipefail

ROOT="$(git rev-parse --show-toplevel)"
PORT="${PORT:-5010}"
SRC_DB="${SRC_DB:-SailScores}"
SA_PASSWORD="${SA_PASSWORD:-P@ssw0rd}"   # Same dev password as SailScores.Web/appsettings.json.
BRANCH="$(git -C "$ROOT" rev-parse --abbrev-ref HEAD)"
DB="${DB:-sailscores_$(echo "$BRANCH" | tr -c 'A-Za-z0-9\n' '_' | tr 'A-Z' 'a-z')}"
CONN="Server=localhost;Database=$DB;User Id=sa;password=$SA_PASSWORD;MultipleActiveResultSets=true;TrustServerCertificate=True;"
LOG="$ROOT/SailScores.Web/bin/run-sailscores.log"   # bin/ is gitignored.
BASE="http://localhost:$PORT"
PLAYWRIGHT="$ROOT/SailScores.Test.Playwright/bin/Debug/net10.0/playwright.ps1"

sqlcmd() {
  # MSYS_NO_PATHCONV stops Git Bash rewriting /opt/... into a Windows path.
  MSYS_NO_PATHCONV=1 docker exec SailScoreSql /opt/mssql-tools18/bin/sqlcmd \
    -C -S localhost -U sa -P "$SA_PASSWORD" -b "$@"
}

app_up() {
  [[ "$(curl -s -o /dev/null -w '%{http_code}' "$BASE/" || true)" = "200" ]]
}

# SailScores.Web.exe processes built from this checkout. netstat and Get-NetTCPConnection both
# return incomplete socket lists on this machine, so processes are found by path, not by port.
app_pids() {
  local rootwin
  rootwin="$(cygpath -w "$ROOT")"
  ROOTWIN="$rootwin" pwsh -NoProfile -Command '
    Get-Process SailScores.Web -ErrorAction SilentlyContinue |
      Where-Object { $_.Path -like ($env:ROOTWIN + "\*") } |
      ForEach-Object { $_.Id }
    exit 0  # Get-Process finding nothing would otherwise exit 1 and trip set -e.' | tr -d '\r'
}

case "${1:-}" in
  db)
    exists=$(sqlcmd -h -1 -W -Q "SET NOCOUNT ON; SELECT COUNT(*) FROM sys.databases WHERE name='$DB'")
    if [[ "$exists" = "1" && "${2:-}" != "--refresh" ]]; then
      echo "$DB already exists (use 'db --refresh' to recopy from $SRC_DB)"; exit 0
    fi
    bak="/var/opt/mssql/data/$DB.bak"
    files=$(sqlcmd -h -1 -W -s '|' -Q "SET NOCOUNT ON; SELECT name, type_desc FROM sys.master_files WHERE database_id = DB_ID('$SRC_DB')")
    data=$(echo "$files" | awk -F'|' '$2 ~ /ROWS/ {print $1; exit}')
    logf=$(echo "$files" | awk -F'|' '$2 ~ /LOG/ {print $1; exit}')
    sqlcmd -Q "BACKUP DATABASE [$SRC_DB] TO DISK='$bak' WITH COPY_ONLY, INIT"
    if [[ "$exists" = "1" ]]; then
      sqlcmd -Q "ALTER DATABASE [$DB] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$DB]"
    fi
    sqlcmd -Q "RESTORE DATABASE [$DB] FROM DISK='$bak' WITH MOVE '$data' TO '/var/opt/mssql/data/$DB.mdf', MOVE '$logf' TO '/var/opt/mssql/data/${DB}_log.ldf'"
    MSYS_NO_PATHCONV=1 docker exec SailScoreSql rm -f "$bak"
    echo "Restored $SRC_DB as $DB"
    ;;
  migrate)
    cd "$ROOT"
    dotnet ef database update --project SailScores.Database --startup-project SailScores.Web \
      --context SailScoresContext --connection "$CONN"
    ;;
  build)
    # npm ci first: dotnet build compiles the TypeScript, which needs the types in node_modules.
    cd "$ROOT/SailScores.Web"
    # No package here needs its install scripts.
    [[ -d node_modules ]] || npm ci --ignore-scripts
    cd "$ROOT"
    dotnet build SailScores.Web/SailScores.Web.csproj
    cd SailScores.Web
    npm run build
    ;;
  start)
    if app_up; then echo "Something already answers at $BASE; run 'stop' first"; exit 1; fi
    if [[ -n "$(app_pids)" ]]; then echo "SailScores.Web from this checkout is already running; run 'stop' first"; exit 1; fi
    cd "$ROOT"
    ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="$BASE" ConnectionStrings__DefaultConnection="$CONN" \
      nohup dotnet run --project SailScores.Web --no-launch-profile --no-build > "$LOG" 2>&1 &
    for _ in $(seq 1 90); do
      if app_up; then echo "Up at $BASE (db $DB, log $LOG)"; exit 0; fi
      sleep 2
    done
    echo "App did not answer in 180s; last log lines:"; tail -30 "$LOG"; exit 1
    ;;
  stop)
    pids=$(app_pids)
    if [[ -z "$pids" ]]; then echo "SailScores.Web from this checkout is not running"; exit 0; fi
    # Ending the app also ends the "dotnet run" that started it.
    for pid in $pids; do taskkill //PID "$pid" //F > /dev/null && echo "Stopped PID $pid"; done
    ;;
  status)
    echo "branch $BRANCH  db $DB"
    if app_up; then echo "$BASE answers"; else echo "$BASE does not answer"; fi
    pids=$(app_pids); echo "processes from this checkout: ${pids:-none}"
    ;;
  get)
    curl -s -i "$BASE$2"
    ;;
  shot)
    url="$BASE$2"; out="$3"; shift 3
    # Uses the Playwright CLI bundled with the test project, driving the installed Edge.
    # (Plain "msedge --headless --screenshot" can't go below a 496px viewport, and follows the
    # Windows theme.) Light theme is forced unless "dark" is asked for.
    args=(--channel msedge --color-scheme light --viewport-size "1280,1600")
    for opt in "$@"; do
      case "$opt" in
        dark) args[3]=dark ;;
        phone) args=("${args[@]:0:4}" --device "Pixel 7") ;;
        full) args+=(--full-page) ;;
        *) echo "Unknown shot option: $opt (use dark, phone or full)"; exit 1 ;;
      esac
    done
    if [[ ! -f "$PLAYWRIGHT" ]]; then
      dotnet build "$ROOT/SailScores.Test.Playwright/SailScores.Test.Playwright.csproj" > /dev/null
    fi
    pwsh -NoProfile -File "$(cygpath -w "$PLAYWRIGHT")" screenshot "${args[@]}" "$url" \
      "$(cygpath -w "$(realpath -m "$out")")" > /dev/null
    ls -l "$out"
    ;;
  sql)
    sqlcmd -d "$DB" -W -Q "$2"
    ;;
  *)
    sed -n '2,18p' "$0"; exit 1
    ;;
esac
