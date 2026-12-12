// Divide the fleet (Views/RaceSet/Divide): moves boats between heats, Withdrawn and Not in a
// heat, adds boats under each heat with a boat picker (Scripts/boatPicker.ts: type a sail number
// or name, or paste a list), and empties the heats for the scorer's own lists. Only the page's own
// boats (#heatDivisionBoats) can be added; a pasted sail number that matches no boat, or more than
// one, is asked about.

import { BoatPicker, PickerBoat } from "./boatPicker";

interface DivisionBoat extends PickerBoat {
    label: string;
}

(() => {
    const dataElement = document.getElementById("heatDivisionBoats");
    if (!dataElement) {
        return;
    }
    const boats: DivisionBoat[] = JSON.parse(dataElement.textContent || "[]");
    const byId = new Map(boats.map(b => [b.id, b]));
    const pickers: BoatPicker<DivisionBoat>[] = [];
    const refreshPickers = () => pickers.forEach(p => p.refresh());

    // The heats, Withdrawn and Not in a heat (the Placement form). A row's select is its
    // posted placement, "{place}:{id}"; Not in a heat (place "") posts an empty value.
    const lists = Array.from(document.querySelectorAll<HTMLOListElement>("ol[data-place]"));
    if (lists.length > 0) {
        const unplacedKey = "";
        const listFor = (place: string) => lists.find(l => (l.dataset.place ?? "") === place);
        const unplaced = listFor(unplacedKey);
        const heatLists = lists.filter(l => /^\d+$/.test(l.dataset.place ?? ""));
        const firstSelect = document.querySelector<HTMLSelectElement>("ol[data-place] select[data-placement]");
        // Each place's name, from an existing row's options.
        const placeOptions = Array.from(firstSelect?.options ?? [])
            .map(o => ({ place: o.value === "" ? unplacedKey : o.value.split(":")[0], name: o.text }));
        const placeName = (place: string) => placeOptions.find(o => o.place === place)?.name ?? place;
        const warning = document.querySelector<HTMLElement>("[data-unplaced-warning]");

        const unplacedText = (count: number) => {
            const heatWord = warning?.dataset.heatWord ?? "heat";
            const raceWord = warning?.dataset.raceWord ?? "the race";
            return `${count} ${count === 1 ? "boat" : "boats"} in the fleet ${count === 1 ? "isn't" : "aren't"} `
                + `in a ${heatWord} and won't sail ${raceWord}.`;
        };
        const unplacedCount = () => unplaced?.querySelectorAll("li[data-boat-id]").length ?? 0;

        const updateCounts = () => {
            for (const list of lists) {
                const count = list.querySelectorAll("li[data-boat-id]").length;
                const label = list.closest("[data-place-box]")?.querySelector<HTMLElement>("[data-place-count]");
                if (label) {
                    const sailsFirst = label.dataset.sailsFirst === "true";
                    label.textContent = `· ${count} ${count === 1 ? "boat" : "boats"}${sailsFirst ? " · sails first" : ""}`;
                }
            }
            if (warning) {
                const count = unplacedCount();
                warning.hidden = count === 0;
                warning.textContent = unplacedText(count);
            }
        };

        const rowFor = (id: string): HTMLLIElement | null =>
            document.querySelector<HTMLLIElement>(`ol[data-place] li[data-boat-id="${CSS.escape(id)}"]`);

        // The place a boat is in now ("" for Not in a heat), or null if it isn't listed.
        const placeOf = (id: string): string | null => rowFor(id)?.closest<HTMLOListElement>("ol[data-place]")?.dataset.place ?? null;

        const valueFor = (place: string, id: string) => place === unplacedKey ? "" : `${place}:${id}`;

        const makeRow = (boat: DivisionBoat): HTMLLIElement => {
            const row = document.createElement("li");
            row.className = "list-group-item d-flex align-items-center gap-2 py-1 px-2 small";
            row.dataset.boatId = boat.id;
            const label = document.createElement("span");
            label.className = "flex-grow-1 text-break";
            label.textContent = boat.label;
            const select = document.createElement("select");
            select.className = firstSelect?.className || "form-select form-select-sm w-auto";
            select.name = "Placement";
            select.dataset.placement = "";
            select.setAttribute("aria-label", `Move ${boat.label}`);
            for (const option of placeOptions) {
                select.add(new Option(option.name, valueFor(option.place, boat.id)));
            }
            row.append(label, select);
            return row;
        };

        // Puts the boat at the end of the place's list, wherever it was.
        const place = (id: string, target: string) => {
            const list = listFor(target);
            let row = rowFor(id);
            if (!list) {
                return;
            }
            if (!row) {
                const boat = byId.get(id);
                if (!boat) {
                    return;
                }
                row = makeRow(boat);
            }
            const select = row.querySelector<HTMLSelectElement>("select[data-placement]");
            if (select) {
                select.value = valueFor(target, id);
            }
            list.append(row);
        };

        document.addEventListener("change", event => {
            const select = event.target as HTMLSelectElement;
            if (!select.matches?.("ol[data-place] select[data-placement]")) {
                return;
            }
            const id = select.closest<HTMLLIElement>("li[data-boat-id]")?.dataset.boatId;
            if (id) {
                place(id, select.value === "" ? unplacedKey : select.value.split(":")[0]);
                updateCounts();
                refreshPickers();
            }
        });

        // A picker under each heat (and Withdrawn): the chosen boats move to the end of it.
        // Suggestions say where each boat is now; a boat already in this heat can't be chosen.
        for (const input of Array.from(document.querySelectorAll<HTMLInputElement>("input[data-heat-picker]"))) {
            const box = input.closest("[data-place-box]");
            const target = box?.querySelector<HTMLOListElement>("ol[data-place]")?.dataset.place;
            if (!box || target === undefined) {
                continue;
            }
            const where = (boat: DivisionBoat) => {
                const now = placeOf(boat.id);
                return now === null ? "" : ` (${placeName(now)})`;
            };
            const name = placeName(target);
            const picker: BoatPicker<DivisionBoat> = new BoatPicker<DivisionBoat>({
                input,
                summary: box.querySelector<HTMLElement>("[data-picker-summary]"),
                boats: () => boats,
                isUsed: boat => placeOf(boat.id) === target,
                pick: (boat, fromPaste) => {
                    place(boat.id, target);
                    if (!fromPaste) {
                        picker.clear();
                        updateCounts();
                        refreshPickers();
                    }
                    return true;
                },
                afterPaste: () => {
                    updateCounts();
                    refreshPickers();
                },
                suggestionText: boat => `${boat.label}${where(boat)}`,
                choiceText: boat => `${boat.label}${where(boat)}`,
                askText: {
                    alreadyUsed: [`Already in ${name}`, `This boat is already in ${name}.`],
                    shared: ["More than one boat", `More than one boat has this sail number. Which one goes in ${name}?`]
                }
            });
            pickers.push(picker);
        }

        // For the scorer's own heat lists: every boat in a heat goes to Not in a heat, to be
        // pasted back heat by heat. Withdrawn boats stay.
        document.querySelector("[data-empty-heats]")?.addEventListener("click", () => {
            if (!unplaced) {
                return;
            }
            for (const list of heatLists) {
                for (const row of Array.from(list.querySelectorAll<HTMLLIElement>("li[data-boat-id]"))) {
                    place(row.dataset.boatId ?? "", unplacedKey);
                }
            }
            updateCounts();
            refreshPickers();
        });

        const form = lists[0].closest("form");
        form?.addEventListener("submit", event => {
            const count = unplacedCount();
            if (count > 0 && !window.confirm(`${unplacedText(count)} Confirm anyway?`)) {
                event.preventDefault();
            }
        });
    }

    // Race 1's seeded boats, strongest first (the Deal the heats form).
    const seeded = document.querySelector<HTMLOListElement>("ol[data-seeded-list]");
    const seededInput = document.querySelector<HTMLInputElement>("input[data-seeded-picker]");
    if (seeded && seededInput) {
        const has = (id: string) => !!seeded.querySelector(`li[data-boat-id="${CSS.escape(id)}"]`);
        const addSeeded = (id: string) => {
            const boat = byId.get(id);
            if (!boat || has(id)) {
                return false;
            }
            const row = document.createElement("li");
            row.className = "list-group-item d-flex align-items-center gap-2 py-1 px-2 small";
            row.dataset.boatId = id;
            const label = document.createElement("span");
            label.className = "flex-grow-1";
            label.textContent = boat.label;
            const input = document.createElement("input");
            input.type = "hidden";
            input.name = "Seeded";
            input.value = id;
            const remove = document.createElement("button");
            remove.type = "button";
            remove.className = "btn btn-sm btn-link p-0";
            remove.dataset.seededRemove = "";
            remove.setAttribute("aria-label", `Remove ${boat.label}`);
            remove.textContent = "Remove";
            row.append(label, input, remove);
            seeded.append(row);
            return true;
        };

        const seededPicker: BoatPicker<DivisionBoat> = new BoatPicker<DivisionBoat>({
            input: seededInput,
            summary: document.querySelector<HTMLElement>("[data-seeded-result]"),
            boats: () => boats,
            isUsed: boat => has(boat.id),
            pick: (boat, fromPaste) => {
                const added = addSeeded(boat.id);
                if (!fromPaste) {
                    seededPicker.clear();
                    seededPicker.refresh();
                }
                return added;
            },
            suggestionText: boat => boat.label,
            choiceText: boat => boat.label,
            askText: {
                alreadyUsed: ["Already seeded", "This boat is already in the seeded list."],
                shared: ["More than one boat", "More than one boat has this sail number. Which one is seeded?"]
            }
        });

        seeded.addEventListener("click", event => {
            const button = (event.target as HTMLElement).closest("[data-seeded-remove]");
            if (button) {
                button.closest("li")?.remove();
                seededPicker.refresh();
            }
        });
    }
})();
