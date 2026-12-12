import { describe, expect, it } from 'vitest';
import { sortByDate } from './sort-days.js';

describe('sortByDate', () => {
    it('orders entries chronologically regardless of insertion order', () => {
        const sorted = sortByDate([
            { date: '2026-12-25' },
            { date: '2027-01-01' },
            { date: '2026-12-26' },
        ]);

        expect(sorted.map((d) => d.date)).toEqual(['2026-12-25', '2026-12-26', '2027-01-01']);
    });

    it('keeps entries that have no date yet at the bottom', () => {
        const sorted = sortByDate([{ date: null }, { date: '2026-12-26' }, { date: '' }, { date: '2026-12-25' }]);

        expect(sorted.map((d) => d.date)).toEqual(['2026-12-25', '2026-12-26', null, '']);
    });

    it('is stable for equal dates', () => {
        const sorted = sortByDate([
            { date: '2026-12-25', id: 'a' },
            { date: '2026-12-25', id: 'b' },
        ]);

        expect(sorted.map((d) => d.id)).toEqual(['a', 'b']);
    });

    it('compares calendar dates, ignoring any time that came with them', () => {
        const sorted = sortByDate([{ date: '2026-12-26T00:00:00' }, { date: '2026-12-25T23:59:59' }]);

        expect(sorted.map((d) => d.date)).toEqual(['2026-12-25T23:59:59', '2026-12-26T00:00:00']);
    });
});
