// Types for racePasteEntries.js, so raceEditor.ts can import it.

export interface SailNumbered {
    sailNumber?: string | null;
    alternativeSailNumber?: string | null;
}

export function splitPastedEntries(text: string | null | undefined): string[];
export function normalizeSailNumber(value: string | null | undefined): string;
export function findSailNumberMatches<T extends SailNumbered>(entry: string, competitors: T[] | null | undefined): T[];
