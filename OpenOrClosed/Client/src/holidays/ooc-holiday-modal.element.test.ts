import { afterEach, describe, expect, it, vi } from 'vitest';
import { provideFakeRegistry, settle, type FakeRegistryOptions } from '../test/fake-registry.js';
import './ooc-holiday-modal.element.js';
import type { OocHolidayModalElement } from './ooc-holiday-modal.element.js';
import type { OocHolidayModalData, OocHolidayModalValue } from './holiday-modal.token.js';
import type { Holiday } from './holiday.js';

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

    it('offers Remove, which returns null', async () => {
        const { button, element } = await mountModal({});
        const host = element as unknown as { updateValue: ReturnType<typeof vi.fn> };

        button('Remove')!.click();
        await settle(element);

        expect(host.updateValue).toHaveBeenCalledWith({ holiday: null });
    });
});
