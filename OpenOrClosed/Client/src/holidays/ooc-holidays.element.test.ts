import { afterEach, describe, expect, it, vi } from 'vitest';
import { umbOpenModal } from '@umbraco-cms/backoffice/modal';
import { mount, type EditorConfig } from '../test/mount.js';
import { provideFakeRegistry, settle, type FakeRegistryOptions } from '../test/fake-registry.js';
import './ooc-holidays.element.js';
import type { OocHolidaysElement } from './ooc-holidays.element.js';
import type { Holiday, HolidaySchedule } from './holiday.js';

const TAG = 'ooc-holidays';

vi.mock('@umbraco-cms/backoffice/modal', async (importOriginal) => ({
    ...(await importOriginal<object>()),
    umbOpenModal: vi.fn(),
}));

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
    vi.mocked(umbOpenModal).mockReset();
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

describe('holidays editor: public holidays (#91)', () => {
    const MELBOURNE: EditorConfig = { timeZone: 'Australia/Melbourne' };

    async function mountWithRegistry(value: unknown, config: EditorConfig = MELBOURNE, registry: FakeRegistryOptions = {}) {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-12-20T00:00:00Z'));

        const parent = document.createElement('div');
        document.body.appendChild(parent);
        const fake = provideFakeRegistry(parent, registry);
        const mounted = await mount<OocHolidaysElement>(TAG, { value, config: { ...config }, parent });
        await settle(mounted.element, 5);

        const section = () => mounted.$('ooc-public-holidays')!.shadowRoot!;
        const names = () => [...section().querySelectorAll('tr.region-row .name')].map((cell) => cell.textContent!.trim());
        const row = (name: string) =>
            [...section().querySelectorAll<HTMLElement>('tr.region-row')].find(
                (tr) => tr.querySelector('.name')!.textContent!.trim() === name,
            )!;
        const toggle = async (name: string, checked: boolean) => {
            const box = row(name).querySelector('uui-checkbox') as HTMLElement & { checked: boolean };
            box.checked = checked;
            box.dispatchEvent(new Event('change', { bubbles: true }));
            await settle(mounted.element);
        };
        const stored = () => mounted.element.value as HolidaySchedule;

        return { ...mounted, fake, section, names, row, toggle, stored };
    }

    const victoria = (extra: Partial<HolidaySchedule> = {}): HolidaySchedule => ({
        defaultHours: [],
        holidays: [],
        region: 'AU/VIC',
        ...extra,
    });

    it("names a substitute day's controls after the row, so each control's label is unique", async () => {
        const { section } = await mountWithRegistry(victoria());
        const labels = [...section().querySelectorAll('uui-checkbox')].map((box) => box.getAttribute('label'));

        expect(labels).toContain('Observe Boxing Day (substitute)');
        expect(new Set(labels).size).toBe(labels.length);
    });

    it("lists the region's public holidays, hiding other observances", async () => {
        const { names, fake } = await mountWithRegistry(victoria());

        expect(names()).toEqual(['Christmas Day', 'Boxing Day', 'Boxing Day (substitute)', "New Year's Day"]);
        expect(fake.calls.find((call) => call.method === 'regionHolidays')!.args).toEqual([
            'AU/VIC',
            '2026-12-20',
            '2027-12-20',
        ]);
    });

    it('shows other observances on request, unchecked', async () => {
        const { section, names, row, element } = await mountWithRegistry(victoria());

        const button = section().querySelector<HTMLElement>('.show-others')!;
        button.click();
        await settle(element);

        expect(names()).toContain('Term 4 holidays');
        expect((row('Term 4 holidays').querySelector('uui-checkbox') as unknown as { checked: boolean }).checked).toBe(false);
    });

    it('switching a public holiday off and on again stores and prunes the override', async () => {
        const { toggle, stored, changes, row } = await mountWithRegistry(victoria());

        await toggle('Boxing Day', false);
        expect(changes()).toBe(1);
        expect(stored().regionHolidays).toEqual([{ id: 'boxing-day', enabled: false }]);
        expect(row('Boxing Day').textContent).toContain('Normal hours');

        await toggle('Boxing Day', true);
        expect(stored().regionHolidays).toEqual([]);
    });

    it('switching an observance on stores enabled: true', async () => {
        const { section, toggle, stored, element } = await mountWithRegistry(victoria());
        section().querySelector<HTMLElement>('.show-others')!.click();
        await settle(element);

        await toggle('Term 4 holidays', true);

        expect(stored().regionHolidays).toEqual([{ id: 'term-4-holidays', enabled: true }]);
    });

    it('uses the Default region without marking the value changed', async () => {
        const { names, section, changes, stored } = await mountWithRegistry(
            { defaultHours: [], holidays: [] },
            { ...MELBOURNE, defaultRegion: 'AU/VIC' },
        );
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(names()).toContain('Christmas Day');
        expect(section().textContent).toContain("The data type's default region");
        expect(changes()).toBe(0);
        expect('region' in stored()).toBe(false);
    });

    it('a value saved before step 3 loads unchanged, with only the picker', async () => {
        const legacy = { defaultHours: [], holidays: [holiday('2099-12-25')] };
        const { names, section, changes, element } = await mountWithRegistry(legacy);
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(changes()).toBe(0);
        expect(names()).toEqual([]);
        expect(section().querySelector('ooc-region-picker')).not.toBeNull();
        expect(section().textContent).toContain('Pick a region to add its public holidays.');
        expect(JSON.stringify(element.value)).toBe(JSON.stringify(legacy));
    });

    it('picking "No region" writes region ""', async () => {
        const { section, stored, element } = await mountWithRegistry(victoria(), { ...MELBOURNE, defaultRegion: 'CN' });

        section()
            .querySelector('ooc-region-picker')!
            .dispatchEvent(new CustomEvent('region-change', { detail: { value: '' }, bubbles: true }));
        await settle(element);

        expect(stored().region).toBe('');
    });

    it('keeps the overrides when the region changes', async () => {
        const overrides = [{ id: 'boxing-day', enabled: false }];
        const { section, stored, element } = await mountWithRegistry(victoria({ regionHolidays: overrides }));

        section()
            .querySelector('ooc-region-picker')!
            .dispatchEvent(new CustomEvent('region-change', { detail: { value: 'CN' }, bubbles: true }));
        await settle(element);

        expect(stored().region).toBe('CN');
        expect(stored().regionHolidays).toEqual(overrides);
    });

    it("an older region's response never replaces a newer one", async () => {
        const { element, fake, names } = await mountWithRegistry(victoria());

        fake.hold();
        element.value = victoria({ region: 'CN' });
        await settle(element);
        element.value = victoria({ region: 'AU/VIC' });
        await settle(element);
        fake.release();

        // AU/VIC answers first, then the stale CN response arrives.
        fake.held[1]();
        await settle(element);
        fake.held[0]();
        await settle(element);

        expect(names()).toEqual(['Christmas Day', 'Boxing Day', 'Boxing Day (substitute)', "New Year's Day"]);
    });

    it('shows the saved region and overrides read-only when the registry fails', async () => {
        const { section, names, $, element } = await mountWithRegistry(
            victoria({ regionHolidays: [{ id: 'boxing-day', enabled: false }] }),
            MELBOURNE,
            { fail: true },
        );

        expect(names()).toEqual([]);
        expect(section().textContent).toContain("Public holiday data couldn't be loaded");
        expect(section().textContent).toContain('AU/VIC');
        expect(section().textContent).toContain('boxing-day');

        vi.mocked(umbOpenModal).mockResolvedValue({ holiday: { ...holiday('2026-12-31'), name: 'Shutdown' } } as never);
        const add = [...element.shadowRoot!.querySelectorAll<HTMLElement>('uui-button')].find((button) =>
            button.textContent!.includes('Add holiday'),
        )!;
        add.click();
        await settle(element);

        expect((element.value as HolidaySchedule).holidays.map((h) => h.name)).toEqual(['Shutdown']);
        expect($('ooc-public-holidays')).not.toBeNull();
    });

    it('a region whose list fails can still be changed', async () => {
        const { section, stored, element } = await mountWithRegistry(
            victoria({ region: 'XX/GONE', regionHolidays: [{ id: 'boxing-day', enabled: false }] }),
            MELBOURNE,
            { failRegionHolidays: true },
        );

        expect(section().textContent).toContain("Public holiday data couldn't be loaded");
        expect(section().textContent).toContain('boxing-day');
        const picker = section().querySelector('ooc-region-picker');
        expect(picker).not.toBeNull();

        picker!.dispatchEvent(new CustomEvent('region-change', { detail: { value: 'CN' }, bubbles: true }));
        await settle(element);

        expect(stored().region).toBe('CN');
    });

    it('editing a region holiday opens the dialog in region mode and stores the hours', async () => {
        const { row, stored, element } = await mountWithRegistry(victoria());
        vi.mocked(umbOpenModal).mockImplementation((async (_host: unknown, _token: unknown, args: { data: { holiday: Holiday } }) => ({
            holiday: { ...args.data.holiday, hoursMode: 'closed', daysAfter: 1 },
        })) as never);

        row('Christmas Day').querySelector<HTMLElement>('.edit')!.click();
        await settle(element);

        const data = (vi.mocked(umbOpenModal).mock.calls[0][2] as { data: Record<string, unknown> }).data;
        expect(data.region).toEqual({
            id: 'christmas-day',
            name: 'Christmas Day',
            start: '2026-12-25',
            end: '2026-12-25',
            type: 'public',
        });
        expect(stored().regionHolidays).toEqual([{ id: 'christmas-day', daysAfter: 1, hoursMode: 'closed' }]);
    });

    it('disabled rows have no edit button', async () => {
        const { row } = await mountWithRegistry(victoria({ regionHolidays: [{ id: 'boxing-day', enabled: false }] }));

        expect(row('Boxing Day').querySelector('.edit')).toBeNull();
        expect(row('Christmas Day').querySelector('.edit')).not.toBeNull();
    });
});

