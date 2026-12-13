import { afterEach, describe, expect, it } from 'vitest';
import { mount, type EditorConfig } from '../test/mount.js';
import './ooc-weekly-hours.element.js';
import type { OocWeeklyHoursElement } from './ooc-weekly-hours.element.js';

const TAG = 'ooc-weekly-hours';

function mountEditor(config?: EditorConfig) {
    return mount<OocWeeklyHoursElement>(TAG, { value: [], config });
}

type ZoneLine = HTMLElement & { state: Record<string, unknown>; updateComplete: Promise<unknown> };

afterEach(() => {
    document.body.innerHTML = '';
});

// Zone cases only: the rest of the weekly editor is covered by week.test.ts and the timeline tests.
describe('weekly hours editor: time zone (#93)', () => {
    it('shows the zone line', async () => {
        const { $ } = await mountEditor({ timeZone: 'Australia/Sydney' });
        const line = $<ZoneLine>('ooc-time-zone-line')!;
        await line.updateComplete;

        expect(line.state).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType' });
        expect(line.shadowRoot!.querySelector('.line')).not.toBeNull();
        // Above the axis.
        expect(line.compareDocumentPosition($('ooc-time-axis')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('no zone settings, no line', async () => {
        const { $ } = await mountEditor();
        const line = $<ZoneLine>('ooc-time-zone-line');
        // Present but empty: a missing element would make the text check pass vacuously.
        expect(line).not.toBeNull();
        await line!.updateComplete;

        expect(line!.shadowRoot!.textContent!.trim()).toBe('');
    });

    it('zone line does not mark the value changed on load', async () => {
        const { changes } = await mountEditor({ timeZone: 'Australia/Sydney' });
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(changes()).toBe(0);
    });
});
