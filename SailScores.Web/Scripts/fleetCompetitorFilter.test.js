import {
    matchesFilter,
    competitorsMatching,
    buildFleetMembers,
    matchPastedCompetitors
} from './fleetCompetitorFilter.js';

const competitors = [
    { id: 'a', boatClassId: 'mc', isActive: true, sailNumber: '101' },
    { id: 'b', boatClassId: 'mc', isActive: false, sailNumber: '102' },
    { id: 'c', boatClassId: 'm15', isActive: true, sailNumber: '201', alternativeSailNumber: 'USA 9' },
    { id: 'd', boatClassId: 'm15', isActive: true, sailNumber: '300' },
    { id: 'e', boatClassId: 'mc', isActive: true, sailNumber: '300' }
];

const fleets = buildFleetMembers([
    { id: 'wed', competitorIds: ['a', 'c'] },
    { id: 'empty', competitorIds: [] }
]);

describe('competitorsMatching', () => {
    test('no filter matches everyone', () => {
        expect(competitorsMatching(competitors, {}, fleets)).toEqual(['a', 'b', 'c', 'd', 'e']);
    });

    test('class filter', () => {
        expect(competitorsMatching(competitors, { classId: 'mc' }, fleets)).toEqual(['a', 'b', 'e']);
    });

    test('active and inactive status', () => {
        expect(competitorsMatching(competitors, { status: 'active' }, fleets)).toEqual(['a', 'c', 'd', 'e']);
        expect(competitorsMatching(competitors, { status: 'inactive' }, fleets)).toEqual(['b']);
    });

    test('fleet filter uses the fleet members', () => {
        expect(competitorsMatching(competitors, { fleetId: 'wed' }, fleets)).toEqual(['a', 'c']);
        expect(competitorsMatching(competitors, { fleetId: 'empty' }, fleets)).toEqual([]);
    });

    test('an unknown fleet matches nobody', () => {
        expect(competitorsMatching(competitors, { fleetId: 'gone' }, fleets)).toEqual([]);
    });

    test('filters combine', () => {
        expect(competitorsMatching(competitors, { classId: 'mc', fleetId: 'wed', status: 'active' }, fleets))
            .toEqual(['a']);
    });
});

describe('matchesFilter', () => {
    test('a missing competitor never matches', () => {
        expect(matchesFilter(null, {}, fleets)).toBe(false);
    });
});

describe('matchPastedCompetitors', () => {
    test('matches sail numbers in pasted order, each once', () => {
        expect(matchPastedCompetitors('201\n101\n201', competitors))
            .toEqual({ ids: ['c', 'a'], unknown: [], ambiguous: [] });
    });

    test('matches an alternative sail number, ignoring case and spaces', () => {
        expect(matchPastedCompetitors('usa9', competitors).ids).toEqual(['c']);
    });

    test('reports unknown and shared sail numbers', () => {
        expect(matchPastedCompetitors('101\t999\n300', competitors))
            .toEqual({ ids: ['a'], unknown: ['999'], ambiguous: ['300'] });
    });

    test('a shared sail number with one active boat picks the active boat', () => {
        const withOldBoat = [...competitors, { id: 'old', boatClassId: 'mc', isActive: false, sailNumber: '101' }];
        expect(matchPastedCompetitors('101', withOldBoat).ids).toEqual(['a']);
    });

    test('a shared sail number with no active boat is ambiguous', () => {
        const twoOld = [
            { id: 'x', boatClassId: 'mc', isActive: false, sailNumber: '7' },
            { id: 'y', boatClassId: 'mc', isActive: false, sailNumber: '7' }
        ];
        expect(matchPastedCompetitors('7', twoOld).ambiguous).toEqual(['7']);
    });

    test('blank text matches nothing', () => {
        expect(matchPastedCompetitors('  \n', competitors))
            .toEqual({ ids: [], unknown: [], ambiguous: [] });
    });
});
