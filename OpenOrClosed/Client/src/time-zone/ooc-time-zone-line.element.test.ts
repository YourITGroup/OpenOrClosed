import { afterEach, describe, expect, it, vi } from 'vitest';
import { html, customElement, state } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { getTimeZoneName } from '@umbraco-cms/backoffice/utils';
import { provideFakeDataset } from '../test/fake-dataset.js';
import { OocTimeZoneSourceController, type OocTimeZoneState } from './time-zone-source.controller.js';
import type { OocTimeZoneSettings } from '../shared/time-zone.js';
import './ooc-time-zone-line.element.js';

/** Owns a source controller and renders the line from its state, as an hours editor does. */
@customElement('ooc-test-zone-host')
class ZoneHost extends UmbLitElement {
    @state() zoneState: OocTimeZoneState = { source: 'none', settled: true };
    /** Every state the controller published, in order. */
    history: OocTimeZoneState[] = [];
    controller = new OocTimeZoneSourceController(this, (s) => {
        this.history.push(s);
        this.zoneState = s;
    });

    override render() {
        return html`<ooc-time-zone-line .state=${this.zoneState}></ooc-time-zone-line>`;
    }
}

type Props = Parameters<typeof provideFakeDataset>[1];

/** Mounts the host under a parent that carries the fake dataset, then applies the settings. */
async function mountLine(settings: OocTimeZoneSettings, properties?: Props) {
    const parent = document.createElement('div');
    const dataset = properties ? provideFakeDataset(parent, properties) : undefined;
    const host = new ZoneHost();
    parent.appendChild(host);
    document.body.appendChild(parent);
    await host.updateComplete;
    host.controller.setSettings(settings);
    return { host, parent, dataset, line: () => host.shadowRoot!.querySelector('ooc-time-zone-line') as HTMLElement };
}

/** What the line rendered, as plain text, once the controller has settled. */
async function text(host: ZoneHost, expected?: string | RegExp) {
    const read = () => {
        const line = host.shadowRoot!.querySelector('ooc-time-zone-line') as HTMLElement | null;
        return (line?.shadowRoot?.textContent ?? '').replace(/\s+/g, ' ').trim();
    };
    if (expected !== undefined) {
        await vi.waitFor(() => {
            expect(read()).toMatch(expected);
        });
    } else {
        await new Promise((resolve) => setTimeout(resolve, 20));
        await host.updateComplete;
    }
    await host.updateComplete;
    return read();
}

/** The `localize.term(key, ...args)` calls the line makes on a fresh render, since the dictionary is not loaded. */
async function termCalls(host: ZoneHost): Promise<unknown[][]> {
    const line = host.shadowRoot!.querySelector('ooc-time-zone-line') as HTMLElement & {
        localize: { term: (key: string, ...args: unknown[]) => string };
        requestUpdate(): void;
        updateComplete: Promise<boolean>;
    };
    const calls: unknown[][] = [];
    const original = line.localize.term.bind(line.localize);
    line.localize.term = (key, ...args) => (calls.push([key, ...args]), original(key, ...args));
    line.requestUpdate();
    await line.updateComplete;
    line.localize.term = original;
    return calls;
}

afterEach(() => {
    document.body.innerHTML = '';
});

// The English dictionary is not registered under happy-dom, so the localised text is a key
// fallback. These tests assert on structure - which key renders, the zone and the offset.
const SYDNEY = getTimeZoneName('Australia/Sydney');
const LONDON = getTimeZoneName('Europe/London');

