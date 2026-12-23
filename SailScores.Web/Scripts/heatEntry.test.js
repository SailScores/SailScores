/** @jest-environment jsdom */
import { heatPromotion, heatPromotionText, markHeatPromotions } from './heatEntry.js';

// A heat whose first finishers move up to Heat A; overrides change what a test needs.
function context(overrides = {}) {
    return {
        heatLabel: 'Heat',
        promotes: true,
        promoteCount: 2,
        heatAboveName: 'A',
        heatAboveHasResults: false,
        heatAboveIds: new Set(),
        savedMovingUpIds: [],
        heatBelowName: 'C',
        movingUpIds: new Set(),
        movingUpTiedIds: new Set(),
        tieBreakRanks: new Map(),
        tieCodes: new Set(['TIE']),
        expectedIds: new Set(),
        expectedFrom: '',
        expectedHint: '',
        ...overrides
    };
}

const row = (id, place, code = null) => ({ id, place, code });
const promotion = (overrides = {}) =>
    ({ up: [], tied: [], tiedPlaces: 0, upOnTieBreak: [], beatenOnTieBreak: [], ...overrides });
const names = new Map([['a', '11'], ['b', '22'], ['c', '33'], ['d', '44']]);

describe('heatPromotion', () => {
    test('the first finishers, as many as the promote count', () => {
        const result = heatPromotion(context(), [row('a', 1), row('b', 2), row('c', 3)]);
        expect(result).toEqual(promotion({ up: ['a', 'b'] }));
    });

    test('a boat with a code, no place or no id does not move up', () => {
        const result = heatPromotion(context(), [
            row('a', 1, 'DNF'), row(undefined, 2), row('b', Number.NaN), row('c', 0), row('d', 3), row('e', 4)]);
        expect(result.up).toEqual(['d', 'e']);
    });

    test('a promote count of 0 moves nobody up', () => {
        expect(heatPromotion(context({ promoteCount: 0 }), [row('a', 1)]).up).toEqual([]);
    });

    test('a dead heat that fits moves up whole', () => {
        const result = heatPromotion(context({ promoteCount: 3 }), [row('a', 1), row('b', 2), row('c', 2, 'TIE')]);
        expect(result).toEqual(promotion({ up: ['a', 'b', 'c'] }));
    });

    test('the tie-break splits a dead heat across the last place up', () => {
        const ranks = new Map([['b', 1], ['c', 0]]);
        const result = heatPromotion(context({ tieBreakRanks: ranks }), [row('a', 1), row('b', 2), row('c', 2, 'tie')]);
        expect(result).toEqual(promotion({ up: ['a', 'c'], upOnTieBreak: ['c'], beatenOnTieBreak: ['b'] }));
    });

    test('a dead heat the tie-break cannot separate is left to the race officer', () => {
        const result = heatPromotion(context(), [row('a', 1), row('b', 2), row('c', 2, 'TIE'), row('d', 4)]);
        expect(result).toEqual(promotion({ up: ['a'], tied: ['b', 'c'], tiedPlaces: 1 }));
    });

    test('the tie-break separates some of a dead heat and leaves the rest tied', () => {
        const ranks = new Map([['a', 0], ['b', 1], ['c', 1], ['d', 2]]);
        const result = heatPromotion(context({ promoteCount: 2, tieBreakRanks: ranks }),
            [row('d', 1), row('c', 1, 'TIE'), row('b', 1, 'TIE'), row('a', 1, 'TIE')]);
        expect(result).toEqual(promotion({
            up: ['a'], tied: ['c', 'b'], tiedPlaces: 1, upOnTieBreak: ['a'], beatenOnTieBreak: ['d']
        }));
    });

    test('a tied boat with no rank loses to one with', () => {
        const ranks = new Map([['c', 3]]);
        const result = heatPromotion(context({ tieBreakRanks: ranks }), [row('a', 1), row('b', 2), row('c', 2, 'TIE')]);
        expect(result.up).toEqual(['a', 'c']);
    });

    test('TIE on the first finisher starts its own group', () => {
        const result = heatPromotion(context(), [row('a', 1, 'TIE'), row('b', 2)]);
        expect(result.up).toEqual(['a', 'b']);
    });
});

