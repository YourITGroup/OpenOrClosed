import { afterEach, describe, expect, it, vi } from 'vitest';
import { provideFakeRegistry, type FakeRegistryOptions } from '../test/fake-registry.js';
import type { OocHolidayPreview, OocHolidayPreviewRequest } from '../holiday-registry/holiday-registry.js';
import './ooc-holiday-preview.element.js';
import type { OocHolidayPreviewElement } from './ooc-holiday-preview.element.js';

afterEach(() => {
    document.body.innerHTML = '';
    vi.useRealTimers();
});

const easter: OocHolidayPreviewRequest = { rule: 'easter -2', daysBefore: 0, daysAfter: 3, years: 3, from: '2026-12-20' };

const ok = (...dates: Array<[string, string]>): OocHolidayPreview => ({
    status: 'ok',
    reason: null,
    occurrences: dates.map(([start, end]) => ({ start, end })),
});

async function mountPreview(options: FakeRegistryOptions = {}) {
    vi.useFakeTimers();
    const parent = document.createElement('div');
    document.body.appendChild(parent);
    const fake = provideFakeRegistry(parent, options);
    const element = document.createElement('ooc-holiday-preview') as OocHolidayPreviewElement;
    parent.appendChild(element);
    await element.updateComplete;

    const setRequest = async (request: OocHolidayPreviewRequest | null) => {
        element.request = request;
        await element.updateComplete;
    };
    const wait = async (ms = 300) => {
        await vi.advanceTimersByTimeAsync(ms);
        await element.updateComplete;
    };
    const text = () => element.shadowRoot!.textContent!.replace(/\s+/g, ' ');
    const previews = () => fake.calls.filter((call) => call.method === 'preview');
    return { element, fake, setRequest, wait, text, previews };
}

describe('holiday preview', () => {
    it('asks once, 300 ms after the last change', async () => {
        const { setRequest, wait, previews } = await mountPreview();

        await setRequest({ ...easter, daysAfter: 1 });
        await wait(100);
        await setRequest(easter);
        await wait(299);
        expect(previews()).toHaveLength(0);

        await wait(1);
        expect(previews()).toHaveLength(1);
        expect(previews()[0].args).toEqual([easter]);
    });

    it('shows the first three occurrences', async () => {
        const { setRequest, wait, text, element } = await mountPreview({
            preview: () =>
                ok(
                    ['2027-03-26', '2027-03-29'],
                    ['2028-04-14', '2028-04-17'],
                    ['2029-03-30', '2029-04-02'],
                    ['2030-04-19', '2030-04-22'],
                ),
        });

        await setRequest(easter);
        await wait();

        expect(element.shadowRoot!.querySelectorAll('li')).toHaveLength(3);
        // The test document is en (US): "Mar 26, 2027"; an en-GB backoffice reads "26 Mar 2027".
        expect(text()).toMatch(/Mar 26, 2027|26 Mar 2027/);
        expect(text()).toMatch(/Mar 29, 2027|29 Mar 2027/);
        expect(text()).not.toContain('2030');
    });

    it('shows the reason for an invalid rule', async () => {
        const { setRequest, wait, text } = await mountPreview({
            preview: () => ({ status: 'invalid', reason: 'Cannot parse', occurrences: [] }),
        });

        await setRequest(easter);
        await wait();

        expect(text()).toContain("This rule can't be worked out: Cannot parse");
    });

    it('shows the reason for an unsupported rule', async () => {
        const { setRequest, wait, text } = await mountPreview({
            preview: () => ({ status: 'unsupported', reason: 'Too new', occurrences: [] }),
        });

        await setRequest(easter);
        await wait();

        expect(text()).toContain("doesn't support this rule yet: Too new");
    });

    it('warns when the region holiday is missing', async () => {
        const { setRequest, wait, text } = await mountPreview({
            preview: () => ({ status: 'missing', reason: null, occurrences: [] }),
        });

        await setRequest({ regionHoliday: { region: 'CN', id: 'gone' }, daysBefore: 0, daysAfter: 0, years: 3 });
        await wait();

        expect(text()).toContain("no longer in that region's list");
    });

    it('says when there are no dates', async () => {
        const { setRequest, wait, text } = await mountPreview({ preview: () => ok() });

        await setRequest(easter);
        await wait();

        expect(text()).toContain('No dates in the next three years.');
    });

    it('shows an error when the registry fails', async () => {
        const { setRequest, wait, text } = await mountPreview({ fail: true });

        await setRequest(easter);
        await wait();

        expect(text()).toContain("Public holiday data couldn't be loaded");
    });

    it('ignores a response to an older request', async () => {
        const { setRequest, wait, text, fake, element } = await mountPreview({
            preview: (request) => (request.rule === 'easter' ? ok(['2027-03-28', '2027-03-28']) : ok(['2027-12-25', '2027-12-25'])),
        });

        fake.hold();
        await setRequest({ ...easter, rule: 'easter' });
        await wait();
        await setRequest({ ...easter, rule: '12-25' });
        await wait();
        fake.release();

        fake.held[1]();
        await wait(0);
        fake.held[0]();
        await wait(0);
        await element.updateComplete;

        expect(text()).toMatch(/Dec 25, 2027|25 Dec 2027/);
        expect(text()).not.toMatch(/Mar 28, 2027|28 Mar 2027/);
    });

    it('does not ask again for the same request', async () => {
        const { setRequest, wait, previews } = await mountPreview();

        await setRequest(easter);
        await wait();
        await setRequest({ ...easter });
        await wait();

        expect(previews()).toHaveLength(1);
    });

    it('clears for a null request', async () => {
        const { setRequest, wait, element } = await mountPreview({ preview: () => ok(['2027-03-26', '2027-03-26']) });

        await setRequest(easter);
        await wait();
        await setRequest(null);
        await wait();

        expect(element.shadowRoot!.querySelectorAll('li')).toHaveLength(0);
    });
});
