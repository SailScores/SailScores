// Heat entry on the race form (raceEditor.ts): which boats move up from the heat as the form
// stands, the badges on their rows and the note under the results. Kept apart from raceEditor so
// Jest can test it. Types are in heatEntry.d.ts.

// The boats moving up from this heat as the form stands, worked out as HmsPromotion does on the
// server: the first finishers (a place and no code, or TIE), as many as the promote count. When
// the count splits boats tied at the finish (TIE), the tie-break ranks decide; boats they can't
// separate are left to the race officer (a coin toss, HMS 1.5(a)). rows: the results in order,
// each { id, place, code } (code null for none).
export function heatPromotion(context, rows) {
    const result = { up: [], tied: [], tiedPlaces: 0, upOnTieBreak: [], beatenOnTieBreak: [] };
    for (const group of finishGroups(context, rows)) {
        const left = context.promoteCount - result.up.length;
        if (left <= 0) {
            break;
        }
        if (group.length <= left) {
            result.up.push(...group);
            continue;
        }
        splitDeadHeat(context, group, left, result);
        break;
    }
    return result;
}

// The finishers in order, each dead heat (a boat with a tie code and the boats it tied with
// ahead of it) as one group. Boats with another code, no place or no id don't finish here.
function finishGroups(context, rows) {
    const groups = [];
    for (const { id, place, code } of rows) {
        const isTie = code !== null && context.tieCodes.has(code.toUpperCase());
        if (!id || !(place > 0) || (code !== null && !isTie)) {
            continue;
        }
        if (isTie && groups.length > 0) {
            groups[groups.length - 1].push(id);
        } else {
            groups.push([id]);
        }
    }
    return groups;
}

// A dead heat across the last of the left places moving up: the tie-break ranks move up as
// many as they can separate, and the rest are tied for the race officer.
function splitDeadHeat(context, group, left, result) {
    const rank = (id) => context.tieBreakRanks.get(id) ?? Number.MAX_SAFE_INTEGER;
    // Array.prototype.sort is stable: boats with equal ranks stay in finishing order.
    const ordered = [...group].sort((a, b) => rank(a) - rank(b));
    const lastRank = rank(ordered[left - 1]);
    if (lastRank !== rank(ordered[left])) {
        result.upOnTieBreak = ordered.slice(0, left);
        result.beatenOnTieBreak = ordered.slice(left);
        result.up.push(...result.upOnTieBreak);
        return;
    }
    const start = ordered.findIndex(id => rank(id) === lastRank);
    result.tied = ordered.filter(id => rank(id) === lastRank);
    result.tiedPlaces = left - start;
    result.upOnTieBreak = ordered.slice(0, start);
    result.beatenOnTieBreak = start > 0 ? ordered.slice(start).filter(id => !result.tied.includes(id)) : [];
    result.up.push(...result.upOnTieBreak);
}

// Marks the first finishers that move up to the heat above (heatPromotion), and says what that
// means. Before the heat above has results, a boat that gets a code simply stops moving up and
// the next finisher takes its place. Once the heat above has results, a change here doesn't
// change that heat, so the note warns instead (HMS: a boat in the wrong heat is for the protest
// committee). codeOf: a result row's code, null for none.
export function markHeatPromotions(context, resultItems, codeOf) {
    if (!context?.promotes) {
        return;
    }
    const above = `${context.heatLabel} ${context.heatAboveName}`;
    const promotion = heatPromotion(context, resultItems.map(item => ({
        id: item.dataset.competitorId,
        place: Number.parseInt(item.dataset.place ?? '', 10),
        code: codeOf(item)
    })));
    const names = new Map();
    for (const item of resultItems) {
        const id = item.dataset.competitorId;
        if (id) {
            names.set(id, boatName(item));
            markRow(item, promotion, id, above);
        }
    }
    const note = document.getElementById('heatPromotionNote');
    if (!note) {
        return;
    }
    note.textContent = heatPromotionText(context, above, promotion, names);
    note.classList.toggle('text-warning-emphasis', noteWarns(context, promotion, Array.from(names.keys())));
}

// The row's sail number, else its boat's name.
function boatName(item) {
    return item.querySelector('.sail-number')?.textContent?.trim()
        || item.querySelector('.competitor-name')?.textContent?.trim() || '';
}

