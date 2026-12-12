import { raceIsFor, findTeamKey, teamFilterUrl } from './teamRaceFilter.js';

describe('raceIsFor', () => {
    const ids = 'aaa-1 bbb-2';

    test('no team shows every race', () => {
        expect(raceIsFor(ids, '')).toBe(true);
        expect(raceIsFor(ids, undefined)).toBe(true);
    });

    test('port or starboard team', () => {
        expect(raceIsFor(ids, 'aaa-1')).toBe(true);
        expect(raceIsFor(ids, 'BBB-2')).toBe(true);
    });

    test('another team', () => {
        expect(raceIsFor(ids, 'ccc-3')).toBe(false);
        expect(raceIsFor(undefined, 'ccc-3')).toBe(false);
    });
});

describe('findTeamKey', () => {
    const keys = ['HPT', 'PNB', 'Fox River Sailing Association'];

    test('ignores case and spaces', () => {
        expect(findTeamKey(keys, ' hpt ')).toBe('HPT');
        expect(findTeamKey(keys, 'fox river sailing association')).toBe('Fox River Sailing Association');
    });

    test('blank or unknown is no team', () => {
        expect(findTeamKey(keys, '')).toBe('');
        expect(findTeamKey(keys, null)).toBe('');
        expect(findTeamKey(keys, 'XYZ')).toBe('');
    });
});

describe('teamFilterUrl', () => {
    const page = 'http://localhost/LHYC/2026/fall-team-race';

    test('sets the team', () => {
        expect(teamFilterUrl(page, 'team', 'HPT')).toBe(page + '?team=HPT');
    });

    test('replaces the team and keeps other parameters and the fragment', () => {
        expect(teamFilterUrl(page + '?x=1&team=PNB#races', 'team', 'HPT')).toBe(page + '?x=1&team=HPT#races');
    });

    test('a blank key takes the team out', () => {
        expect(teamFilterUrl(page + '?team=HPT', 'team', '')).toBe(page);
    });

    test('escapes a name with spaces', () => {
        expect(teamFilterUrl(page, 'team', 'Fox River')).toBe(page + '?team=Fox+River');
    });
});
