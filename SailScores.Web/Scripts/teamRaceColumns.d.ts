// Types for teamRaceColumns.js, so raceEditor.ts can import it.

// One of the regatta's teams, from the #teamRaceContext element on the race form.
export interface TeamOption {
    id: string;
    name: string;
    shortName: string | null;
    memberIds: string[];
}

export function markTeamColumns(resultItems: HTMLLIElement[], sides: TeamOption[]): void;