// The row's badge after its place: UP moving up, UP? tied for a place moving up, none otherwise.
function markRow(item, promotion, id, above) {
    const movesUp = promotion.up.includes(id);
    let badge = item.querySelector('.moves-up');
    if (!movesUp && !promotion.tied.includes(id)) {
        badge?.remove();
        return;
    }
    if (!badge) {
        badge = document.createElement('span');
        item.querySelector('.race-place')?.after(badge);
    }
    if (movesUp) {
        badge.className = 'badge text-bg-warning ms-1 moves-up';
        badge.textContent = 'UP';
        badge.title = `Moves up to ${above}`;
    } else {
        badge.className = 'badge text-bg-secondary ms-1 moves-up';
        badge.textContent = 'UP?';
        badge.title = `Tied for a place moving up to ${above}: the race officer decides`;
    }
}

// The note warns of a tie for the race officer, or of results here that don't match the heat
// above's. ids: the boats in this heat's results.
function noteWarns(context, promotion, ids) {
    if (promotion.tied.length > 0) {
        return true;
    }
    if (!context.heatAboveHasResults) {
        return false;
    }
    const mayBeUp = (id) => promotion.up.includes(id) || promotion.tied.includes(id);
    return promotion.up.some(id => !context.heatAboveIds.has(id))
        || ids.some(id => context.heatAboveIds.has(id) && !mayBeUp(id));
}

// The note under the results. above: the heat above's title ("Heat A"). names: each boat's sail
// number (or name), in results order.
export function heatPromotionText(context, above, promotion, names) {
    const list = (ids) => ids.map(id => names.get(id) || '?').join(', ');
    const ties = tieNotes(promotion, above, list);
    if (context.heatAboveHasResults) {
        return heatAboveText(context, above, promotion, names, list, ties);
    }
    if (promotion.up.length === 0 && promotion.tied.length === 0) {
        return `The first ${context.promoteCount} finishers move up to ${above}.`;
    }
    return (movingUpText(context, above, promotion.up, names, list) + ties).trim();
}

// Who moved up on the tie-break, and who's tied for the race officer; each note starts with a
// space.
function tieNotes(promotion, above, list) {
    let ties = '';
    if (promotion.upOnTieBreak.length > 0 && promotion.beatenOnTieBreak.length > 0) {
        ties += ` ${list(promotion.upOnTieBreak)} ${verb(promotion.upOnTieBreak, 'moves', 'move')} up `
            + `ahead of ${list(promotion.beatenOnTieBreak)} on the tie-break (HMS 1.5(a)).`;
    }
    if (promotion.tied.length > 0) {
        const places = promotion.tiedPlaces === 1 ? 'place' : `${promotion.tiedPlaces} places`;
        ties += ` ${list(promotion.tied)} are tied for the last ${places} moving up, and the tie-break `
            + `doesn't separate them: the race officer decides (a coin toss). Enter the boat that moves up in ${above}.`;
    }
    return ties;
}

// Once the heat above has results: the boats that moved up, or how this heat's results differ
// from that heat's boats.
function heatAboveText(context, above, promotion, names, list, ties) {
    const upIds = promotion.up;
    const notInAbove = upIds.filter(id => !context.heatAboveIds.has(id));
    const inAboveNotUp = Array.from(names.keys())
        .filter(id => context.heatAboveIds.has(id) && !upIds.includes(id) && !promotion.tied.includes(id));
    if (notInAbove.length === 0 && inAboveNotUp.length === 0) {
        const movedUp = [...upIds, ...promotion.tied.filter(id => context.heatAboveIds.has(id))];
        return movedUp.length > 0 ? `Moved up to ${above}: ${list(movedUp)}.` : '';
    }
    const parts = [];
    if (notInAbove.length > 0) {
        parts.push(`${list(notInAbove)} would move up but ${verb(notInAbove, 'is', 'are')} not in ${above}`);
    }
    if (inAboveNotUp.length > 0) {
        parts.push(`${list(inAboveNotUp)} sailed in ${above}`);
    }
    return `${above} has results: ${parts.join('; ')}. Saving this doesn't change ${above}. `
        + 'A boat that sailed in the wrong heat is for the protest committee.' + ties;
}

// The boats moving up, and which of them replace boats moving up when the heat was last saved.
function movingUpText(context, above, upIds, names, list) {
    let text = upIds.length > 0 ? `Moving up to ${above}: ${list(upIds)}.` : '';
    const nowUp = upIds.filter(id => !context.savedMovingUpIds.includes(id));
    const noLongerUp = context.savedMovingUpIds.filter(id => !upIds.includes(id) && names.has(id));
    if (nowUp.length > 0 && noLongerUp.length > 0) {
        text += ` ${list(nowUp)} now ${verb(nowUp, 'moves', 'move')} up instead of ${list(noLongerUp)}.`;
    }
    return text;
}

function verb(ids, one, many) {
    return ids.length === 1 ? one : many;
}
