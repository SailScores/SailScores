// The Share menu's "Embed on a website" dialog (Views/Shared/_EmbedDialog): writes the HTML a
// club pastes into its own page, and shows the embedded page as a preview.

(() => {
    const found = document.getElementById("embed-dialog");
    if (!found) {
        return;
    }
    const dialog: HTMLElement = found;
    const field = <T extends HTMLElement | null>(id: string) => document.getElementById(id) as T;
    // Only a series page offers the series list.
    const show = field<HTMLSelectElement | null>("embed-show");
    const fleet = field<HTMLSelectElement | null>("embed-fleet");
    const filter = field<HTMLSelectElement | null>("embed-filter");
    const colors = field<HTMLSelectElement>("embed-colors");
    const height = field<HTMLInputElement>("embed-height");
    const code = field<HTMLTextAreaElement>("embed-code");
    const preview = dialog.querySelector<HTMLIFrameElement>("[data-embed-preview]");
    const data = dialog.dataset;

    const escapeAttribute = (text: string) => text
        .replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;").replace(/>/g, "&gt;");

    function embedUrl(): URL {
        const isList = show?.value === "list";
        const url = new URL((isList ? data.embedList : data.embedPage) ?? "");
        if (isList) {
            url.searchParams.set("season", "current");
            if (fleet?.value) {
                url.searchParams.set("fleet", fleet.value);
            }
            if (filter?.value) {
                url.searchParams.set("show", filter.value);
            }
        }
        url.searchParams.set("embed", "1");
        return url;
    }

    function update(): void {
        const isList = show?.value === "list";
        dialog.querySelectorAll("[data-embed-list-option]")
            .forEach(option => option.classList.toggle("d-none", !isList));

        const url = embedUrl();
        const title = isList ? data.embedListTitle : data.embedPageTitle;
        const pixels = Math.min(Math.max(Math.round(Number(height.value)) || 600, 200), 5000);
        // display:block lines it up with the text: WordPress themes center blocks by their margins.
        code.value = `<iframe src="${escapeAttribute(url.href)}" title="${escapeAttribute(title ?? "")}"`
            + ` width="100%" height="${pixels}" style="border:0;display:block;color-scheme:${colors.value}"></iframe>\n`
            + `<script async src="${escapeAttribute(data.embedBase ?? "")}/embed.js"></script>`;

        if (preview) {
            preview.style.colorScheme = colors.value;
            // On this page's own host, which can differ from the preferred one in the code.
            const previewUrl = url.pathname + url.search;
            if (preview.getAttribute("src") !== previewUrl) {
                preview.src = previewUrl;
            }
        }
    }

    // The preview only loads when the dialog opens.
    dialog.addEventListener("show.bs.modal", update);
    [show, fleet, filter, colors, height].forEach(input => input?.addEventListener("change", update));
    height.addEventListener("input", update);
})();
