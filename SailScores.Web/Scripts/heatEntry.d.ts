// Types for heatEntry.js, so raceEditor.ts can import it.

// Heat entry (a race that is a start of a RaceSet, such as an HMS heat). Read from the
// #heatContext element on the race form.
export interface HeatContext {
    heatLabel: string;
    promotes: boolean;
    promoteCount: number;
    heatAboveName: string;
    heatAboveHasResults: boolean;
    heatAboveIds: Set<string>;
    savedMovingUpIds: string[];
    heatBelowName: string;
    movingUpIds: Set<string>;
    // The heat below's boats tied for its last places moving up: the race officer decides.
    movingUpTiedIds: Set<string>;
    // HMS 1.5(a) rank of each boat, 0 the best; equal ranks are still tied. Empty: no race
    // before counts, so every tie is the race officer's.
    tieBreakRanks: Map<string, number>;
    // Codes that tie a boat with the boat ahead (TIE), upper case.
    tieCodes: Set<string>;
    expectedIds: Set<string>;
    expectedFrom: string;
    expectedHint: string;
}

export interface HeatResultRow {
    id: string | undefined;
    place: number;
    code: string | null;
}

export interface HeatPromotion {
    up: string[];
    tied: string[];
    tiedPlaces: number;
    // Moving up ahead of boats in their dead heat on the tie-break, and the boats they beat.
    upOnTieBreak: string[];
    beatenOnTieBreak: string[];
}

export function heatPromotion(context: HeatContext, rows: HeatResultRow[]): HeatPromotion;
export function markHeatPromotions(context: HeatContext | null, resultItems: HTMLLIElement[],
    codeOf: (item: HTMLLIElement) => string | null): void;
export function heatPromotionText(context: HeatContext, above: string, promotion: HeatPromotion,
    names: Map<string, string>): string;
