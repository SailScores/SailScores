// Parsing and matching for pasting several sail numbers into the race editor's Add Result box.
// Kept free of the DOM so Jest can test it. Types are in racePasteEntries.d.ts.

// Splits pasted text into entries: one per line, and one per spreadsheet cell (tab), read
// left to right then row by row. Each entry is trimmed, and blank entries are dropped.
export function splitPastedEntries(text) {
    if (!text) {
        return [];
    }
    return text
        .split(/\r\n|\r|\n|\t/)
        .map(entry => entry.trim())
        .filter(entry => entry.length > 0);
}

// Upper and lower case and spaces don't count: "usa 123" matches "USA123".
export function normalizeSailNumber(value) {
    return (value ?? "").replace(/\s+/g, "").toLowerCase();
}

// Competitors whose sail number matches the entry; only if none do, those whose alternative
// sail number matches. More than one result means boats share that number.
export function findSailNumberMatches(entry, competitors) {
    const target = normalizeSailNumber(entry);
    if (!target || !competitors) {
        return [];
    }
    const bySailNumber = competitors.filter(c => normalizeSailNumber(c.sailNumber) === target);
    if (bySailNumber.length > 0) {
        return bySailNumber;
    }
    return competitors.filter(c => normalizeSailNumber(c.alternativeSailNumber) === target);
}
