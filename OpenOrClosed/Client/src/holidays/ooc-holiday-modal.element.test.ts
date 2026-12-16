import { afterEach, describe, expect, it, vi } from 'vitest';
import { provideFakeRegistry, settle, type FakeRegistryOptions } from '../test/fake-registry.js';
import './ooc-holiday-modal.element.js';
import type { OocHolidayModalElement } from './ooc-holiday-modal.element.js';
import type { OocHolidayModalData, OocHolidayModalValue } from './holiday-modal.token.js';
import { todayIso, type Holiday } from './holiday.js';

afterEach(() => {
    document.body.innerHTML = '';
    vi.useRealTimers();
});

export const baseHoliday = (overrides: Partial<Holiday> = {}): Holiday => ({
    name: 'Stocktake',
    start: '2026-12-29',
    end: '2026-12-30',
    repeatYearly: false,
    hoursMode: 'default',
    hours: [],
    ...overrides,
});

export async function mountModal(data: Partial<OocHolidayModalData>, registry: FakeRegistryOptions = {}) {
    const parent = document.createElement('div');
    document.body.appendChild(parent);
    const fake = provideFakeRegistry(parent, registry);

    const element = document.createElement('ooc-holiday-modal') as OocHolidayModalElement;
    element.data = {
        holiday: baseHoliday(),
        defaultHours: [],
        presetHours: [],
        use24Hour: true,
        showAppointmentOnly: false,
        timeZone: 'Australia/Melbourne',
        ...data,
    };

    const values: OocHolidayModalValue[] = [];
    const host = element as unknown as {
        updateValue: (value: Partial<OocHolidayModalValue>) => void;
        _submitModal: () => void;
    };
    vi.spyOn(host, 'updateValue').mockImplementation((value) => values.push(value as OocHolidayModalValue));
    const submit = vi.spyOn(host, '_submitModal').mockImplementation(() => {});

    parent.appendChild(element);
    await settle(element);

    const $ = <T extends Element = HTMLElement>(selector: string) => element.shadowRoot!.querySelector<T>(selector);
    const $$ = <T extends Element = HTMLElement>(selector: string) => [...element.shadowRoot!.querySelectorAll<T>(selector)];
    const button = (label: string) => $$('uui-button').find((b) => b.getAttribute('label') === label);
    const setInput = async (selector: string, value: string, type: 'input' | 'change' = 'input') => {
        const input = $<HTMLInputElement>(selector)!;
        input.value = value;
        input.dispatchEvent(new Event(type, { bubbles: true }));
        await settle(element);
    };
    const save = async () => {
        button('Save')!.click();
        await settle(element);
    };
    const saved = () => values.at(-1)?.holiday;

    return { element, fake, $, $$, button, setInput, save, saved, submit };
}

describe('holiday dialog: region mode', () => {
    const region = { id: 'christmas-day', name: 'Christmas Day', start: '2026-12-25', end: '2026-12-25', type: 'public' };
    const regionHoliday = baseHoliday({ name: 'Christmas Day', start: '2026-12-25', end: '2026-12-25' });

    it('shows the name and dates as text, with no Remove', async () => {
        const { element, $$, button } = await mountModal({ holiday: regionHoliday, region });

        const text = element.shadowRoot!.textContent!;
        expect(text).toContain('Christmas Day');
        expect(text).toMatch(/Dec 25, 2026|25 Dec 2026/);
        expect(text).toContain('Dates come from the public holiday list.');
        expect($$('uui-input').some((input) => input.getAttribute('label') === 'Name')).toBe(false);
        expect($$('uui-input[type="date"]')).toHaveLength(0);
        expect(button('Remove')).toBeUndefined();
    });

    it('saves extra days and hours', async () => {
        const { setInput, button, save, saved, submit, element } = await mountModal({ holiday: regionHoliday, region });

        await setInput('uui-input.days-after', '2');
        button('Closed')!.click();
        await settle(element);
        await save();

        expect(submit).toHaveBeenCalledTimes(1);
        expect(saved()).toMatchObject({ name: 'Christmas Day', daysAfter: 2, hoursMode: 'closed' });
        expect(saved()).not.toHaveProperty('daysBefore');
    });

    it('clamps days to 0-366', async () => {
        const { setInput, save, saved } = await mountModal({ holiday: regionHoliday, region });

        await setInput('uui-input.days-before', '400');
        await setInput('uui-input.days-after', '-3');
        await save();

        expect(saved()).toMatchObject({ daysBefore: 366 });
        expect(saved()).not.toHaveProperty('daysAfter');
    });
});