describe('heatPromotionText', () => {
    test('nobody moving up yet', () => {
        expect(heatPromotionText(context(), 'Heat A', promotion(), names))
            .toBe('The first 2 finishers move up to Heat A.');
    });

    test('the boats moving up', () => {
        expect(heatPromotionText(context(), 'Heat A', promotion({ up: ['a', 'b'] }), names))
            .toBe('Moving up to Heat A: 11, 22.');
    });

    test('a change from the boats moving up when last saved', () => {
        const saved = context({ savedMovingUpIds: ['b'] });
        expect(heatPromotionText(saved, 'Heat A', promotion({ up: ['a', 'c'] }), names))
            .toBe('Moving up to Heat A: 11, 33. 11, 33 now move up instead of 22.');
        expect(heatPromotionText(saved, 'Heat A', promotion({ up: ['b', 'c'] }), names))
            .toBe('Moving up to Heat A: 22, 33.');
    });

    test('a saved boat no longer in the results is not mentioned', () => {
        const saved = context({ savedMovingUpIds: ['x'] });
        expect(heatPromotionText(saved, 'Heat A', promotion({ up: ['a'] }), names))
            .toBe('Moving up to Heat A: 11.');
    });

    test('one boat moving up on the tie-break', () => {
        const p = promotion({ up: ['a', 'c'], upOnTieBreak: ['c'], beatenOnTieBreak: ['b'] });
        expect(heatPromotionText(context(), 'Heat A', p, names))
            .toBe('Moving up to Heat A: 11, 33. 33 moves up ahead of 22 on the tie-break (HMS 1.5(a)).');
    });

    test('boats tied for the last places moving up', () => {
        const p = promotion({ up: ['a'], tied: ['b', 'c', 'd'], tiedPlaces: 2, upOnTieBreak: [], beatenOnTieBreak: [] });
        expect(heatPromotionText(context({ promoteCount: 3 }), 'Heat A', p, names))
            .toBe('Moving up to Heat A: 11. 22, 33, 44 are tied for the last 2 places moving up, and the tie-break '
                + "doesn't separate them: the race officer decides (a coin toss). Enter the boat that moves up in Heat A.");
    });

    test('only tied boats, one place', () => {
        const p = promotion({ tied: ['a', 'b'], tiedPlaces: 1 });
        expect(heatPromotionText(context({ promoteCount: 1 }), 'Heat A', p, names))
            .toBe("11, 22 are tied for the last place moving up, and the tie-break doesn't separate them: "
                + 'the race officer decides (a coin toss). Enter the boat that moves up in Heat A.');
    });

    test('the heat above has results that agree', () => {
        const above = context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b']) });
        expect(heatPromotionText(above, 'Heat A', promotion({ up: ['a', 'b'] }), names))
            .toBe('Moved up to Heat A: 11, 22.');
    });

    test('the heat above has results and a tied boat sailed in it', () => {
        const above = context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b']) });
        const p = promotion({ up: ['a'], tied: ['b', 'c'], tiedPlaces: 1 });
        expect(heatPromotionText(above, 'Heat A', p, names)).toBe('Moved up to Heat A: 11, 22.');
    });

    test('the heat above has results and nobody moving up', () => {
        const above = context({ heatAboveHasResults: true });
        expect(heatPromotionText(above, 'Heat A', promotion(), names)).toBe('');
    });

    test('the heat above has results that disagree', () => {
        const above = context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'c']) });
        expect(heatPromotionText(above, 'Heat A', promotion({ up: ['a', 'b'] }), names))
            .toBe('Heat A has results: 22 would move up but is not in Heat A; 33 sailed in Heat A. '
                + "Saving this doesn't change Heat A. A boat that sailed in the wrong heat is for the protest committee.");
        expect(heatPromotionText(above, 'Heat A', promotion({ up: ['b', 'd'] }), names))
            .toBe('Heat A has results: 22, 44 would move up but are not in Heat A; 11, 33 sailed in Heat A. '
                + "Saving this doesn't change Heat A. A boat that sailed in the wrong heat is for the protest committee.");
    });

    test('the heat above has results that disagree, with a tie-break note', () => {
        const above = context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b']) });
        const p = promotion({ up: ['a', 'c'], upOnTieBreak: ['c'], beatenOnTieBreak: ['b'] });
        expect(heatPromotionText(above, 'Heat A', p, names))
            .toBe('Heat A has results: 33 would move up but is not in Heat A; 22 sailed in Heat A. '
                + "Saving this doesn't change Heat A. A boat that sailed in the wrong heat is for the protest committee."
                + ' 33 moves up ahead of 22 on the tie-break (HMS 1.5(a)).');
    });

    test('a boat without a name shows as ?', () => {
        expect(heatPromotionText(context(), 'Heat A', promotion({ up: ['a', 'z'] }), names))
            .toBe('Moving up to Heat A: 11, ?.');
    });
});

