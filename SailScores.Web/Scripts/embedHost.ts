// Served as /embed.js, for club websites to load beside their SailScores iframes: sizes each
// iframe to the height its page reports (embed.ts). Club sites keep this address in their
// pages, so don't move it, and keep it working with embed codes already in use.

(() => {
    const script = document.currentScript as HTMLScriptElement | null;
    if (!script) {
        return;
    }
    const siteOf = (url: string) => {
        try {
            return new URL(url).hostname.replace(/^www\./, "");
        } catch {
            return "";
        }
    };
    const sailScores = siteOf(script.src);
    const frames = () => Array.from(document.querySelectorAll("iframe"))
        .filter(frame => siteOf(frame.src) === sailScores);

    window.addEventListener("message", event => {
        const height = event.data?.type === "sailscores:height" ? Number(event.data.height) : 0;
        if (!(height > 0)) {
            return;
        }
        // Matched by window, not event.origin, which is "null" for a sandboxed frame.
        const frame = frames().find(f => f.contentWindow === event.source);
        if (frame) {
            // The iframe's own border and padding, which are inside its height with border-box.
            const extra = getComputedStyle(frame).boxSizing === "border-box"
                ? frame.offsetHeight - frame.clientHeight : 0;
            // From oEmbed: a link that shows until the results load.
            const link = frame.previousElementSibling;
            if (link instanceof HTMLElement && link.matches("blockquote.wp-embedded-content")) {
                link.style.display = "none";
            }
            frame.style.height = `${Math.min(height, 20000) + extra}px`;
            // The page needs no scrollbar once it fits. It doesn't when the site limits the height.
            frame.contentWindow?.postMessage(
                { type: "sailscores:sized", fits: frame.clientHeight >= height }, "*");
        }
    });

    // Pages that loaded before this script have already reported: ask again.
    const ask = () => frames().forEach(frame =>
        frame.contentWindow?.postMessage({ type: "sailscores:getHeight" }, "*"));
    ask();
    document.addEventListener("DOMContentLoaded", ask);
})();
