// The Share menu below series results. Markup comes from Views/Shared/_SeriesShareButton.
// Where the browser can share files, Share… sends the results image with the caption and
// link. Everywhere else the menu offers Download summary image, Copy link and Copy caption.

function canShareImageFiles(): boolean {
    if (typeof navigator.share !== "function" || typeof navigator.canShare !== "function") {
        return false;
    }
    try {
        return navigator.canShare({ files: [new File([new Blob()], "test.png", { type: "image/png" })] });
    } catch {
        return false;
    }
}

async function copyText(text: string): Promise<boolean> {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return true;
        }
    } catch {
        // Falls through to the older way below.
    }
    const area = document.createElement("textarea");
    area.value = text;
    area.setAttribute("readonly", "");
    area.style.position = "fixed";
    area.style.opacity = "0";
    document.body.appendChild(area);
    area.select();
    let copied = false;
    try {
        copied = document.execCommand("copy");
    } catch {
        copied = false;
    }
    area.remove();
    return copied;
}

function initSeriesShare(container: HTMLElement): void {
    const url = container.dataset.shareUrl ?? window.location.href;
    const title = container.dataset.shareTitle ?? document.title;
    const caption = container.dataset.shareCaption ?? "";
    const imageUrl = container.dataset.shareImage ?? "";
    const fileName = container.dataset.shareFileName || "results.png";
    const captionWithLink = caption ? `${caption}\n${url}` : url;

    const icon = container.querySelector<HTMLElement>("[data-share-icon]");
    const status = container.querySelector<HTMLElement>("[data-share-status]");
    const nativeItem = container.querySelector<HTMLElement>("[data-share-action='native']");

    const sharesFiles = imageUrl !== "" && canShareImageFiles();
    if (nativeItem && (sharesFiles || typeof navigator.share === "function")) {
        nativeItem.classList.remove("d-none");
    }

    // Fetched when the menu opens, so the image is ready by the time Share… is tapped.
    // Safari only allows sharing straight after a tap, not after a slow download.
    let imageFile: Promise<File | null> | null = null;
    function loadImage(): Promise<File | null> {
        if (!imageFile) {
            imageFile = fetch(imageUrl)
                .then(response => response.ok ? response.blob() : null)
                .then(blob => blob ? new File([blob], fileName, { type: "image/png" }) : null)
                .catch((): File | null => null);
        }
        return imageFile;
    }

    container.addEventListener("show.bs.dropdown", () => {
        if (sharesFiles) {
            void loadImage();
        }
    });

    let resetTimer: number | undefined;
    function showDone(message: string): void {
        if (status) {
            status.textContent = message;
        }
        if (icon) {
            icon.classList.remove("fa-share-alt");
            icon.classList.add("fa-check");
        }
        window.clearTimeout(resetTimer);
        resetTimer = window.setTimeout(() => {
            if (icon) {
                icon.classList.remove("fa-check");
                icon.classList.add("fa-share-alt");
            }
            if (status) {
                status.textContent = "";
            }
        }, 2000);
    }

    async function shareNative(): Promise<void> {
        let data: ShareData = { title, text: caption, url };
        if (sharesFiles) {
            const file = await loadImage();
            if (file && navigator.canShare({ files: [file] })) {
                // Many apps drop the url when a file is shared, so the link goes in the text.
                data = { title, text: captionWithLink, files: [file] };
            }
        }
        try {
            await navigator.share(data);
        } catch (error) {
            // AbortError means the person closed the share sheet.
            if ((error as DOMException)?.name !== "AbortError") {
                console.warn("Share failed", error);
            }
        }
    }

    container.querySelectorAll<HTMLElement>("[data-share-action]").forEach(item => {
        item.addEventListener("click", async () => {
            const action = item.dataset.shareAction;
            if (action === "native") {
                await shareNative();
                return;
            }
            const text = action === "caption" ? captionWithLink : url;
            if (await copyText(text)) {
                showDone(item.dataset.shareDone ?? "");
            }
        });
    });
}

document.querySelectorAll<HTMLElement>(".series-share").forEach(initSeriesShare);