describe('markHeatPromotions', () => {
    // The results list as the race form has it: each row's place, sail number and code.
    function results(rows) {
        document.body.innerHTML = '<ol id="results">'
            + rows.map(([id, place, sail, code]) =>
                `<li data-competitor-id="${id}" data-place="${place}" data-code="${code ?? ''}">`
                + `<div><span class="race-place">${place}</span><span class="sail-number">${sail}</span></div></li>`)
                .join('')
            + '</ol><p id="heatPromotionNote"></p>';
        return Array.from(document.querySelectorAll('#results li'));
    }
    const codeOf = item => item.dataset.code || null;
    const badges = items => items.map(item => item.querySelector('.moves-up')?.textContent ?? '');
    const note = () => document.getElementById('heatPromotionNote');

    test('marks the boats moving up and writes the note', () => {
        const items = results([['a', 1, '11'], ['b', 2, '22'], ['c', 3, '33']]);
        markHeatPromotions(context(), items, codeOf);
        expect(badges(items)).toEqual(['UP', 'UP', '']);
        const badge = items[0].querySelector('.moves-up');
        expect(badge.className).toBe('badge text-bg-warning ms-1 moves-up');
        expect(badge.title).toBe('Moves up to Heat A');
        expect(badge.previousElementSibling.className).toBe('race-place');
        expect(note().textContent).toBe('Moving up to Heat A: 11, 22.');
        expect(note().classList.contains('text-warning-emphasis')).toBe(false);
    });

    test('a coded boat stops moving up and an old badge goes', () => {
        const items = results([['a', 1, '11'], ['b', 2, '22'], ['c', 3, '33']]);
        markHeatPromotions(context(), items, codeOf);
        items[1].dataset.code = 'DSQ';
        markHeatPromotions(context(), items, codeOf);
        expect(badges(items)).toEqual(['UP', '', 'UP']);
        expect(items[0].querySelectorAll('.moves-up')).toHaveLength(1);
    });

    test('tied boats get UP? and a warning note', () => {
        const items = results([['a', 1, '11'], ['b', 2, '22'], ['c', 2, '33', 'TIE']]);
        markHeatPromotions(context(), items, codeOf);
        expect(badges(items)).toEqual(['UP', 'UP?', 'UP?']);
        const badge = items[1].querySelector('.moves-up');
        expect(badge.className).toBe('badge text-bg-secondary ms-1 moves-up');
        expect(badge.title).toBe('Tied for a place moving up to Heat A: the race officer decides');
        expect(note().classList.contains('text-warning-emphasis')).toBe(true);
    });

    test('the note warns when the heat above disagrees, and not when it agrees', () => {
        let items = results([['a', 1, '11'], ['b', 2, '22'], ['c', 3, '33']]);
        markHeatPromotions(context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b']) }), items, codeOf);
        expect(note().classList.contains('text-warning-emphasis')).toBe(false);
        markHeatPromotions(context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'c']) }), items, codeOf);
        expect(note().classList.contains('text-warning-emphasis')).toBe(true);
        items = results([['a', 1, '11'], ['b', 2, '22']]);
        markHeatPromotions(context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b', 'x']) }), items, codeOf);
        expect(note().classList.contains('text-warning-emphasis')).toBe(false);
    });

    test('a boat in the heat above that is not moving up makes the note warn', () => {
        const items = results([['a', 1, '11'], ['b', 2, '22'], ['c', 3, '33']]);
        markHeatPromotions(context({ heatAboveHasResults: true, heatAboveIds: new Set(['a', 'b', 'c']) }), items, codeOf);
        expect(note().classList.contains('text-warning-emphasis')).toBe(true);
    });

    test('uses the name when there is no sail number', () => {
        document.body.innerHTML = '<ol><li data-competitor-id="a" data-place="1"><div><span class="race-place">1</span>'
            + '<span class="sail-number"> </span><span class="competitor-name">Swift</span></div></li></ol>'
            + '<p id="heatPromotionNote"></p>';
        markHeatPromotions(context(), Array.from(document.querySelectorAll('li')), codeOf);
        expect(note().textContent).toBe('Moving up to Heat A: Swift.');
    });

    test('does nothing for a heat that promotes nobody, or no heat', () => {
        const items = results([['a', 1, '11']]);
        markHeatPromotions(context({ promotes: false }), items, codeOf);
        markHeatPromotions(null, items, codeOf);
        expect(badges(items)).toEqual(['']);
        expect(note().textContent).toBe('');
    });

    test('marks the rows without a note element', () => {
        const items = results([['a', 1, '11']]);
        note().remove();
        markHeatPromotions(context(), items, codeOf);
        expect(badges(items)).toEqual(['UP']);
    });
});
