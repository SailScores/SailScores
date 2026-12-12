// The Add box on an SHRS series' Races and heats page (Views/RaceSet/Index.cshtml): Qualifying
// shows the heat count, Final the finals fleets to tick. The hidden part's fields are disabled,
// so they're neither posted nor checked as required.

function setUp(box: HTMLElement): void {
    const choices = Array.from(box.querySelectorAll<HTMLInputElement>("input[data-add-kind]"));
    if (choices.length === 0) {
        return;
    }
    const parts = Array.from(box.querySelectorAll<HTMLElement>("[data-add-kind-show]"));

    const show = (): void => {
        const kind = choices.find(c => c.checked)?.dataset.addKind ?? "qualifying";
        for (const part of parts) {
            const visible = part.dataset.addKindShow === kind;
            part.hidden = !visible;
            for (const field of Array.from(part.querySelectorAll<HTMLInputElement>("input"))) {
                field.disabled = !visible;
            }
        }
    };

    for (const choice of choices) {
        choice.addEventListener("change", show);
    }
    show();
}

for (const box of Array.from(document.querySelectorAll<HTMLElement>("[data-race-set-add]"))) {
    setUp(box);
}
