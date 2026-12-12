// Types for boatPickerMatch.js, so boatPicker.ts can import it.

import { SailNumbered } from "./racePasteEntries";

export type PasteAsk = "notFound" | "alreadyUsed" | "shared";

export type PastedEntryOutcome<T> =
    { boat: T; ask?: undefined; choices?: undefined } |
    { boat?: undefined; ask: PasteAsk; choices: T[] };

export function classifyPastedEntry<T extends SailNumbered>(
    entry: string, boats: T[] | null | undefined, isUsed: (boat: T) => boolean): PastedEntryOutcome<T>;

export function describePasteOutcome(entries: string[], addedCount: number, skipped: string[], stoppedAt: number): string;