describe('holiday dialog: own fixed holiday', () => {
    it('still edits name and dates and validates as before', async () => {
        const { setInput, save, saved, submit, element } = await mountModal({});

        await setInput('uui-input[label="Name"]', '');
        await save();
        expect(submit).not.toHaveBeenCalled();
        expect(element.shadowRoot!.textContent).toContain('A name is required');

        await setInput('uui-input[label="Name"]', 'Shutdown');
        await save();
        expect(submit).toHaveBeenCalledTimes(1);
        expect(saved()).toEqual(baseHoliday({ name: 'Shutdown' }));
    });

    it('shows and edits extra days, which widen fixed holidays too', async () => {
        const { $, setInput, save, saved } = await mountModal({ holiday: baseHoliday({ daysAfter: 3 }) });

        expect($<HTMLInputElement>('uui-input.days-after')!.value).toBe('3');
        await setInput('uui-input.days-after', '0');
        await save();

        expect(saved()).not.toHaveProperty('daysAfter');
    });

    it('offers Remove, which returns null', async () => {
        const { button, element } = await mountModal({});
        const host = element as unknown as { updateValue: ReturnType<typeof vi.fn> };

        button('Remove')!.click();
        await settle(element);

        expect(host.updateValue).toHaveBeenCalledWith({ holiday: null });
    });
});

