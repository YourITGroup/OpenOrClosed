import { describe, expect, it } from 'vitest';
import { normalizeComments } from './normalize-comments.js';

describe('normalizeComments', () => {
    it('fills in comment keys that OpenOrClosed 3.x never stored', () => {
        const stored = JSON.parse('{"dayoftheweek":"Sunday","day":0,"isOpen":false,"hoursOfBusiness":[]}');

        const [day] = normalizeComments([stored]);

        expect(day.openComment).toBe('');
        expect(day.closedComment).toBe('');
        expect(day.dayoftheweek).toBe('Sunday');
    });

    it('fills in a missing comment on each set of hours', () => {
        const hours: { opensAt: string; closesAt: string; comment?: string } = { opensAt: '09:00:00', closesAt: '17:00:00' };
        const [day] = normalizeComments([{ isOpen: true, hoursOfBusiness: [hours] }]);

        expect(day.hoursOfBusiness![0].comment).toBe('');
    });

    it('treats null like missing but keeps real comments', () => {
        const [day] = normalizeComments([
            { isOpen: false, openComment: null, closedComment: 'Christmas', hoursOfBusiness: null },
        ]);

        expect(day.openComment).toBe('');
        expect(day.closedComment).toBe('Christmas');
        expect(day.hoursOfBusiness).toEqual([]);
    });

    it('does not mutate its input', () => {
        const stored = { isOpen: false, hoursOfBusiness: [] };
        normalizeComments([stored]);
        expect(stored).toEqual({ isOpen: false, hoursOfBusiness: [] });
    });
});
