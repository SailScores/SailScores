// Loaded by pages in embed mode (?embed=1): shown in an iframe on a club's website. Keeps
// embed mode as visitors follow links, and tells the club's page how tall this page is, so
// embedHost.ts can size the iframe. Works without cookies or storage, which may be blocked.
//
// WordPress shows a pasted link in a sandboxed iframe and sizes it with its own script,
// wp-embed.js. It puts a secret in the first page's address and obeys messages that carry it.

(() => {
    // Links resolve against the page's <base>, which can be a different host than location.
    const base = new URL(document.baseURI);
    // Same-site addresses that can't be shown in a frame, or are downloads.
    const opensOutside = /(^\/(account|identity)(\/|$))|(\/export[a-z]*(\/|$))/i;

    // Kept in the frame's name, which lasts as visitors follow links.
    const secretName = "sailscores-wp-";
    const secretInAddress = /[?&]secret=([a-z0-9]+)/i.exec(window.location.hash)?.[1];
    if (window.parent !== window && secretInAddress) {
        window.name = secretName + secretInAddress;
    }
    const wordPressSecret = window.parent !== window && window.name.startsWith(secretName)
        ? window.name.substring(secretName.length) : "";
    const sendToWordPress = (message: string, value: string | number) =>
        window.parent.postMessage({ message, value, secret: wordPressSecret }, "*");
    // A sandboxed frame can't open a new tab, but WordPress opens SailScores addresses in place
    // of the club's page. Links to other websites do nothing there.
    const opensInPlace = wordPressSecret !== "" && window.origin === "null";

    // Changed on click, not on load: links added later work too, and opening a link in a new
    // tab (Ctrl+click) gets the full page.
    document.addEventListener("click", event => {
        const link = (event.target as Element | null)?.closest?.<HTMLAnchorElement>("a[href]");
        if (!link || event.button !== 0 || event.ctrlKey || event.metaKey || event.shiftKey) {
            return;
        }
        const url = new URL(link.href, base);
        const opensTab = link.target === "_blank" || url.pathname === "/" || opensOutside.test(url.pathname);
        if (opensInPlace && opensTab && url.origin === base.origin) {
            event.preventDefault();
            sendToWordPress("link", url.href);
            return;
        }
        if (link.target === "_blank") {
            return;
        }
        if (url.protocol !== "http:" && url.protocol !== "https:") {
            return;
        }
        if (url.origin !== base.origin || url.pathname === "/" || opensOutside.test(url.pathname)) {
            link.target = "_blank";
            link.rel = "noopener";
            return;
        }
        const samePage = url.pathname === base.pathname && url.search === base.search;
        if (!(samePage && link.href.includes("#"))) {
            url.searchParams.set("embed", "1");
            link.href = url.href;
        }
    }, true);

    // The fleet board's display mode fits itself to the frame, so the frame must not follow it.
    if (window.parent === window || document.querySelector(".fleet-board-display")) {
        return;
    }
    const sendHeight = () => {
        // A sideways scrollbar, for a table wider than the frame, takes room at the bottom.
        const scrollbar = window.innerHeight - document.documentElement.clientHeight;
        const height = Math.ceil(document.body.getBoundingClientRect().height) + scrollbar;
        // Any site may embed this page, and a height isn't private.
        window.parent.postMessage({ type: "sailscores:height", height }, "*");
        if (wordPressSecret) {
            // WordPress stops at 1000 pixels. A page that has been taller keeps its scrollbar:
            // hiding it again changes the height, and the two could alternate without end.
            const root = document.documentElement.style;
            if (height > 1000) {
                root.overflowY = "scroll";
            } else if (root.overflowY !== "scroll") {
                root.overflowY = "hidden";
            }
            sendToWordPress("height", height);
        }
    };
    new ResizeObserver(sendHeight).observe(document.body);
    window.addEventListener("load", sendHeight);
    window.addEventListener("message", event => {
        if (event.source !== window.parent) {
            return;
        }
        // WordPress says "ready" if its script loaded after this page.
        if (event.data?.type === "sailscores:getHeight" || event.data?.message === "ready") {
            sendHeight();
        } else if (event.data?.type === "sailscores:sized") {
            // Otherwise, a scrollbar that shows for a moment narrows the page, which changes its
            // height and so the frame's, and the two can keep changing each other forever.
            document.documentElement.style.overflowY = event.data.fits ? "hidden" : "";
        }
    });
})();