describe('holiday dialog: rule holidays', () => {
    type Select = HTMLElement & { value: string };

    async function choose(
        m: Awaited<ReturnType<typeof mountModal>>,
        selector: string,
        value: string,
    ) {
        const select = m.$<Select>(selector)!;
        select.value = value;
        select.dispatchEvent(new Event('change', { bubbles: true }));
        await settle(m.element);
    }

    async function ruleMode(holiday?: Holiday) {
        const m = await mountModal(holiday ? { holiday } : {});
        if (!holiday?.rule) {
            m.button('A rule')!.click();
            await settle(m.element);
        }
        return m;
    }

    it('writes an Easter rule with extra days', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'easter');
        await m.setInput('uui-input.rule-offset', '-2');
        await m.setInput('uui-input.days-after', '3');
        await m.save();

        expect(m.submit).toHaveBeenCalledTimes(1);
        expect(m.saved()).toMatchObject({ name: 'Stocktake', rule: 'easter -2', daysAfter: 3, repeatYearly: false });
        expect(m.saved()).not.toHaveProperty('regionHoliday');
    });

    it('writes the last Monday of May as the contract form', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'weekday');
        await choose(m, 'uui-select.rule-nth', 'last');
        await choose(m, 'uui-select.rule-weekday', 'monday');
        await choose(m, 'uui-select.rule-in', '5');
        await m.save();

        expect(m.saved()?.rule).toBe('monday before 06-01');
    });

    it('writes the last Sunday of every month', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'weekday');
        await choose(m, 'uui-select.rule-nth', 'last');
        await choose(m, 'uui-select.rule-weekday', 'sunday');
        await choose(m, 'uui-select.rule-in', 'every');
        await m.save();

        expect(m.saved()?.rule).toBe('last sunday in every month');
    });

    it('writes every N weeks', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'everyWeeks');
        await m.setInput('uui-input.rule-weeks', '2');
        await m.setInput('uui-input.rule-since', '2027-01-07', 'change');
        await m.save();

        expect(m.saved()?.rule).toBe('every 2 weeks since 2027-01-07');
    });

    it('writes the same date each year', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'date');
        await choose(m, 'uui-select.rule-month', '12');
        await m.setInput('uui-input.rule-day', '26');
        await m.save();

        expect(m.saved()?.rule).toBe('12-26');
    });

    it('opens a stored rule in its controls', async () => {
        const m = await ruleMode(baseHoliday({ rule: '2nd tuesday in March' }));

        expect(m.$<Select>('uui-select.rule-kind')!.value).toBe('weekday');
        expect(m.$<Select>('uui-select.rule-nth')!.value).toBe('2');
        expect(m.$<Select>('uui-select.rule-weekday')!.value).toBe('tuesday');
        expect(m.$<Select>('uui-select.rule-in')!.value).toBe('3');
    });

    it('keeps a rule it cannot show, unchanged', async () => {
        const m = await ruleMode(baseHoliday({ rule: 'easter -2 P4D' }));

        expect(m.element.shadowRoot!.textContent).toContain("This holiday uses a rule this dialog can't show: easter -2 P4D");
        await m.save();

        expect(m.saved()?.rule).toBe('easter -2 P4D');
    });

    it('switching back to fixed dates drops the rule', async () => {
        const m = await ruleMode(baseHoliday({ rule: 'easter' }));

        m.button('Fixed dates')!.click();
        await settle(m.element);
        await m.save();

        expect(m.saved()).not.toHaveProperty('rule');
        expect(m.saved()).toMatchObject({ start: '2026-12-29', end: '2026-12-30' });
    });

    it('refuses an incomplete rule', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'weekday');
        await m.save();

        expect(m.submit).not.toHaveBeenCalled();
        expect(m.element.shadowRoot!.textContent).toContain('Finish the rule: every field is needed.');
    });

    it('asks the server for a preview of the rule', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'easter');
        await m.setInput('uui-input.rule-offset', '-2');
        await m.setInput('uui-input.days-after', '3');

        const preview = m.$('ooc-holiday-preview') as HTMLElement & { request: unknown };
        expect(preview.request).toEqual({
            rule: 'easter -2',
            daysBefore: 0,
            daysAfter: 3,
            years: 3,
            from: todayIso('Australia/Melbourne'),
        });
    });

    it('offers a 5th weekday only for every month', async () => {
        const m = await ruleMode();

        await choose(m, 'uui-select.rule-kind', 'weekday');
        await choose(m, 'uui-select.rule-in', '6');
        const values = () =>
            (m.$('uui-select.rule-nth') as unknown as { options: Array<{ value: string }> }).options.map((o) => o.value);
        expect(values()).not.toContain('5');

        await choose(m, 'uui-select.rule-in', 'every');
        expect(values()).toContain('5');
    });
});

