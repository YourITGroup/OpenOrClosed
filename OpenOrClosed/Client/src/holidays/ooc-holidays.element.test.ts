import { afterEach, describe, expect, it, vi } from 'vitest';
import { mount, type EditorConfig } from '../test/mount.js';
import './ooc-holidays.element.js';
import type { OocHolidaysElement } from './ooc-holidays.element.js';
import type { Holiday, HolidaySchedule } from './holiday.js';

const TAG = 'ooc-holidays';

function mountEditor(value: HolidaySchedule, config?: EditorConfig) {
    return mount<OocHolidaysElement>(TAG, { value, config });
}

function holiday(start: string, end = start): Holiday {
    return { name: 'Holiday', start, end, repeatYearly: false, hoursMode: 'default', hours: [] };
}

type ZoneLine = HTMLElement & { state: Record<string, unknown>; updateComplete: Promise<unknown> };

afterEach(() => {
    document.body.innerHTML = '';
    vi.useRealTimers();
});

// Zone cases only: the schedule rules themselves are covered by holiday.test.ts.
describe('holidays editor: time zone (#93)', () => {
    it('shows the zone line', async () => {
        const { $ } = await mountEditor({ defaultHours: [], holidays: [] }, { timeZone: 'Australia/Sydney' });
        const line = $<ZoneLine>('ooc-time-zone-line')!;
        await line.updateComplete;

        expect(line.state).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType' });
        expect(line.shadowRoot!.querySelector('.line')).not.toBeNull();
        // Above the default-hours track.
        expect(line.compareDocumentPosition($('ooc-timeline')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('no zone settings, no line', async () => {
        const { $ } = await mountEditor({ defaultHours: [], holidays: [] });
        const line = $<ZoneLine>('ooc-time-zone-line');
        // Present but empty: a missing element would make the text check pass vacuously.
        expect(line).not.toBeNull();
        await line!.updateComplete;

        expect(line!.shadowRoot!.textContent!.trim()).toBe('');
    });

    it('zone line does not mark the value changed on load', async () => {
        const { changes } = await mountEditor({ defaultHours: [], holidays: [holiday('2099-12-25')] }, { timeZone: 'Australia/Sydney' });
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(changes()).toBe(0);
    });

    it("expired marking uses the zone's today", async () => {
        // 21:30 UTC on 13 December is the 14th in Sydney, but the 13th west of UTC+02:30.
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-12-13T21:30:00Z'));

        const schedule = { defaultHours: [], holidays: [holiday('2026-12-13'), holiday('2026-12-14')] };
        const sydney = await mountEditor(schedule, { timeZone: 'Australia/Sydney' });
        // The contrast keeps this independent of the test machine's zone.
        const newYork = await mountEditor(schedule, { timeZone: 'America/New_York' });

        const expired = (rows: HTMLElement[]) => rows.map((row) => row.classList.contains('expired'));
        expect(expired(sydney.$$('tr.row'))).toEqual([true, false]);
        expect(expired(newYork.$$('tr.row'))).toEqual([false, false]);
    });
});
