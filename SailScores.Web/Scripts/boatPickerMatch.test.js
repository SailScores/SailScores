import { classifyPastedEntry, describePasteOutcome } from './boatPickerMatch.js';

const boats = [
    { id: 'a', sailNumber: '101' },
    { id: 'b', sailNumber: 'USA 202', alternativeSailNumber: '9' },
    { id: 'c', sailNumber: '303' },
    { id: 'd', sailNumber: '303' }
];
const none = () => false;

describe('classifyPastedEntry', () => {
    test('one boat with the sail number is added', () => {
        expect(classifyPastedEntry('usa202', boats, none)).toEqual({ boat: boats[1] });
    });

    test('the alternative sail number is used when no sail number matches', () => {
        expect(classifyPastedEntry('9', boats, none)).toEqual({ boat: boats[1] });
    });

    test('no boat with the sail number asks', () => {
        expect(classifyPastedEntry('999', boats, none)).toEqual({ ask: 'notFound', choices: [] });
    });

    test('a boat already used asks', () => {
        expect(classifyPastedEntry('101', boats, b => b.id === 'a')).toEqual({ ask: 'alreadyUsed', choices: [] });
    });

    test('two boats with the sail number asks which, from those not used', () => {
        expect(classifyPastedEntry('303', boats, none)).toEqual({ ask: 'shared', choices: [boats[2], boats[3]] });
    });

    // The one not yet used is still a choice to confirm, as the race form has always done.
    test('two boats with the sail number, one used, still asks', () => {
        expect(classifyPastedEntry('303', boats, b => b.id === 'c')).toEqual({ ask: 'shared', choices: [boats[3]] });
    });
});

describe('describePasteOutcome', () => {
    test('counts, skipped and where it stopped', () => {
        expect(describePasteOutcome(['1', '2', '3', '4'], 1, ['2'], 2))
            .toBe('Added 1 of 4 pasted. Skipped: 2. Stopped at 3, so 2 not added: 3, 4.');
    });
});
