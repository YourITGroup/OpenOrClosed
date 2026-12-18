import { afterEach, describe, expect, it } from 'vitest';
import { mount } from '../test/mount.js';
import { provideFakeRegistry, settle } from '../test/fake-registry.js';
import './ooc-property-editor-ui-holiday-region.element.js';
import type { OocPropertyEditorUiHolidayRegionElement } from './ooc-property-editor-ui-holiday-region.element.js';

afterEach(() => {
    document.body.innerHTML = '';
});

async function mountSetting(value?: string) {
    const parent = document.createElement('div');
    document.body.appendChild(parent);
    provideFakeRegistry(parent);
    const mounted = await mount<OocPropertyEditorUiHolidayRegionElement>('ooc-property-editor-ui-holiday-region', {
        value,
        parent,
    });
    await settle(mounted.element);
    return mounted;
}

describe('Default region setting', () => {
    it('mounting dispatches no change', async () => {
        const { changes } = await mountSetting('AU/VIC');

        expect(changes()).toBe(0);
    });

    it('offers "No region"', async () => {
        const { $ } = await mountSetting();
        const picker = $('ooc-region-picker') as HTMLElement & { allowNone: boolean };

        expect(picker.allowNone).toBe(true);
    });

    it('picking a region stores it and dispatches one change', async () => {
        const { element, $, changes } = await mountSetting();

        $('ooc-region-picker')!.dispatchEvent(new CustomEvent('region-change', { detail: { value: 'CN' }, bubbles: true }));
        await element.updateComplete;

        expect(element.value).toBe('CN');
        expect(changes()).toBe(1);
    });

    it('"No region" clears the setting', async () => {
        const { element, $ } = await mountSetting('CN');

        $('ooc-region-picker')!.dispatchEvent(new CustomEvent('region-change', { detail: { value: '' }, bubbles: true }));

        expect(element.value).toBeUndefined();
    });
});
