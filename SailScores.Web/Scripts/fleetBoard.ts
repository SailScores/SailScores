// The fleet board (Views/RaceSet/Board): refetches the board's contents every few seconds while
// the page is visible, and at once when it becomes visible again. The server answers 304 when
// nothing changed (ETag), so an idle board costs little. In display mode (a shared screen left
// running), it also keeps the screen awake and offers full screen, and a board that hasn't
// updated for a while says so plainly.

type WakeLockNavigator = Navigator & { wakeLock?: { request(type: "screen"): Promise<unknown> } };

(() => {
    const board = document.getElementById("fleetBoard");
    const content = document.getElementById("fleetBoardContent");
    const boardStatus = document.getElementById("fleetBoardStatus");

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
            date.toLocaleTimeString([], { hour: "2-digit", minute: "2-digit", second: "2-digit" });
        const showStatus = (text: string, problem: boolean, stale = false) => {
            boardStatus.textContent = text;
            boardStatus.classList.toggle("text-danger", problem);
            boardStatus.classList.toggle("fleet-board-stale", stale);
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
                    content.innerHTML = await response.text();
                    etag = response.headers.get("ETag") ?? etag;
                } else if (response.status !== 304) {
                    throw new Error(`Status ${response.status}`);
                }
                lastUpdate = new Date();
                showStatus(`Updated ${time(lastUpdate)}`, false);
            } catch {
                if (Date.now() - lastUpdate.getTime() > staleAfterMs) {
                    showStatus(`Not updated since ${time(lastUpdate)}. Check the connection.`, true, true);
                } else {
                    showStatus(`Couldn't refresh at ${time()}. Retrying.`, true);
                }
            } finally {
                window.clearTimeout(timeout);
                busy = false;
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

        showStatus(`Updated ${time(lastUpdate)}`, false);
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
