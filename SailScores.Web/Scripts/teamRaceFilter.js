// The team filter above a team racing stage's race cards (teamRaceFilterPage.ts): which races a
// team sailed, and the address that names the team. Kept free of the DOM so Jest can test it.
// Types are in teamRaceFilter.d.ts.

// Whether a race card is for the team. teamIds is the card's data-team-race value, its port
// and starboard teams' ids separated by a space; a blank teamId means every team.
export function raceIsFor(teamIds, teamId) {
    if (!teamId) {
        return true;
    }
    return (teamIds ?? "").split(/\s+/).some(id => id.toLowerCase() === teamId.toLowerCase());
}

// The filter's key that a "?team=" value names, ignoring case and spaces at either end; "" for
// a blank value or no such team.
export function findTeamKey(keys, value) {
    const wanted = (value ?? "").trim().toLowerCase();
    if (!wanted) {
        return "";
    }
    return (keys ?? []).find(k => (k ?? "").trim().toLowerCase() === wanted) ?? "";
}

// The page's address with the team parameter set to key, or taken out for a blank key. Other
// parameters and any #fragment stay.
export function teamFilterUrl(href, parameter, key) {
    const url = new URL(href);
    if (key) {
        url.searchParams.set(parameter, key);
    } else {
        url.searchParams.delete(parameter);
    }
    return url.toString();
}
