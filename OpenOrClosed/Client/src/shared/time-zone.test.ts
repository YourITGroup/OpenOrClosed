import { describe, expect, it, vi } from 'vitest';
import { isKnownZone, offsetLabel, readTimeZoneSettings, todayIn } from './time-zone.js';

describe('todayIn', () => {
    it("gives the zone's date", () => {
        expect(todayIn('Australia/Sydney', new Date('2026-12-13T21:30:00Z'))).toBe('2026-12-14');
    });

    it('without a zone matches the browser-local key', () => {
        const now = new Date('2026-12-13T21:30:00Z');
        const pad = (value: number) => String(value).padStart(2, '0');
        expect(todayIn(undefined, now)).toBe(`${now.getFullYear()}-${pad(now.getMonth() + 1)}-${pad(now.getDate())}`);
    });

    it('is a YYYY-MM-DD key with a zone and without one', () => {
        const now = new Date('2026-03-05T12:00:00Z');
        expect(todayIn('Europe/London', now)).toMatch(/^\d{4}-\d{2}-\d{2}$/);
        expect(todayIn(undefined, now)).toMatch(/^\d{4}-\d{2}-\d{2}$/);
    });

    // A locale's date pattern is CLDR data and has changed between ICU releases (en-CA among them),
    // so the key must be assembled from the parts rather than taken from a formatted string.
    it("does not depend on the locale's date pattern", () => {
        const Original = Intl.DateTimeFormat;
        const spy = vi.spyOn(Intl, 'DateTimeFormat').mockImplementation(function (
            locales?: string | string[],
            options?: Intl.DateTimeFormatOptions,
        ) {
            // A pattern the key must not be read from; formatToParts stays real.
            const formatter = new Original(locales, options);
            Object.defineProperty(formatter, 'format', { value: () => '12/14/2026' });
            return formatter;
        } as typeof Intl.DateTimeFormat);
        try {
            expect(todayIn('Australia/Sydney', new Date('2026-12-13T21:30:00Z'))).toBe('2026-12-14');
            expect(todayIn(undefined, new Date('2026-03-05T12:00:00Z'))).toMatch(/^2026-03-0[45]$/);
        } finally {
            spy.mockRestore();
        }
    });
});

describe('isKnownZone', () => {
    it('accepts IANA ids and rejects others', () => {
        expect(isKnownZone('Europe/London')).toBe(true);
        expect(isKnownZone('Sydney')).toBe(false);
    });

    // The server's TimeZoneInfo cannot resolve an offset, so the editor must not show one as applied.
    it('rejects offset-form ids', () => {
        expect(isKnownZone('+10:00')).toBe(false);
        expect(isKnownZone('-05:00')).toBe(false);
        expect(isKnownZone('+0530')).toBe(false);
    });
});

describe('offsetLabel', () => {
    it('follows daylight saving', () => {
        expect(offsetLabel('Australia/Sydney', new Date('2026-12-14T00:00:00Z'))).toBe('UTC+11:00');
        expect(offsetLabel('Australia/Sydney', new Date('2026-07-14T00:00:00Z'))).toBe('UTC+10:00');
        expect(offsetLabel('UTC', new Date('2026-07-14T00:00:00Z'))).toBe('UTC+00:00');
    });
});

describe('readTimeZoneSettings', () => {
    it('trims and drops blanks', () => {
        expect(
            readTimeZoneSettings([
                { alias: 'timeZone', value: ' Australia/Sydney ' },
                { alias: 'timeZoneProperty', value: '' },
            ]),
        ).toEqual({ timeZone: 'Australia/Sydney', timeZoneProperty: undefined });
    });

    it('copes with no config', () => {
        expect(readTimeZoneSettings(undefined)).toEqual({ timeZone: undefined, timeZoneProperty: undefined });
    });
});
