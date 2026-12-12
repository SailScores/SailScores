/// <reference path="interfaces/jquery.autocomplete.d.ts" />
/// <reference types="jquery" />

// The boat picker: a text box to choose a boat by typing its sail number or name (type-ahead),
// or to paste several sail numbers at once (lines or spreadsheet cells), and optionally a button
// per boat to tap (the race form's quick-add buttons; leave them off where a page has several
// pickers). Used by the race form's
// Add result box (raceEditor.ts) and the heats on Divide the fleet (heatDivision.ts).
//
// The page supplies the boats, which are already used (left out of the suggestions, and asked
// about when pasted), and what picking a boat does. A pasted entry that can't be added on its own
// opens the prompt (Views/Shared/_boatPickerPrompt) to skip it, stop, choose one of the boats that
// share the sail number, or, where the page allows it, create a competitor. Needs jQuery, the
// devbridge autocomplete plugin and Bootstrap's modal.

import $ from "jquery";
import { splitPastedEntries } from "./racePasteEntries";
import { classifyPastedEntry, describePasteOutcome, PasteAsk } from "./boatPickerMatch";

export interface PickerBoat {
    id: string;
    sailNumber?: string | null;
    alternativeSailNumber?: string | null;
    name?: string | null;
    boatName?: string | null;
    isActive?: boolean | null;
}

// A button per boat. A used boat's button is shown pressed and does nothing.
export interface BoatPickerButtons<T extends PickerBoat> {
    container: HTMLElement;
    // The buttons' order; default the boats' order.
    order?: (boats: T[]) => T[];
    // The button's text; default the sail number (and alternative), else the name.
    text?: (boat: T) => string;
    // Adds the page's marks to a button (titles, badges, classes).
    decorate?: (button: HTMLButtonElement, boat: T, used: boolean) => void;
    // False ignores a click, such as one ending a long press that opened something else.
    allowClick?: (button: HTMLButtonElement) => boolean;
}

export interface BoatPickerOptions<T extends PickerBoat> {
    input: HTMLInputElement;
    // Where the paste summary goes; optional.
    summary?: HTMLElement | null;
    // The boats to choose from; null or undefined until they're known (no fleet yet).
    boats: () => T[] | null | undefined;
    // A boat that can't be picked again here (already in the results, or in this heat).
    isUsed: (boat: T) => boolean;
    // Picks the boat. fromPaste is true while a paste adds several; the page then finishes in
    // afterPaste. Returns whether the boat was added.
    pick: (boat: T, fromPaste: boolean) => boolean;
    // After a paste, with the number added.
    afterPaste?: (addedCount: number) => void;
    // Creates a competitor for a pasted sail number no boat has. Without it, the prompt offers
    // only skip and stop.
    createBoat?: (sailNumber: string) => Promise<T | null>;
    // The suggestion's text. Default: "sail ( alt ) - name", "(inactive)" when inactive.
    suggestionText?: (boat: T) => string;
    // A boat in the prompt's list of boats sharing a sail number.
    choiceText?: (boat: T) => string;
    // The prompt's title and message for each case; defaults suit the race form.
    askText?: Partial<Record<PasteAsk, [string, string]>>;
    // Shown when pasting before the boats are known.
    noBoatsText?: string;
    // Quick-add buttons; none without this.
    buttons?: BoatPickerButtons<T>;
}

type PasteChoice<T> =
    { action: "skip" | "stop" | "add" } |
    { action: "use"; boat: T };

const defaultAskText: Record<PasteAsk, [string, string]> = {
    notFound: ["Sail number not found",
        "No boat in this fleet has this sail number or alternative sail number."],
    alreadyUsed: ["Already in the results",
        "This boat is already in this race's results."],
    shared: ["More than one boat",
        "More than one boat has this sail number. Which one is this result?"]
};

export function defaultSuggestionText(boat: PickerBoat): string {
    let text = boat.name ?? "";
    if (boat.alternativeSailNumber) {
        text = `${boat.sailNumber} ( ${boat.alternativeSailNumber} ) - ${boat.name}`;
    } else if (boat.sailNumber) {
        text = `${boat.sailNumber} - ${boat.name}`;
    }
    if (boat.isActive === false) {
        text += " (inactive)";
    }
    return text;
}

