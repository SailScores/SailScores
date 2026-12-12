// What the boat picker (boatPicker.ts) does with one pasted entry. Kept free of the DOM so Jest
// can test it. Types are in boatPickerMatch.d.ts.

import { findSailNumberMatches } from "./racePasteEntries.js";

// The one boat to add, or why the scorer must be asked: no boat has the sail number
// ("notFound"), every boat with it is already used ("alreadyUsed"), or more than one boat that
// isn't used has it ("shared", with those boats to choose from).
export function classifyPastedEntry(entry, boats, isUsed) {
    const matches = findSailNumberMatches(entry, boats);
    const available = matches.filter(b => !isUsed(b));
    if (matches.length === 1 && available.length === 1) {
        return { boat: available[0] };
    }
    if (matches.length === 0) {
        return { ask: "notFound", choices: [] };
    }
    if (available.length === 0) {
        return { ask: "alreadyUsed", choices: [] };
    }
    return { ask: "shared", choices: available };
}

// The summary after a paste: how many were added, which were skipped, and where it stopped.
export function describePasteOutcome(entries, addedCount, skipped, stoppedAt) {
    let summary = `Added ${addedCount} of ${entries.length} pasted.`;
    if (skipped.length > 0) {
        summary += ` Skipped: ${skipped.join(", ")}.`;
    }
    if (stoppedAt >= 0) {
        const remaining = entries.slice(stoppedAt);
        summary += ` Stopped at ${entries[stoppedAt]}, so ${remaining.length} not added: ${remaining.join(", ")}.`;
    }
    return summary;
}
