// Matching for the competitor filter on Fleet Create and Edit (fleetCompetitorFilterPage.ts).
// Kept free of the DOM so Jest can test it. Types are in fleetCompetitorFilter.d.ts.

import { findSailNumberMatches, splitPastedEntries } from "./racePasteEntries.js";

// Status choices: "active", "inactive", or "" for either.
// A blank classId or fleetId means any class or fleet. fleetMembers maps a fleet id to the ids
// of the competitors in it.
export function matchesFilter(competitor, filter, fleetMembers) {
    if (!competitor) {
        return false;
    }
    if (filter?.classId && competitor.boatClassId !== filter.classId) {
        return false;
    }
    if (filter?.status === "active" && !competitor.isActive) {
        return false;
    }
    if (filter?.status === "inactive" && competitor.isActive) {
        return false;
    }
    if (filter?.fleetId) {
        const members = fleetMembers?.get(filter.fleetId);
        if (!members || !members.has(competitor.id)) {
            return false;
        }
    }
    return true;
}

// The ids of the competitors that pass the filter, in list order.
export function competitorsMatching(competitors, filter, fleetMembers) {
    return (competitors ?? [])
        .filter(c => matchesFilter(c, filter, fleetMembers))
        .map(c => c.id);
}

// Builds the fleet id -> member ids map from the page's fleet options.
export function buildFleetMembers(fleets) {
    const map = new Map();
    for (const fleet of fleets ?? []) {
        map.set(fleet.id, new Set(fleet.competitorIds ?? []));
    }
    return map;
}

// Splits pasted text as the race form does (a line or spreadsheet cell each) and matches each
// entry to one competitor by sail number, then alternative sail number. When several boats share
// the number but only one is active (an old boat kept for its results), the active one is meant.
// Returns the ids in pasted order, each once, and the entries that match no competitor or more
// than one.
export function matchPastedCompetitors(text, competitors) {
    const result = { ids: [], unknown: [], ambiguous: [] };
    for (const entry of splitPastedEntries(text)) {
        let matches = findSailNumberMatches(entry, competitors);
        if (matches.length > 1) {
            const active = matches.filter(c => c.isActive);
            if (active.length === 1) {
                matches = active;
            }
        }
        if (matches.length === 1) {
            if (!result.ids.includes(matches[0].id)) {
                result.ids.push(matches[0].id);
            }
        } else if (matches.length > 1) {
            result.ambiguous.push(entry);
        } else {
            result.unknown.push(entry);
        }
    }
    return result;
}