export function defaultButtonText(boat: PickerBoat): string {
    const sail = boat.sailNumber?.trim();
    const alt = boat.alternativeSailNumber?.trim();
    if (sail && alt) {
        return `${sail} - ${alt}`;
    }
    return sail || alt || (boat.name ?? "");
}

export function defaultChoiceText(boat: PickerBoat): string {
    const alt = boat.alternativeSailNumber ? ` (${boat.alternativeSailNumber})` : "";
    const boatName = boat.boatName ? `, ${boat.boatName}` : "";
    return `${boat.sailNumber ?? ""}${alt} - ${boat.name ?? ""}${boatName}`;
}

// Only one paste runs at a time on a page: the prompt is shared.
let pasteInProgress = false;

export class BoatPicker<T extends PickerBoat> {
    private readonly options: BoatPickerOptions<T>;
    private autocompleteSetUp = false;

    constructor(options: BoatPickerOptions<T>) {
        this.options = options;
        $(options.input).on("paste", e => this.onPaste(e));
        // Enter chooses a suggestion; it never submits the form around the box.
        $(options.input).on("keydown", e => {
            if (e.key === "Enter") {
                e.preventDefault();
            }
        });
        const buttons = options.buttons;
        if (buttons) {
            $(buttons.container).on("click", ".add-comp-enabled", e => {
                const button = (e.target as HTMLElement).closest("button") as HTMLButtonElement | null;
                if (!button || (buttons.allowClick && !buttons.allowClick(button))) {
                    return;
                }
                const boat = (options.boats() ?? []).find(b => b.id.toString() === button.dataset.competitorId);
                if (boat) {
                    options.pick(boat, false);
                }
            });
        }
        this.refresh();
    }

    // Rebuilds the suggestions and buttons: call after the boats, or which are used, change.
    refresh(): void {
        const input = $(this.options.input);
        const boats = this.options.boats();
        this.drawButtons(boats ?? []);
        if (this.autocompleteSetUp) {
            input.autocomplete().dispose();
            this.autocompleteSetUp = false;
        }
        if (!boats) {
            return;
        }
        const text = this.options.suggestionText ?? defaultSuggestionText;
        const suggestions: AutocompleteSuggestion[] = boats
            .filter(b => !this.options.isUsed(b))
            .map(b => ({ value: text(b), data: b }));
        input.autocomplete({
            lookup: suggestions,
            onSelect: (suggestion: AutocompleteSuggestion) => {
                this.options.pick(suggestion.data as T, false);
            },
            autoSelectFirst: true,
            triggerSelectOnValidInput: false,
            noCache: true
        });
        this.autocompleteSetUp = true;
    }

    private drawButtons(boats: T[]) {
        const buttons = this.options.buttons;
        if (!buttons) {
            return;
        }
        const text = buttons.text ?? defaultButtonText;
        const container = $(buttons.container).empty();
        for (const boat of buttons.order ? buttons.order(boats) : boats) {
            const used = this.options.isUsed(boat);
            const button = $("<button type=\"button\"></button>")
                .addClass("btn quick-comp")
                .addClass(used ? "btn-primary add-comp-disabled" : "btn-outline-primary add-comp-enabled")
                .toggleClass("quick-comp-inactive", boat.isActive === false)
                .attr("data-competitor-id", boat.id.toString())
                .text(text(boat));
            buttons.decorate?.(button.get(0) as HTMLButtonElement, boat, used);
            container.append(button);
        }
    }

    clear(): void {
        this.options.input.value = "";
    }

    private showSummary(text: string) {
        if (this.options.summary) {
            this.options.summary.textContent = text;
        }
    }

