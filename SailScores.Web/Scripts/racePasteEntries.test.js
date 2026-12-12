import { splitPastedEntries, normalizeSailNumber, findSailNumberMatches } from './racePasteEntries.js';

describe('splitPastedEntries', () => {
    test('splits lines and trims each entry', () => {
        expect(splitPastedEntries('  101 \n102\r\n 103')).toEqual(['101', '102', '103']);
    });

    test('splits spreadsheet cells left to right, then row by row', () => {
        expect(splitPastedEntries('101\t102\n103\t104\n')).toEqual(['101', '102', '103', '104']);
    });

    test('drops blank lines and empty cells', () => {
        expect(splitPastedEntries('101\n\n\t \n102\t\t')).toEqual(['101', '102']);
    });

    test('keeps spaces inside an entry', () => {
        expect(splitPastedEntries('USA 123\nCAN 7')).toEqual(['USA 123', 'CAN 7']);
    });

    test('returns nothing for empty text', () => {
        expect(splitPastedEntries('')).toEqual([]);
        expect(splitPastedEntries(null)).toEqual([]);
    });
});

describe('normalizeSailNumber', () => {
    test('ignores case and spaces but keeps leading zeros', () => {
        expect(normalizeSailNumber(' usa 123 ')).toBe('usa123');
        expect(normalizeSailNumber('0123')).toBe('0123');
        expect(normalizeSailNumber(null)).toBe('');
    });
});

describe('findSailNumberMatches', () => {
    const jane = { name: 'Jane', sailNumber: 'USA 123', alternativeSailNumber: '7' };
    const sam = { name: 'Sam', sailNumber: '7', alternativeSailNumber: null };
    const wei = { name: 'Wei', sailNumber: '200', alternativeSailNumber: 'B12' };
    const pat = { name: 'Pat', sailNumber: '200', alternativeSailNumber: null };
    const all = [jane, sam, wei, pat];

    test('matches a sail number ignoring case and spaces', () => {
        expect(findSailNumberMatches('usa123', all)).toEqual([jane]);
    });

    test('prefers a sail number over an alternative sail number', () => {
        expect(findSailNumberMatches('7', all)).toEqual([sam]);
    });

    test('falls back to the alternative sail number', () => {
        expect(findSailNumberMatches('b 12', all)).toEqual([wei]);
    });

    test('returns every boat sharing a sail number', () => {
        expect(findSailNumberMatches('200', all)).toEqual([wei, pat]);
    });

    test('does not treat leading zeros as equal', () => {
        expect(findSailNumberMatches('0200', all)).toEqual([]);
    });

    test('returns nothing without competitors or an entry', () => {
        expect(findSailNumberMatches('200', undefined)).toEqual([]);
        expect(findSailNumberMatches('  ', all)).toEqual([]);
    });
});