describe('holidays editor: rule and region-reference rows (#91)', () => {
    const own = (name: string, extra: Partial<Holiday>): Holiday => ({ ...holiday('2026-01-01'), name, ...extra });

    const preview: FakeRegistryOptions['preview'] = (request) => {
        if (request.regionHoliday?.id === 'gone') return { status: 'missing', reason: null, occurrences: [] };
        if (request.rule === 'last sunday in every month') {
            return { status: 'ok', reason: null, occurrences: [{ start: '2026-12-27', end: '2026-12-27' }] };
        }
        if (request.rule === 'easter -2') {
            return { status: 'ok', reason: null, occurrences: [{ start: '2027-03-26', end: '2027-03-29' }] };
        }
        return { status: 'ok', reason: null, occurrences: [] };
    };

    async function mountList(holidays: Holiday[], registry: FakeRegistryOptions = { preview }) {
        vi.useFakeTimers({ toFake: ['Date'] });
        vi.setSystemTime(new Date('2026-12-20T00:00:00Z'));
        const parent = document.createElement('div');
        document.body.appendChild(parent);
        const fake = provideFakeRegistry(parent, registry);
        const mounted = await mount<OocHolidaysElement>(TAG, {
            value: { defaultHours: [], holidays },
            config: { timeZone: 'Australia/Melbourne' },
            parent,
        });
        await settle(mounted.element, 6);

        const cells = (name: string) => {
            const row = mounted
                .$$<HTMLTableRowElement>('tr.row')
                .find((tr) => tr.querySelector('.row-action')!.textContent!.trim() === name)!;
            return [...row.querySelectorAll('td')].map((td) => td.textContent!.replace(/\s+/g, ' ').trim());
        };
        return { ...mounted, fake, cells };
    }

    it('heads the column Repeats', async () => {
        const { $$ } = await mountList([own('Stocktake', {})]);

        expect($$('th').map((th) => th.textContent!.trim())).toContain('Repeats');
    });

    it('describes a weekday rule in words with its next date', async () => {
        const { cells } = await mountList([own('Market', { rule: 'last sunday in every month' })]);

        expect(cells('Market')[2]).toBe('Last Sunday of every month');
        expect(cells('Market')[1]).toMatch(/Dec 27, 2026|27 Dec 2026/);
    });

    it('describes Easter offsets and dates', async () => {
        const { cells } = await mountList([
            own('Easter', { rule: 'easter -2' }),
            own('Sunday', { rule: 'easter' }),
            own('Monday', { rule: 'easter 1' }),
            own('Boxing', { rule: '12-26' }),
            own('Fortnight', { rule: 'every 2 weeks since 2027-01-07' }),
        ]);

        expect(cells('Easter')[2]).toBe('2 days before Easter');
        expect(cells('Easter')[1]).toMatch(/Mar 26, 2027|26 Mar 2027/);
        expect(cells('Sunday')[2]).toBe('Easter Sunday');
        expect(cells('Monday')[2]).toBe('1 day after Easter');
        expect(cells('Boxing')[2]).toBe('Every year on 26 December');
        expect(cells('Fortnight')[2]).toMatch(/^Every 2 weeks from (Thu, Jan 7, 2027|Thu 7 Jan 2027)$/);
    });

    it('shows a custom rule as it is, and a missing next date as —', async () => {
        const { cells } = await mountList([own('Odd', { rule: 'easter -2 P4D' })]);

        expect(cells('Odd')[2]).toBe('Rule: easter -2 P4D');
        expect(cells('Odd')[1]).toBe('—');
    });

    it("names the region a reference comes from", async () => {
        const { cells } = await mountList([own('CNY', { regionHoliday: { region: 'CN', id: 'spring-festival' } })]);

        expect(cells('CNY')[2]).toBe("From China's public holidays");
    });

    it('warns under the name when the referenced holiday is gone', async () => {
        const { cells } = await mountList([own('Old', { regionHoliday: { region: 'CN', id: 'gone' } })]);

        expect(cells('Old')[0]).toContain("This holiday is no longer in that region's list");
    });

    it('asks once per row, a year ahead', async () => {
        const { fake, element } = await mountList([own('Market', { rule: 'last sunday in every month', daysAfter: 1 })]);
        element.requestUpdate();
        await settle(element);

        const previews = fake.calls.filter((call) => call.method === 'preview');
        expect(previews).toHaveLength(1);
        expect(previews[0].args[0]).toEqual({
            rule: 'last sunday in every month',
            daysBefore: 0,
            daysAfter: 1,
            years: 1,
            from: '2026-12-20',
        });
    });

    it('Remove expired keeps rule and reference holidays', async () => {
        const { $$, element } = await mountList([
            own('Gone', { start: '2025-01-01', end: '2025-01-01' }),
            own('Market', { rule: 'last sunday in every month', start: '2000-01-01', end: '2000-01-01' }),
            own('CNY', { regionHoliday: { region: 'CN', id: 'spring-festival' }, start: '2000-01-01', end: '2000-01-01' }),
        ]);

        $$('uui-button').find((button) => button.textContent!.includes('Remove expired'))!.click();
        await settle(element);

        expect((element.value as HolidaySchedule).holidays.map((h) => h.name).sort()).toEqual(['CNY', 'Market']);
    });

    it('shows the extra days of a fixed holiday beside its dates', async () => {
        const { cells } = await mountList([
            own('Easter weekend', { start: '2027-03-26', end: '2027-03-26', daysBefore: 1, daysAfter: 3 }),
        ]);

        expect(cells('Easter weekend')[1]).toBe('2027-03-26 (1 day before, 3 days after)');
    });

    it('a failing registry shows — and the fixed rows still work', async () => {
        const { cells, changes } = await mountList(
            [own('Market', { rule: 'last sunday in every month' }), own('Stocktake', { start: '2026-12-29', end: '2026-12-30' })],
            { fail: true },
        );

        expect(cells('Market')[1]).toBe('—');
        expect(cells('Market')[2]).toBe('Last Sunday of every month');
        expect(cells('Stocktake')[1]).toBe('2026-12-29 – 2026-12-30');
        expect(changes()).toBe(0);
    });

    it('loading the list marks nothing changed', async () => {
        const { changes } = await mountList([
            own('Market', { rule: 'last sunday in every month' }),
            own('CNY', { regionHoliday: { region: 'CN', id: 'spring-festival' } }),
        ]);
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(changes()).toBe(0);
    });
});
