// The style guide page (Pages/StyleGuide). The site's dark mode follows the
// prefers-color-scheme media query, so to show both modes at once the samples are copied into
// frames: a frame's prefers-color-scheme follows the color-scheme of the iframe element.
// Wrapped so its names stay out of the global scope shared with the other scripts.
(() => {
    const viewStorageKey = "styleGuideView";
    const playgroundStorageKey = "styleGuidePlayground";
    const defaultPlayground =
        '<button type="button" class="btn btn-primary">Save</button>\n' +
        '<a href="#" class="btn btn-outline-primary">Cancel</a>\n' +
        '<button type="button" class="btn btn-outline-secondary">Copy link</button>\n' +
        '<button type="button" class="btn btn-danger">Delete</button>\n\n' +
        '<div class="alert alert-info mt-3">Try a change here.</div>';

    function readStorage(key: string): string | null {
        try {
            return window.localStorage.getItem(key);
        } catch {
            return null;
        }
    }

    function writeStorage(key: string, value: string): void {
        try {
            window.localStorage.setItem(key, value);
        } catch {
            // Storage is only a convenience; the page works without it.
        }
    }

    function escapeAttribute(value: string): string {
        return value.replace(/&/g, "&amp;").replace(/"/g, "&quot;").replace(/</g, "&lt;");
    }

    // The page's own stylesheets and Bootstrap script, so the frames match the build in use
    // (custom.css in Development, site.min.css elsewhere).
    function frameDocument(bodyHtml: string): string {
        const links = Array.from(document.querySelectorAll<HTMLLinkElement>('link[rel="stylesheet"]'))
            .map(link => `<link rel="stylesheet" href="${escapeAttribute(link.href)}">`)
            .join("");
        const bootstrap = document.querySelector<HTMLScriptElement>('script[src*="bootstrap"]');
        const script = bootstrap ? `<script src="${escapeAttribute(bootstrap.src)}"></script>` : "";
        return '<!DOCTYPE html><html lang="en"><head><meta charset="utf-8">'
            + '<meta name="color-scheme" content="light dark">'
            + links
            + "<style>body{margin:0;padding:1rem;}</style>"
            + `</head><body>${bodyHtml}${script}</body></html>`;
    }

    function toHex(color: string): string {
        const parts = color.match(/[\d.]+/g);
        if (!parts || parts.length < 3) {
            return color;
        }
        if (parts.length === 4 && Number.parseFloat(parts[3]) < 1) {
            return color;
        }
        return "#" + parts.slice(0, 3)
            .map(part => Math.round(Number.parseFloat(part)).toString(16).padStart(2, "0"))
            .join("")
            .toUpperCase();
    }

    function fillSwatchValues(doc: Document, win: Window): void {
        doc.querySelectorAll<HTMLElement>("[data-swatch-value]").forEach(target => {
            const chip = target.closest(".style-guide-swatch")?.querySelector(".style-guide-chip");
            if (chip) {
                target.textContent = toHex(win.getComputedStyle(chip).backgroundColor);
            }
        });
    }

    function initTooltips(doc: Document, win: Window): void {
        const bootstrap = (win as any).bootstrap;
        if (!bootstrap?.Tooltip) {
            return;
        }
        doc.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => new bootstrap.Tooltip(el));
    }

    // Links in the samples are only for show. Left alone, the layout's <base href> sends a bare
    // "#id" to the home page, and in a frame any link would load a page into the frame.
    function stopSampleLinks(root: Document | HTMLElement): void {
        root.addEventListener("click", event => {
            if ((event.target as Element).closest("a[href]")) {
                event.preventDefault();
            }
        });
    }

    // Loads a frame and keeps it as tall as its content. onReady runs once it has loaded.
    function loadFrame(frame: HTMLIFrameElement, bodyHtml: string, onReady?: () => void): void {
        frame.style.colorScheme = frame.dataset.scheme ?? "normal";
        frame.addEventListener("load", () => {
            const doc = frame.contentDocument;
            const win = frame.contentWindow;
            if (!doc || !win) {
                return;
            }
            // The body's own height, not the document's, so the frame can shrink as well as grow.
            const resize = () => {
                frame.style.height = `${Math.ceil(doc.body.getBoundingClientRect().height)}px`;
            };
            new (win as any).ResizeObserver(resize).observe(doc.body);
            resize();
            stopSampleLinks(doc);
            // The frame's load event comes after its scripts have run, so Bootstrap is ready.
            fillSwatchValues(doc, win);
            initTooltips(doc, win);
            onReady?.();
        }, { once: true });
        frame.srcdoc = frameDocument(bodyHtml);
    }

    function initCompare(): void {
        const samples = document.getElementById("styleGuideSamples");
        const compare = document.getElementById("styleGuideCompare");
        if (!samples || !compare) {
            return;
        }
        let built = false;
        const show = (view: string) => {
            const comparing = view === "compare";
            if (comparing && !built) {
                compare.querySelectorAll<HTMLIFrameElement>("iframe").forEach(frame =>
                    loadFrame(frame, samples.innerHTML));
                built = true;
            }
            samples.classList.toggle("d-none", comparing);
            compare.classList.toggle("d-none", !comparing);
        };
        const radios = document.querySelectorAll<HTMLInputElement>('input[name="styleGuideView"]');
        radios.forEach(radio => radio.addEventListener("change", () => {
            if (radio.checked) {
                show(radio.value);
                writeStorage(viewStorageKey, radio.value);
            }
        }));
        const saved = readStorage(viewStorageKey);
        radios.forEach(radio => {
            if (radio.value === saved) {
                radio.checked = true;
                show(saved);
            }
        });
    }

    function initPlayground(): void {
        const input = document.getElementById("styleGuidePlaygroundInput") as HTMLTextAreaElement | null;
        const reset = document.getElementById("styleGuidePlaygroundReset");
        const frames = document.querySelectorAll<HTMLIFrameElement>("iframe[data-playground]");
        if (!input || frames.length === 0) {
            return;
        }
        input.value = readStorage(playgroundStorageKey) ?? defaultPlayground;

        // Markup goes in a container ahead of Bootstrap's script, so replacing it keeps the script.
        const render = () => frames.forEach(frame => {
            const target = frame.contentDocument?.getElementById("styleGuidePlayground");
            if (target) {
                target.innerHTML = input.value;
            }
        });
        frames.forEach(frame => loadFrame(frame, '<div id="styleGuidePlayground"></div>', render));

        let timer: number | undefined;
        input.addEventListener("input", () => {
            window.clearTimeout(timer);
            timer = window.setTimeout(() => {
                render();
                writeStorage(playgroundStorageKey, input.value);
            }, 250);
        });
        reset?.addEventListener("click", () => {
            input.value = defaultPlayground;
            render();
            writeStorage(playgroundStorageKey, input.value);
        });
    }

    const samples = document.getElementById("styleGuideSamples");
    if (samples) {
        stopSampleLinks(samples);
    }
    fillSwatchValues(document, window);
    initTooltips(document, window);
    initCompare();
    initPlayground();
})();
