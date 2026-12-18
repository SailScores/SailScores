/** @jest-environment jsdom */
import { markTeamColumns } from './teamRaceColumns.js';

const port = { id: 'p', name: 'Hyannis Port', shortName: 'HPT', memberIds: ['a', 'b'] };
const starboard = { id: 's', name: 'Pine Bluff', shortName: null, memberIds: ['c'] };

// The results list as the race form has it: each row a div whose first child is the place.
function results(rows) {
    document.body.innerHTML = '<div id="before"></div><ol id="results">'
        + rows.map(([id, place]) =>
            `<li data-competitor-id="${id}"><div><span class="race-place">${place}</span><span class="sail-number">${id}</span></div></li>`)
            .join('')
        + '</ol>';
    return Array.from(document.querySelectorAll('#results li'));
}

// Each row's team columns as text: "port|starboard", "both:<place>", or "" without columns.
function columns(item) {
    const cols = item.querySelector('.team-cols');
    if (!cols) {
        return '';
    }
    const both = cols.querySelector('.team-col-both');
    if (both) {
        return `both:${both.textContent}`;
    }
    return `${cols.querySelector('.team-col-port').textContent}|${cols.querySelector('.team-col-starboard').textContent}`;
}

describe('markTeamColumns', () => {
    test('each boat\'s place in its team\'s column, after the row\'s first cell', () => {
        const items = results([['a', '1'], ['c', '2'], ['x', 'DNF']]);
        markTeamColumns(items, [port, starboard]);
        expect(items.map(columns)).toEqual(['1|', '|2', 'both:DNF']);
        expect(items[0].firstElementChild.children[1].className).toBe('team-cols');
        expect(items[0].querySelector('.badge').className).toBe('badge rounded-pill text-bg-secondary');
        expect(items[2].querySelector('.badge').className).toBe('badge rounded-pill text-bg-light');
        expect(items[2].querySelector('.team-cols').title).toBe('On neither team');
        expect(items[0].querySelector('.team-cols').title).toBe('');
        expect(document.getElementById('results').classList.contains('team-race-results')).toBe(true);
    });

    test('a header with each team\'s short name, or name, and its side', () => {
        markTeamColumns(results([['a', '1']]), [port, starboard]);
        const header = document.getElementById('teamResultsHeader');
        expect(header.nextElementSibling.id).toBe('results');
        expect(header.className).toBe('team-results-header small');
        expect(header.getAttribute('aria-hidden')).toBe('true');
        expect(header.hidden).toBe(false);
        const labels = header.querySelectorAll('.team-col .text-truncate');
        expect(Array.from(labels).map(l => l.textContent)).toEqual(['PHPT', 'Pine BluffS']);
        expect(Array.from(labels).map(l => l.title)).toEqual(['HPT', 'Pine Bluff']);
        expect(labels[0].firstElementChild.className).toBe('team-side-badge team-side-port');
        expect(labels[1].lastElementChild.className).toBe('team-side-badge team-side-starboard');
        expect(labels[1].firstElementChild.className).toBe('team-header-name');
    });

    test('marking again replaces the columns and keeps one header', () => {
        const items = results([['a', '1'], ['c', '2']]);
        markTeamColumns(items, [port, starboard]);
        items[0].querySelector('.race-place').textContent = '2';
        items[1].querySelector('.race-place').textContent = '1';
        markTeamColumns(items, [starboard, port]);
        expect(items.map(columns)).toEqual(['|2', '1|']);
        expect(items[0].querySelectorAll('.team-cols')).toHaveLength(1);
        expect(document.querySelectorAll('#teamResultsHeader')).toHaveLength(1);
        expect(document.getElementById('teamResultsHeader').textContent).toBe('PPine BluffHPTS');
    });

    test('without both teams the list is as for any race', () => {
        const items = results([['a', '1']]);
        markTeamColumns(items, [port, starboard]);
        markTeamColumns(items, [port]);
        expect(items.map(columns)).toEqual(['']);
        expect(document.getElementById('teamResultsHeader').hidden).toBe(true);
        expect(document.getElementById('results').classList.contains('team-race-results')).toBe(false);
    });

    test('no header is added until both teams are chosen', () => {
        markTeamColumns(results([['a', '1']]), []);
        expect(document.getElementById('teamResultsHeader')).toBeNull();
    });

    test('a row without its inner div is left alone', () => {
        document.body.innerHTML = '<ol id="results"><li data-competitor-id="a"></li></ol>';
        const items = Array.from(document.querySelectorAll('li'));
        markTeamColumns(items, [port, starboard]);
        expect(items[0].innerHTML).toBe('');
    });

    test('does nothing without the results list', () => {
        document.body.innerHTML = '';
        expect(() => markTeamColumns([], [port, starboard])).not.toThrow();
        expect(document.getElementById('teamResultsHeader')).toBeNull();
    });
});