describe('holiday dialog: a public holiday from any region', () => {
    type Select = HTMLElement & { value: string; options: Array<{ value: string; name: string }> };

    async function publicMode(holiday: Holiday = baseHoliday({ name: '' })) {
        const m = await mountModal({ holiday });
        if (!holiday.regionHoliday) {
            m.button('A public holiday')!.click();
            await settle(m.element);
        }
        return m;
    }

    async function pickRegion(m: Awaited<ReturnType<typeof mountModal>>, value: string) {
        m.$('ooc-region-picker')!.dispatchEvent(new CustomEvent('region-change', { detail: { value }, bubbles: true }));
        await settle(m.element, 5);
    }

    async function pickHoliday(m: Awaited<ReturnType<typeof mountModal>>, id: string) {
        const select = m.$<Select>('uui-select.region-holiday')!;
        select.value = id;
        select.dispatchEvent(new Event('change', { bubbles: true }));
        await settle(m.element);
    }

    it("lists a region's holidays over five years and stores the reference", async () => {
        const m = await publicMode();

        await pickRegion(m, 'CN');
        const call = m.fake.calls.find((c) => c.method === 'regionHolidays')!;
        const today = todayIso('Australia/Melbourne');
        expect(call.args[0]).toBe('CN');
        expect(call.args[1]).toBe(today);
        expect(String(call.args[2]).slice(0, 4)).toBe(String(Number(today.slice(0, 4)) + 5));
        expect(m.$<Select>('uui-select.region-holiday')!.options.map((o) => o.value)).toEqual([
            'new-year-s-day',
            'spring-festival',
        ]);

        await pickHoliday(m, 'spring-festival');
        expect(m.$<HTMLInputElement>('uui-input[label="Name"]')!.value).toBe('Spring Festival');
        await m.save();

        expect(m.submit).toHaveBeenCalledTimes(1);
        expect(m.saved()).toMatchObject({
            name: 'Spring Festival',
            regionHoliday: { region: 'CN', id: 'spring-festival' },
            repeatYearly: false,
        });
        expect(m.saved()).not.toHaveProperty('rule');
    });

    it('does not overwrite a name the editor typed', async () => {
        const m = await publicMode(baseHoliday({ name: 'Chinese New Year' }));

        await pickRegion(m, 'CN');
        await pickHoliday(m, 'spring-festival');

        expect(m.$<HTMLInputElement>('uui-input[label="Name"]')!.value).toBe('Chinese New Year');
    });

    it('replaces a name it filled in itself', async () => {
        const m = await publicMode();

        await pickRegion(m, 'CN');
        await pickHoliday(m, 'new-year-s-day');
        await pickHoliday(m, 'spring-festival');

        expect(m.$<HTMLInputElement>('uui-input[label="Name"]')!.value).toBe('Spring Festival');
    });

    it("replaces a saved reference's name when it is still the holiday's own name", async () => {
        const m = await publicMode(
            baseHoliday({ name: "New Year's Day", regionHoliday: { region: 'CN', id: 'new-year-s-day' } }),
        );

        await pickHoliday(m, 'spring-festival');

        expect(m.$<HTMLInputElement>('uui-input[label="Name"]')!.value).toBe('Spring Festival');
    });

    it("keeps a saved reference's renamed name when another holiday is picked", async () => {
        const m = await publicMode(
            baseHoliday({ name: 'New Year closure', regionHoliday: { region: 'CN', id: 'new-year-s-day' } }),
        );

        await pickHoliday(m, 'spring-festival');

        expect(m.$<HTMLInputElement>('uui-input[label="Name"]')!.value).toBe('New Year closure');
    });

    it('keeps a reference whose holiday is gone, with a warning', async () => {
        const reference = { region: 'CN', id: 'gone' };
        const m = await publicMode(baseHoliday({ name: 'Old', regionHoliday: reference }));

        expect(m.element.shadowRoot!.textContent).toContain("This holiday is no longer in that region's list");
        expect(m.$<Select>('uui-select.region-holiday')!.value).toBe('gone');
        await m.save();

        expect(m.saved()?.regionHoliday).toEqual(reference);
    });

    it('needs a holiday before saving', async () => {
        const m = await publicMode(baseHoliday({ name: 'Something' }));

        await pickRegion(m, 'CN');
        await m.save();

        expect(m.submit).not.toHaveBeenCalled();
        expect(m.element.shadowRoot!.textContent).toContain('Choose a region and one of its holidays.');
    });

    it('previews the reference', async () => {
        const m = await publicMode();

        await pickRegion(m, 'CN');
        await pickHoliday(m, 'spring-festival');
        await m.setInput('uui-input.days-before', '1');

        expect((m.$('ooc-holiday-preview') as HTMLElement & { request: unknown }).request).toEqual({
            regionHoliday: { region: 'CN', id: 'spring-festival' },
            daysBefore: 1,
            daysAfter: 0,
            years: 3,
            from: todayIso('Australia/Melbourne'),
        });
    });

    it('a new region clears the chosen holiday', async () => {
        const m = await publicMode();

        await pickRegion(m, 'CN');
        await pickHoliday(m, 'spring-festival');
        await pickRegion(m, 'AU/VIC');
        await m.save();

        expect(m.submit).not.toHaveBeenCalled();
    });
});
