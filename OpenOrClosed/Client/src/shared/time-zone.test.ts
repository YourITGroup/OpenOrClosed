import { describe, expect, it } from 'vitest';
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
});

describe('isKnownZone', () => {
    it('accepts IANA ids and rejects others', () => {
        expect(isKnownZone('Europe/London')).toBe(true);
        expect(isKnownZone('Sydney')).toBe(false);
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