    private onPaste(e: JQuery.TriggeredEvent) {
        const clipboard = (e.originalEvent as ClipboardEvent | undefined)?.clipboardData;
        const entries = splitPastedEntries(clipboard?.getData("text/plain"));
        if (entries.length < 2) {
            // A single value is left to the type-ahead, as if typed.
            return;
        }
        e.preventDefault();
        if (pasteInProgress) {
            return;
        }
        if (!this.options.boats()) {
            this.showSummary(this.options.noBoatsText ?? "Choose a fleet before pasting sail numbers.");
            return;
        }
        void this.addPastedEntries(entries);
    }

    // Adds each entry in order, asking about the ones it can't add on its own.
    async addPastedEntries(entries: string[]): Promise<void> {
        pasteInProgress = true;
        let addedCount = 0;
        const skipped: string[] = [];
        let stoppedAt = -1;
        try {
            for (let i = 0; i < entries.length; i++) {
                const outcome = await this.resolveEntry(entries[i], i + 1, entries.length);
                if (outcome === "stop") {
                    stoppedAt = i;
                    break;
                }
                if (outcome === "skip") {
                    skipped.push(entries[i]);
                    continue;
                }
                if (this.options.pick(outcome, true)) {
                    addedCount++;
                }
            }
        } finally {
            pasteInProgress = false;
            this.clear();
            this.options.afterPaste?.(addedCount);
            this.refresh();
            this.showSummary(describePasteOutcome(entries, addedCount, skipped, stoppedAt));
        }
    }

    // The boat to add for one entry, or what the scorer chose instead.
    private async resolveEntry(entry: string, position: number, total: number): Promise<T | "skip" | "stop"> {
        for (;;) {
            const outcome = classifyPastedEntry(entry, this.options.boats() ?? [], this.options.isUsed);
            if (outcome.ask === undefined) {
                return outcome.boat;
            }
            const choice = await this.ask(entry, position, total, outcome.ask, outcome.choices);
            if (choice.action === "use") {
                return choice.boat;
            }
            if (choice.action === "skip" || choice.action === "stop") {
                return choice.action;
            }
            const created = await this.options.createBoat?.(entry);
            if (created) {
                return created;
            }
            // The form was closed without creating anyone, so ask about this entry again.
        }
    }

    private ask(entry: string, position: number, total: number, kind: PasteAsk, choices: T[]): Promise<PasteChoice<T>> {
        const modal = $("#boatPickerPrompt");
        const [title, message] = this.options.askText?.[kind] ?? defaultAskText[kind];
        modal.find("[data-prompt-title]").text(title);
        modal.find("[data-prompt-message]").text(message);
        modal.find("[data-prompt-entry]").text(entry);
        modal.find("[data-prompt-position]").text(`(${position} of ${total})`);
        modal.find('[data-paste-choice="add"]').toggle(kind === "notFound" && !!this.options.createBoat);

        const choiceText = this.options.choiceText ?? defaultChoiceText;
        const choiceList = modal.find("[data-prompt-choices]").empty();
        choices.forEach((boat, index) => {
            $('<button type="button" class="list-group-item list-group-item-action"></button>')
                .text(choiceText(boat))
                .attr("data-paste-boat", index)
                .appendTo(choiceList);
        });

        return new Promise<PasteChoice<T>>(resolve => {
            // Closing the dialog any other way, such as with Escape, stops the paste.
            let choice: PasteChoice<T> = { action: "stop" };
            modal.on("click.boatPicker", "[data-paste-choice]", function () {
                choice = { action: $(this).attr("data-paste-choice") as "skip" | "stop" | "add" };
                (<any>modal).modal("hide");
            });
            modal.on("click.boatPicker", "[data-paste-boat]", function () {
                choice = { action: "use", boat: choices[Number($(this).attr("data-paste-boat"))] };
                (<any>modal).modal("hide");
            });
            modal.one("shown.bs.modal.boatPicker", function () {
                const first = kind === "shared"
                    ? choiceList.find("button").first()
                    : modal.find('[data-paste-choice="skip"]').last();
                first.trigger("focus");
            });
            // Resolving only once the dialog has closed lets the next dialog open cleanly.
            modal.one("hidden.bs.modal.boatPicker", function () {
                modal.off(".boatPicker");
                resolve(choice);
            });
            (<any>modal).modal("show");
        });
    }
}
