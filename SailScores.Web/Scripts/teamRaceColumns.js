// A team race's results on the race form (raceEditor.ts): each boat's place in its team's
// column. Kept apart from raceEditor so Jest can test it. Types are in teamRaceColumns.d.ts.

// With both teams chosen, each boat's place (or code) moves from the row's start into its team's
// column, port then starboard, under the teams' short names, as on the race card; a boat on
// neither team spans both, muted. Without them, the list is as for any race.
export function markTeamColumns(resultItems, sides) {
    const list = document.getElementById('results');
    if (!list) {
        return;
    }
    const on = sides.length === 2;
    list.classList.toggle('team-race-results', on);
    markTeamHeader(list, on ? sides : null);

    for (const item of resultItems) {
        const row = item.firstElementChild;
        item.querySelector('.team-cols')?.remove();
        if (on && row) {
            row.insertBefore(boatColumns(item, sides), row.children[1] ?? null);
        }
    }
}

// The header above the list, with each team's short name over its column; hidden without
// sides, and only added once there are.
function markTeamHeader(list, sides) {
    let header = document.getElementById('teamResultsHeader');
    if (sides && !header) {
        header = document.createElement('div');
        header.id = 'teamResultsHeader';
        header.className = 'team-results-header small';
        header.setAttribute('aria-hidden', 'true');
        list.before(header);
    }
    if (!header) {
        return;
    }
    header.hidden = !sides;
    if (sides) {
        header.replaceChildren(teamColumns(
            badgeLabel('port', sides[0].shortName || sides[0].name),
            badgeLabel('starboard', sides[1].shortName || sides[1].name)));
    }
}

// The row's place in its team's column; spanning both, muted, for a boat on neither team.
function boatColumns(item, sides) {
    const place = item.querySelector('.race-place')?.textContent ?? '';
    const id = item.dataset.competitorId ?? '';
    const side = sides.findIndex(t => t.memberIds.includes(id));
    const badge = (style) => {
        const span = document.createElement('span');
        span.className = `badge rounded-pill ${style}`;
        span.textContent = place;
        return span;
    };
    if (side < 0) {
        const cols = teamColumns(null, null, badge('text-bg-light'));
        cols.title = 'On neither team';
        return cols;
    }
    const mine = badge('text-bg-secondary');
    return side === 0 ? teamColumns(mine, null) : teamColumns(null, mine);
}

// The two team columns; with "both", one cell spans them.
function teamColumns(port, starboard, both = null) {
    const cols = document.createElement('div');
    cols.className = 'team-cols';
    const cell = (className, content) => {
        const span = document.createElement('span');
        span.className = className;
        if (content) {
            span.append(content);
        }
        return span;
    };
    if (both) {
        cols.append(cell('team-col team-col-both', both));
    } else {
        cols.append(cell('team-col team-col-port', port), cell('team-col team-col-starboard', starboard));
    }
    return cols;
}

// A team's short name with its side's dot outside it, as on the race card.
function badgeLabel(side, name) {
    const label = document.createElement('span');
    label.className = 'text-truncate';
    label.title = name;
    const dot = document.createElement('span');
    dot.className = `team-side-badge team-side-${side}`;
    dot.textContent = side === 'port' ? 'P' : 'S';
    // The name hides on a phone, leaving the dot over its side of the one narrow column.
    const text = document.createElement('span');
    text.className = 'team-header-name';
    text.textContent = name;
    if (side === 'port') {
        label.append(dot, text);
    } else {
        label.append(text, dot);
    }
    return label;
}
