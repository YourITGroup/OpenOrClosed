import { afterEach, describe, expect, it } from 'vitest';
import { fire, mount, type EditorConfig } from '../test/mount.js';
import { getClientTimeZone } from '@umbraco-cms/backoffice/utils';
import './ooc-property-editor-ui-time-zone.element.js';
import type { OocPropertyEditorUiTimeZoneElement } from './ooc-property-editor-ui-time-zone.element.js';

const TAG = 'ooc-property-editor-ui-time-zone';

function mountEditor(value?: unknown, config?: EditorConfig) {
    return mount<OocPropertyEditorUiTimeZoneElement>(TAG, { value, config });
}

const CUSTOM: EditorConfig = {
    timeZones: { mode: 'custom', timeZones: ['Australia/Sydney', 'Europe/London'] },
};

afterEach(() => {
    document.body.innerHTML = '';
});

describe('time zone editor', () => {
    it('offers only the custom zones', async () => {
        const { $$ } = await mountEditor(undefined, CUSTOM);

        expect($$('uui-combobox-list-option')).toHaveLength(2);
    });

    it('offers every zone in all mode', async () => {
        const { $$ } = await mountEditor(undefined, { timeZones: { mode: 'all', timeZones: [] } });

        expect($$('uui-combobox-list-option').length).toBeGreaterThan(300);
    });

    it('offers every zone when there is no config', async () => {
        const { $$ } = await mountEditor();

        expect($$('uui-combobox-list-option').length).toBeGreaterThan(300);
    });

    it('offers only the browser zone in local mode', async () => {
        const { element, $, $$, changes } = await mountEditor(undefined, { timeZones: { mode: 'local', timeZones: [] } });
        const clientZone = getClientTimeZone().value;

        expect($$('uui-combobox-list-option')).toHaveLength(1);
        // A single option must still be selectable, or an empty editor could never be filled.
        expect($('uui-combobox')!.hasAttribute('readonly')).toBe(false);

        await fire(element, $('uui-combobox')!, 'change', clientZone);

        expect(element.value).toBe(clientZone);
        expect(changes()).toBe(1);
    });

    it('labels each zone with its current offset', async () => {
        const { $$ } = await mountEditor(undefined, CUSTOM);

        const labels = $$('uui-combobox-list-option').map((option) => option.textContent?.trim());
        expect(labels[0]).toMatch(/^Australia\/Sydney \(UTC[+-]\d\d:\d\d\)$/);
    });

    it('selecting a zone writes the plain id and fires one change', async () => {
        const { element, $, changes } = await mountEditor(undefined, CUSTOM);

        await fire(element, $('uui-combobox')!, 'change', 'Europe/London');

        expect(element.value).toBe('Europe/London');
        expect(changes()).toBe(1);
    });

    it('keeps a stored zone that is no longer allowed', async () => {
        const { element, $$, changes } = await mountEditor('Asia/Tokyo', CUSTOM);

        const options = $$('uui-combobox-list-option');
        expect(options).toHaveLength(3);
        // Without a registered dictionary the localised suffix renders as its key.
        const tokyo = options.find((option) => (option as HTMLElement & { value: string }).value === 'Asia/Tokyo');
        expect(tokyo?.textContent).toMatch(/Asia\/Tokyo \(UTC\+09:00\) \(.*timeZoneNotAllowed\)/);
        expect(element.value).toBe('Asia/Tokyo');
        expect(changes()).toBe(0);
    });

    it('does not fire a change on load', async () => {
        const { changes } = await mountEditor('Australia/Sydney', CUSTOM);

        expect(changes()).toBe(0);
    });
});
