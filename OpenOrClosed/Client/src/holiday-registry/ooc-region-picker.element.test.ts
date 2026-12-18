import { afterEach, describe, expect, it } from 'vitest';
import { fire } from '../test/mount.js';
import { provideFakeRegistry, settle } from '../test/fake-registry.js';
import './ooc-region-picker.element.js';
import type { OocRegionPickerElement } from './ooc-region-picker.element.js';

afterEach(() => {
    document.body.innerHTML = '';
});

async function mountPicker(value = '', { allowNone = false, fail = false } = {}) {
    const parent = document.createElement('div');
    document.body.appendChild(parent);
    provideFakeRegistry(parent, { fail });

    const element = document.createElement('ooc-region-picker') as OocRegionPickerElement;
    element.value = value;
    element.allowNone = allowNone;
    const emitted: string[] = [];
    element.addEventListener('region-change', (event) => emitted.push((event as CustomEvent<{ value: string }>).detail.value));
    parent.appendChild(element);
    await settle(element);

    const level = (index: number) => element.shadowRoot!.querySelector<HTMLElement>(`uui-combobox[data-level="${index}"]`);
    return { element, emitted, level };
}

describe('region picker', () => {
    it('chooses a country, then a state', async () => {
        const { element, emitted, level } = await mountPicker();

        expect(level(1)).toBeNull();
        await fire(element, level(0)!, 'change', 'AU');
        expect(emitted).toEqual(['AU']);

        await settle(element);
        expect(level(1)).not.toBeNull();
        await fire(element, level(1)!, 'change', 'AU/VIC');

        expect(emitted).toEqual(['AU', 'AU/VIC']);
    });

    it('offers "All of" the country first at the state level', async () => {
        const { element, emitted, level } = await mountPicker('AU/VIC');

        const options = [...level(1)!.querySelectorAll('uui-combobox-list-option')].map((o) => (o as unknown as { value: string }).value);
        expect(options[0]).toBe('AU');
        expect(level(1)!.textContent).toContain('All of Australia');

        await fire(element, level(1)!, 'change', 'AU');
        expect(emitted).toEqual(['AU']);
    });

    it('shows a stored lower-case path with both levels selected', async () => {
        const { level } = await mountPicker('au/vic');

        expect((level(0) as HTMLInputElement).value).toBe('AU');
        expect((level(1) as HTMLInputElement).value).toBe('AU/VIC');
    });

    it('offers "No region" when allowed, which emits ""', async () => {
        const { element, emitted, level } = await mountPicker('CN', { allowNone: true });

        expect(level(0)!.textContent).toContain('No region');
        await fire(element, level(0)!, 'change', '-');

        expect(emitted).toEqual(['']);
    });

    it('does not offer "No region" unless allowed', async () => {
        const { level } = await mountPicker();

        expect(level(0)!.textContent).not.toContain('No region');
    });

    it('shows the stored path and an error when the registry fails', async () => {
        const { element, level } = await mountPicker('AU/VIC', { fail: true });

        expect(level(0)).toBeNull();
        expect(element.shadowRoot!.textContent).toContain('AU/VIC');
        expect(element.shadowRoot!.textContent).toContain("couldn't be loaded");
    });

    it('never emits when the value is set from outside', async () => {
        const { element, emitted } = await mountPicker('AU');

        element.value = 'CN';
        await settle(element);

        expect(emitted).toEqual([]);
    });

    it('shows an unknown stored path as text', async () => {
        const { element } = await mountPicker('XX/YY');

        expect(element.shadowRoot!.textContent).toContain('XX/YY');
    });

    it("clearing a lower level keeps the level above (the combobox's ✕ sends '')", async () => {
        const { element, emitted, level } = await mountPicker('AU/VIC');

        await fire(element, level(1)!, 'change', '');

        expect(emitted).toEqual(['AU']);
    });

    it('clearing the country without "No region" changes nothing', async () => {
        const { element, emitted, level } = await mountPicker('CN');

        await fire(element, level(0)!, 'change', '');

        expect(emitted).toEqual([]);
        expect((level(0) as HTMLInputElement).value).toBe('CN');
    });
});
