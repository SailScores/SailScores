// A button with data-copy-target="#an-input" copies that input's value, then says Copied.
// The regatta page's QR code dialog uses it for the page's address.

async function copyValue(input: HTMLInputElement): Promise<boolean> {
    try {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(input.value);
            return true;
        }
    } catch {
        // Falls through to selecting the text.
    }
    input.select();
    try {
        return document.execCommand("copy");
    } catch {
        return false;
    }
}

document.querySelectorAll<HTMLButtonElement>("button[data-copy-target]").forEach(button => {
    const label = button.textContent;
    button.addEventListener("click", async () => {
        const selector = button.dataset.copyTarget;
        const input = selector ? document.querySelector<HTMLInputElement>(selector) : null;
        if (!input) {
            return;
        }
        // If copying fails the text stays selected, ready to copy by hand.
        if (await copyValue(input)) {
            button.textContent = "Copied";
            window.setTimeout(() => { button.textContent = label; }, 2000);
        } else {
            input.select();
        }
    });
});
