// The fleet board (Views/RaceSet/Board): refetches the board's contents every few seconds while
// the page is visible, and at once when it becomes visible again. The server answers 304 when
// nothing changed (ETag), so an idle board costs little. A ring beside the time of the last
// refresh fills until the next, and a heat that changed is highlighted for a moment. In display
// mode (a shared screen left running), it also fits every heat to the screen, keeps the screen
// awake and offers full screen, and a board that hasn't refreshed for a while says so plainly.

type WakeLockNavigator = Navigator & { wakeLock?: { request(type: "screen"): Promise<unknown> } };

(() => {
    const board = document.getElementById("fleetBoard");
    const content = document.getElementById("fleetBoardContent");
    const boardStatus = document.getElementById("fleetBoardStatus");
    const refreshInfo = boardStatus?.closest<HTMLElement>(".fleet-board-refresh");
    const ring = refreshInfo?.querySelector<SVGElement>(".fleet-board-ring");

    if (board && content && boardStatus) {
        const url = board.dataset.contentUrl;
        const seconds = Math.max(10, Number(board.dataset.refreshSeconds) || 30);
        const display = board.dataset.display === "true";
        // A few missed refreshes in a row, and the board is out of date.
        const staleAfterMs = Math.max(120, seconds * 4) * 1000;
        let etag: string | null = board.dataset.etag || null;
        let busy = false;
        let lastUpdate = new Date();

        const time = (date: Date = new Date()) =>
            date.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" });
        const showStatus = (text: string, problem: boolean, stale = false) => {
            boardStatus.textContent = text;
            refreshInfo?.classList.toggle("fleet-board-problem", problem);
            boardStatus.classList.toggle("fleet-board-stale", stale);
        };

        // Starts the ring filling again: full when the next refresh is due.
        ring?.style.setProperty("--fleet-board-seconds", `${seconds}s`);
        const restartRing = () => {
            if (ring) {
                ring.classList.remove("fleet-board-counting");
                void ring.getBoundingClientRect();
                ring.classList.add("fleet-board-counting");
            }
        };

        // Each heat's text, by its name, to find the heats a refresh changed.
        const heatTexts = () => new Map(
            Array.from(content.querySelectorAll<HTMLElement>("section[aria-label]"))
                .map((heat): [string, string] => [heat.getAttribute("aria-label") ?? "", heat.textContent?.replace(/\s+/g, " ").trim() ?? ""]));
        const markChanged = (before: Map<string, string>) => {
            heatTexts().forEach((text, name) => {
                if (before.size > 0 && before.get(name) !== text) {
                    content.querySelector<HTMLElement>(`section[aria-label="${CSS.escape(name)}"]`)
                        ?.classList.add("fleet-board-changed");
                }
            });
        };

        // All | Upcoming: offered while the race has heats of both kinds; the choice is remembered.
        const filter = board.querySelector<HTMLElement>("[data-heat-filter]");
        const filterKey = "fleetBoardHeats";
        const readChoice = () => {
            try {
                return window.localStorage.getItem(filterKey) ?? "upcoming";
            } catch {
                return "upcoming";
            }
        };
        let choice = readChoice();
        const applyFilter = () => {
            const hasPast = content.querySelector("[data-heat='past']") !== null;
            const hasUpcoming = content.querySelector("[data-heat='upcoming']") !== null;
            const offered = hasPast && hasUpcoming;
            if (filter) {
                filter.hidden = !offered;
                filter.querySelectorAll<HTMLInputElement>("input").forEach(input => {
                    input.checked = input.value === choice;
                });
            }
            board.classList.toggle("fleet-board-upcoming", offered && choice === "upcoming");
        };
        filter?.addEventListener("change", event => {
            choice = (event.target as HTMLInputElement).value;
            try {
                window.localStorage.setItem(filterKey, choice);
            } catch {
                // Storage blocked: the choice lasts until the page is left.
            }
            applyFilter();
            fitScreen();
        });

        // Display mode: the columns, and the largest type, with which every heat fits the screen.
        const fitScreen = () => {
            const grid = content.querySelector<HTMLElement>(".fleet-board-screen");
            if (!display || !grid) {
                return;
            }
            // The heats shown, and the most lines (boats and notes) in any of them.
            const shown = Array.from(grid.children).filter(heat => (heat as HTMLElement).offsetParent !== null);
            const heats = Math.max(shown.length, 1);
            const lines = Math.max(1, ...shown.map(heat => heat.querySelectorAll("li").length));
            const gap = Number.parseFloat(getComputedStyle(grid).columnGap) || 8;
            const width = grid.clientWidth;
            // Below the grid: notes, the next race's heats; the page's own bottom padding.
            const below = Math.max(0, content.getBoundingClientRect().bottom - grid.getBoundingClientRect().bottom) + 12;
            const height = window.innerHeight - grid.getBoundingClientRect().top - below;
            // A card is about (lines + 2.5) × 1.8 em tall; a column fits about 22 em across.
            let best = { columns: 1, size: 0 };
            for (let columns = 1; columns <= heats; columns++) {
                const gridRows = Math.ceil(heats / columns);
                const byWidth = (width - gap * (columns - 1)) / columns / 22;
                const byHeight = (height - gap * (gridRows - 1)) / gridRows / ((lines + 2.5) * 1.8);
                const size = Math.min(byWidth, byHeight);
                if (size > best.size) {
                    best = { columns, size };
                }
            }
            grid.style.gridTemplateColumns = `repeat(${best.columns}, minmax(0, 1fr))`;
            let size = Math.min(Math.max(best.size, 12), 64);
            grid.style.fontSize = `${size}px`;
            // The estimate is close; shrink until nothing runs off the bottom.
            for (let i = 0; i < 20 && size > 12 && grid.getBoundingClientRect().bottom + below > window.innerHeight; i++) {
                size *= 0.95;
                grid.style.fontSize = `${size}px`;
            }
        };

        const refresh = async () => {
            if (busy || document.visibilityState !== "visible" || !url) {
                return;
            }
            busy = true;
            // A request that stalls (headers or body) is given up after one refresh interval,
            // so the next refresh can try again and a board that stays stale says so.
            const controller = new AbortController();
            const timeout = window.setTimeout(() => controller.abort(), seconds * 1000);
            try {
                const headers: Record<string, string> = {};
                if (etag) {
                    headers["If-None-Match"] = etag;
                }
                const response = await fetch(url, {
                    headers, cache: "no-cache", credentials: "same-origin", signal: controller.signal
                });
                if (response.status === 200) {
                    const before = heatTexts();
                    content.innerHTML = await response.text();
                    etag = response.headers.get("ETag") ?? etag;
                    applyFilter();
                    fitScreen();
                    markChanged(before);
                } else if (response.status !== 304) {
                    throw new Error(`Status ${response.status}`);
                }
                lastUpdate = new Date();
                showStatus(`Refreshed ${time(lastUpdate)}`, false);
            } catch {
                if (Date.now() - lastUpdate.getTime() > staleAfterMs) {
                    showStatus(`Not refreshed since ${time(lastUpdate)}. Check the connection.`, true, true);
                } else {
                    showStatus(`Couldn't refresh at ${time()}. Retrying.`, true);
                }
            } finally {
                window.clearTimeout(timeout);
                busy = false;
                restartRing();
            }
        };

        // The browser releases the lock when the page is hidden, so it's asked for again on return.
        const keepAwake = async () => {
            try {
                await (navigator as WakeLockNavigator).wakeLock?.request("screen");
            } catch {
                // Not allowed (battery saver, say): the screen sleeps as usual.
            }
        };

        showStatus(`Refreshed ${time(lastUpdate)}`, false);
        restartRing();
        applyFilter();
        window.setInterval(refresh, seconds * 1000);
        document.addEventListener("visibilitychange", () => {
            if (document.visibilityState === "visible") {
                void refresh();
                if (display) {
                    void keepAwake();
                }
            }
        });

        if (display) {
            fitScreen();
            let fitting = 0;
            window.addEventListener("resize", () => {
                window.cancelAnimationFrame(fitting);
                fitting = window.requestAnimationFrame(fitScreen);
            });
            void keepAwake();
            const fullScreen = document.querySelector<HTMLButtonElement>("[data-fullscreen]");
            if (fullScreen && document.fullscreenEnabled) {
                const update = () => {
                    fullScreen.hidden = !!document.fullscreenElement;
                };
                fullScreen.addEventListener("click", () => {
                    document.documentElement.requestFullscreen().catch((): void => undefined);
                });
                document.addEventListener("fullscreenchange", update);
                update();
            }
        }
    }
})();
