/// <reference types="select2" />
// The competitor filters on Fleet Create and Edit (Views/Fleet/_competitorFilter.cshtml and
// _competitorPaste.cshtml). Class, fleet and status narrow the choices the #competitorIds select2
// list offers; boats already chosen stay chosen. Only chosen boats are saved: a count under the list
// says how many, and "Add all N shown" chooses every boat the filters show. Pasted sail numbers
// add boats to the list.
// Each option carries its class, status and sail numbers as data attributes.

import $ from "jquery";
import {
    buildFleetMembers,
    competitorsMatching,
    CompetitorFilter,
    FilterCompetitor,
    FleetMembers,
    matchesFilter,
    matchPastedCompetitors,
    PasteMatch
} from "./fleetCompetitorFilter";

// Runs on document ready, after _ClubLayout has set up select2 on every multiple select, so the
// list can be set up again with the filter.
$(() => {
    const root = document.querySelector<HTMLElement>("[data-competitor-filter]");
    const pasteRoot = document.querySelector<HTMLElement>("[data-competitor-paste]");
    const list = document.getElementById("competitorIds") as HTMLSelectElement | null;
    if (!root || !list) {
        return;
    }

    // Hidden in the markup, so they only show when this script can run them.
    root.hidden = false;
    if (pasteRoot) {
        pasteRoot.hidden = false;
    }

    const fleetData: FleetMembers[] = JSON.parse(
        document.getElementById("fleetFilterData")?.textContent || "[]");
    const fleetMembers = buildFleetMembers(fleetData);

    const classSelect = root.querySelector<HTMLSelectElement>("[data-filter-class]");
    const fleetSelect = root.querySelector<HTMLSelectElement>("[data-filter-fleet]");
    const statusSelect = root.querySelector<HTMLSelectElement>("[data-filter-status]");
    const chosenCount = document.querySelector<HTMLElement>("[data-chosen-count]");
    const addShownGroup = root.querySelector<HTMLElement>("[data-add-shown-group]");
    const addShown = root.querySelector<HTMLButtonElement>("[data-add-shown]");
    const result = pasteRoot?.querySelector<HTMLElement>("[data-filter-result]");
    const paste = pasteRoot?.querySelector<HTMLTextAreaElement>("[data-filter-paste]");

    const plural = (count: number) => `${count} ${count === 1 ? "boat" : "boats"}`;

    const options = () => Array.from(list.options);

    const readCompetitor = (o: HTMLOptionElement): FilterCompetitor => ({
        id: o.value,
        boatClassId: o.dataset.classId ?? "",
        isActive: o.dataset.active !== "False",
        sailNumber: o.dataset.sailNumber ?? "",
        alternativeSailNumber: o.dataset.altSailNumber ?? ""
    });

    const readCompetitors = (): FilterCompetitor[] => options().map(readCompetitor);

    const currentFilter = (): CompetitorFilter => ({
        classId: classSelect?.value ?? "",
        fleetId: fleetSelect?.value ?? "",
        status: (statusSelect?.value ?? "") as CompetitorFilter["status"]
    });

    // select2 asks this about each choice as the list opens and as the scorer types. Choices that
    // fail the filters are hidden; the rest go through select2's usual text search.
    const $list = $(list);
    const textMatcher = ($.fn.select2 as any).defaults.defaults.matcher;
    const matcher = (params: any, data: any) => {
        const option = data.element;
        if (option instanceof HTMLOptionElement
            && !matchesFilter(readCompetitor(option), currentFilter(), fleetMembers)) {
            return null;
        }
        return textMatcher(params, data);
    };
    if ($list.hasClass("select2-hidden-accessible")) {
        $list.select2("destroy");
    }
    $list.select2({
        theme: "bootstrap-5",
        closeOnSelect: false,
        width: "100%",
        selectionCssClass: "competitor-picker",
        placeholder: "No boats chosen yet",
        matcher
    } as any);

    // Selects the competitors; returns how many were newly selected. select2 redraws on "change".
    const select = (ids: string[]): number => {
        const byId = new Map(options().map(o => [o.value, o]));
        let changed = 0;
        for (const id of ids) {
            const option = byId.get(id);
            if (option && !option.selected) {
                option.selected = true;
                changed++;
            }
        }
        if (changed > 0) {
            $list.trigger("change");
        }
        return changed;
    };

    // The boats the class and fleet filters show. With neither chosen, the button would add the
    // whole club, so it hides.
    const shownIds = (): string[] => {
        const filter = currentFilter();
        return filter.classId || filter.fleetId
            ? competitorsMatching(readCompetitors(), filter, fleetMembers)
            : [];
    };

    const update = () => {
        const chosen = options().filter(o => o.selected).length;
        if (chosenCount) {
            chosenCount.textContent = chosen === 0 ? "" : `${plural(chosen)} in this fleet`;
        }
        const shown = shownIds();
        if (addShownGroup && addShown) {
            addShownGroup.hidden = shown.length === 0;
            const toAdd = shown.filter(id => !list.querySelector<HTMLOptionElement>(`option[value="${id}"]`)?.selected).length;
            addShown.disabled = toAdd === 0;
            addShown.textContent = toAdd === 0
                ? `All ${plural(shown.length)} shown are chosen`
                : `Add all ${plural(toAdd)} shown`;
        }
    };

    [classSelect, fleetSelect, statusSelect].forEach(s => s?.addEventListener("change", update));
    $list.on("change", update);
    addShown?.addEventListener("click", () => select(shownIds()));
    update();

    const say = (text: string, problem = false) => {
        if (result) {
            result.textContent = text;
            result.classList.toggle("text-danger", problem);
        }
    };

    const describePaste = (match: PasteMatch, added: number): string => {
        const parts: string[] = [];
        const already = match.ids.length - added;
        if (match.ids.length > 0) {
            const alreadyText = already > 0 ? `; ${already} already in this fleet` : "";
            parts.push(`Added ${plural(added)}${alreadyText}.`);
        }
        if (match.unknown.length > 0) {
            parts.push(`No boat has: ${match.unknown.join(", ")}.`);
        }
        if (match.ambiguous.length > 0) {
            parts.push(`More than one boat has: ${match.ambiguous.join(", ")}. Choose those from the list.`);
        }
        return parts.join(" ");
    };

    pasteRoot?.querySelector("[data-filter-paste-add]")?.addEventListener("click", () => {
        if (!paste) {
            return;
        }
        // Pasted numbers aren't held to the filters: the scorer named these boats.
        const match = matchPastedCompetitors(paste.value, readCompetitors());
        const added = select(match.ids);
        say(describePaste(match, added), match.unknown.length + match.ambiguous.length > 0);
        // Keep only what wasn't matched, for the scorer to fix.
        paste.value = [...match.unknown, ...match.ambiguous].join("\n");
    });
});
