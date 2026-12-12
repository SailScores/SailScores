// Types for teamRaceFilter.js, so teamRaceFilterPage.ts can import it.

export function raceIsFor(teamIds: string | undefined, teamId: string | undefined): boolean;
export function findTeamKey(keys: string[], value: string | null | undefined): string;
export function teamFilterUrl(href: string, parameter: string, key: string): string;