describe('zone line', () => {
    it('no settings renders nothing', async () => {
        const { host } = await mountLine({}, { timeZone: { value: 'Europe/London' } });

        expect(await text(host)).toBe('');
        expect(host.zoneState).toEqual({ source: 'none', settled: true });
    });

    it('data type zone only', async () => {
        const { host } = await mountLine({ timeZone: 'Australia/Sydney' }, {});

        await text(host, /timeZoneLineDataType/);
        expect(host.zoneState).toEqual({ zone: 'Australia/Sydney', source: 'dataType', settled: true });
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLineDataType', SYDNEY, expect.stringMatching(/^UTC[+-]\d\d:\d\d$/)],
        ]);
    });

    it('property zone wins', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Europe/London' } },
        );

        await vi.waitFor(() => expect(host.zoneState.source).toBe('property'));
        expect(host.zoneState).toMatchObject({ zone: 'Europe/London', propertyLabel: 'timeZone' });
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLine', LONDON, expect.stringMatching(/^UTC[+-]\d\d:\d\d$/), 'timeZone'],
        ]);
    });

    // Umbraco's Dropdown UI holds an array even when it allows one choice.
    it('reads a single-choice dropdown value', async () => {
        const { host } = await mountLine(
            { timeZone: 'Europe/London', timeZoneProperty: 'timeZone' },
            { timeZone: { value: ['Australia/Sydney'] } },
        );

        await vi.waitFor(() => expect(host.zoneState.source).toBe('property'));
        expect(host.zoneState).toMatchObject({ zone: 'Australia/Sydney', source: 'property', settled: true });
    });

    it('treats a dropdown value with more than one choice as unusable', async () => {
        const { host } = await mountLine(
            { timeZone: 'Europe/London', timeZoneProperty: 'timeZone' },
            { timeZone: { value: ['Australia/Sydney', 'Asia/Tokyo'] } },
        );

        await vi.waitFor(() => expect(host.zoneState.note).toBe('empty'));
        expect(host.zoneState).toMatchObject({ zone: 'Europe/London', source: 'dataType' });
    });

    it('follows the property live', async () => {
        const { host, dataset } = await mountLine(
            { timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Australia/Sydney' } },
        );
        await vi.waitFor(() => expect(host.zoneState.zone).toBe('Australia/Sydney'));

        dataset!.set('timeZone', 'Europe/London');

        await vi.waitFor(() => expect(host.zoneState.zone).toBe('Europe/London'));
        expect((await termCalls(host))[0].slice(0, 2)).toEqual(['openOrClosed_timeZoneLine', LONDON]);
    });

    it('empty property falls back with a note', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: '   ' } },
        );

        await vi.waitFor(() => expect(host.zoneState.note).toBe('empty'));
        expect(host.zoneState).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType' });
        expect(host.zoneState.warning).toBeUndefined();
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLineDataType', SYDNEY, expect.any(String)],
            ['openOrClosed_timeZoneNoteEmpty', 'timeZone'],
        ]);
    });

    it('missing alias with a data type zone falls back, no warning', async () => {
        const { host } = await mountLine({ timeZone: 'Australia/Sydney', timeZoneProperty: 'nope' }, { other: {} });

        await vi.waitFor(() => expect(host.zoneState.note).toBe('missing'));
        expect(host.zoneState).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType', propertyLabel: 'nope' });
        expect(host.zoneState.warning).toBeUndefined();
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLineDataType', SYDNEY, expect.any(String)],
            ['openOrClosed_timeZoneNoteMissing', 'nope'],
        ]);
    });

    it('missing alias without a data type zone warns', async () => {
        const { host } = await mountLine({ timeZoneProperty: 'nope' }, { other: {} });

        await vi.waitFor(() => expect(host.zoneState.warning).toBe('missing'));
        expect(host.zoneState.zone).toBeUndefined();
        expect(await termCalls(host)).toEqual([['openOrClosed_timeZoneWarningMissing', 'nope']]);
    });

    it('no dataset behaves as a missing alias', async () => {
        const { host } = await mountLine({ timeZoneProperty: 'timeZone' });

        await vi.waitFor(() => expect(host.zoneState.warning).toBe('missing'));
    });

    it('culture-variant property warns and falls back', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Europe/London', culture: 'en-GB' } },
        );

        await vi.waitFor(() => expect(host.zoneState.warning).toBe('variant'));
        expect(host.zoneState).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType', note: 'variant' });
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLineDataType', SYDNEY, expect.any(String)],
            ['openOrClosed_timeZoneWarningVariant', 'timeZone'],
        ]);
    });

    it('unknown id falls back with the invalid note', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Sydney' } },
        );

        await vi.waitFor(() => expect(host.zoneState.note).toBe('invalid'));
        expect(host.zoneState).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType' });
        expect(await termCalls(host)).toEqual([
            ['openOrClosed_timeZoneLineDataType', SYDNEY, expect.any(String)],
            ['openOrClosed_timeZoneNoteInvalid', 'timeZone'],
        ]);
    });

    it('an empty property with no data type zone means no zone and renders nothing', async () => {
        const { host } = await mountLine({ timeZoneProperty: 'timeZone' }, { timeZone: { value: '' } });

        await vi.waitFor(() => expect(host.zoneState.note).toBe('empty'));
        expect(host.zoneState).toMatchObject({ source: 'none', settled: true });
        expect(host.zoneState.zone).toBeUndefined();
        expect(await text(host)).toBe('');
    });

    it('moves to a new zone property and stops following the old one', async () => {
        const { host, dataset } = await mountLine(
            { timeZone: 'Asia/Tokyo', timeZoneProperty: 'a' },
            { a: { value: 'Australia/Sydney' }, b: { value: 'Europe/London' } },
        );
        await vi.waitFor(() => expect(host.zoneState.zone).toBe('Australia/Sydney'));

        host.controller.setSettings({ timeZone: 'Asia/Tokyo', timeZoneProperty: 'b' });
        await vi.waitFor(() => expect(host.zoneState).toMatchObject({ zone: 'Europe/London', propertyLabel: 'b' }));

        dataset!.set('a', 'America/New_York');
        await text(host);
        expect(host.zoneState).toMatchObject({ zone: 'Europe/London', source: 'property', propertyLabel: 'b' });
    });

    it('returns to the data type zone when the zone property is cleared', async () => {
        const { host, dataset } = await mountLine(
            { timeZone: 'Asia/Tokyo', timeZoneProperty: 'a' },
            { a: { value: 'Australia/Sydney' } },
        );
        await vi.waitFor(() => expect(host.zoneState.zone).toBe('Australia/Sydney'));

        host.controller.setSettings({ timeZone: 'Asia/Tokyo' });
        await vi.waitFor(() => expect(host.zoneState).toEqual({ zone: 'Asia/Tokyo', source: 'dataType', settled: true }));

        dataset!.set('a', 'America/New_York');
        await text(host);
        expect(host.zoneState).toEqual({ zone: 'Asia/Tokyo', source: 'dataType', settled: true });
    });

    it('an invalid data type zone means no zone', async () => {
        const { host } = await mountLine({ timeZone: 'Not/AZone' }, {});

        expect(await text(host)).toBe('');
        expect(host.zoneState).toEqual({ source: 'none', settled: true });
    });
});

