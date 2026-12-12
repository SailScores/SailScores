// Types for fleetCompetitorFilter.js, so fleetCompetitorFilterPage.ts can import it.

import { SailNumbered } from "./racePasteEntries";

export interface FilterCompetitor extends SailNumbered {
    id: string;
    boatClassId: string;
    isActive: boolean;
}

export interface CompetitorFilter {
    classId?: string;
    fleetId?: string;
    status?: "active" | "inactive" | "";
}

export interface FleetMembers {
    id: string;
    competitorIds: string[];
}

export interface PasteMatch {
    ids: string[];
    unknown: string[];
    ambiguous: string[];
}

export function matchesFilter(competitor: FilterCompetitor, filter: CompetitorFilter,
    fleetMembers: Map<string, Set<string>>): boolean;
export function competitorsMatching(competitors: FilterCompetitor[], filter: CompetitorFilter,
    fleetMembers: Map<string, Set<string>>): string[];
export function buildFleetMembers(fleets: FleetMembers[]): Map<string, Set<string>>;
export function matchPastedCompetitors<T extends SailNumbered & { id: string }>(text: string,
    competitors: T[]): PasteMatch;