// Special Hours removes past dates against "today", so it must not act on the data type fallback
// the controller shows while the property is still being read, and then again on the real zone.
describe('zone source: settled', () => {
    it('settles at once when no zone property is configured', async () => {
        const { host } = await mountLine({ timeZone: 'Australia/Sydney' }, {});

        // Synchronously, straight after setSettings: there is nothing to wait for.
        expect(host.controller.state).toEqual({ zone: 'Australia/Sydney', source: 'dataType', settled: true });
    });

    it('is not settled while the property is read, then settles on its value', async () => {
        const { host } = await mountLine(
            { timeZone: 'Europe/London', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Australia/Sydney' } },
        );

        expect(host.controller.state).toMatchObject({ zone: 'Europe/London', settled: false });
        await vi.waitFor(() => expect(host.controller.state.settled).toBe(true));
        expect(host.controller.state).toMatchObject({ zone: 'Australia/Sydney', source: 'property' });
    });

    it('settles on the fallback when the property is not on the element', async () => {
        const { host } = await mountLine({ timeZone: 'Australia/Sydney', timeZoneProperty: 'nope' }, { other: {} });

        await vi.waitFor(() => expect(host.controller.state.settled).toBe(true));
        expect(host.controller.state).toMatchObject({ zone: 'Australia/Sydney', note: 'missing' });
    });

    it('settles on the fallback when the property varies by culture', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Europe/London', culture: 'en-GB' } },
        );

        await vi.waitFor(() => expect(host.controller.state.settled).toBe(true));
        expect(host.controller.state).toMatchObject({ zone: 'Australia/Sydney', warning: 'variant' });
    });

    it('settles on an empty property', async () => {
        const { host } = await mountLine(
            { timeZone: 'Australia/Sydney', timeZoneProperty: 'timeZone' },
            { timeZone: { value: '' } },
        );

        await vi.waitFor(() => expect(host.controller.state.settled).toBe(true));
        expect(host.controller.state).toMatchObject({ zone: 'Australia/Sydney', note: 'empty' });
    });

    it('does not settle without a dataset, and settles on the property once one arrives', async () => {
        const { host, parent } = await mountLine({ timeZone: 'Europe/London', timeZoneProperty: 'timeZone' });
        await text(host);

        // Shown as missing, but a dataset can still turn up; settling here would let Special Hours
        // remove dates under London's today and then again under Sydney's.
        expect(host.controller.state).toMatchObject({ note: 'missing', settled: false });

        provideFakeDataset(parent, { timeZone: { value: 'Australia/Sydney' } });

        await vi.waitFor(() =>
            expect(host.controller.state).toMatchObject({ zone: 'Australia/Sydney', source: 'property', settled: true }),
        );
    });

    it('never reports settled on a zone it later replaces', async () => {
        const settledZones: Array<string | undefined> = [];
        const { host } = await mountLine(
            { timeZone: 'Europe/London', timeZoneProperty: 'timeZone' },
            { timeZone: { value: 'Australia/Sydney' } },
        );
        await vi.waitFor(() => expect(host.controller.state.settled).toBe(true));
        for (const state of host.history) if (state.settled) settledZones.push(state.zone);

        expect(settledZones).toEqual(['Australia/Sydney']);
    });
});
