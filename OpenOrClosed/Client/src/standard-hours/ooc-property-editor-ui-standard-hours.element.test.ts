import { afterEach, describe, expect, it } from 'vitest';
import { fire, mount, type EditorConfig } from '../test/mount.js';
import type { HoursOfBusiness } from '../shared/business-hours-base.element.js';
import './ooc-property-editor-ui-standard-hours.element.js';
import type {
    OocPropertyEditorUiStandardHoursElement,
    StandardDay,
} from './ooc-property-editor-ui-standard-hours.element.js';

const TAG = 'ooc-property-editor-ui-standard-hours';
const DAY_NAMES = ['Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday', 'Sunday'];

function mountEditor(value?: unknown, config?: EditorConfig) {
    return mount<OocPropertyEditorUiStandardHoursElement>(TAG, { value, config });
}

function hours(opensAt: string | null, closesAt: string | null, comment = ''): HoursOfBusiness {
    return { opensAt, closesAt, comment, byAppointmentOnly: false };
}

function week(overrides: Partial<Record<number, Partial<StandardDay>>> = {}): StandardDay[] {
    return DAY_NAMES.map((name, index) => ({
        dayoftheweek: name,
        day: (index + 1) % 7,
        isOpen: false,
        openComment: '',
        closedComment: '',
        hoursOfBusiness: [],
        ...overrides[index],
    }));
}

afterEach(() => {
    document.body.innerHTML = '';
});

describe('standard hours editor: initial value', () => {
    it('starts an empty property with seven closed days, Monday first', async () => {
        const { element, $$ } = await mountEditor();

        expect(element.value.map((d) => d.dayoftheweek)).toEqual(DAY_NAMES);
        expect(element.value.every((d) => !d.isOpen && d.hoursOfBusiness.length === 0)).toBe(true);
        expect($$('.standard-day')).toHaveLength(7);
    });

    it('starts a stored empty list with the seven days too, rather than showing nothing', async () => {
        // Without days there is no toggle to press, so the editor would be stuck empty.
        const { element, $$, changes } = await mountEditor([]);

        expect(element.value.map((d) => d.dayoftheweek)).toEqual(DAY_NAMES);
        expect($$('.standard-day')).toHaveLength(7);
        expect(changes()).toBe(0);
    });

    it('starts with the seven days when no value has been assigned at all', async () => {
        const element = document.createElement(TAG) as OocPropertyEditorUiStandardHoursElement;
        document.body.appendChild(element);
        await element.updateComplete;

        expect(element.value).toHaveLength(7);
    });

    it('numbers the days the way System.DayOfWeek does (Sunday is 0)', async () => {
        const { element } = await mountEditor();

        expect(element.value.map((d) => d.day)).toEqual([1, 2, 3, 4, 5, 6, 0]);
    });

    it('adds a Bank Holidays row, with no day number, when showBankHolidays is on', async () => {
        const { element } = await mountEditor(undefined, { showBankHolidays: true, labelBankHolidays: 'Public holidays' });

        expect(element.value).toHaveLength(8);
        expect(element.value[7]).toMatchObject({ dayoftheweek: 'Public holidays', day: null });
    });

    it('drops a stored Bank Holidays row when showBankHolidays has since been turned off', async () => {
        const stored = [...week(), { ...week()[0], dayoftheweek: 'Bank Holidays', day: null }];

        const { element } = await mountEditor(stored, { showBankHolidays: false });

        expect(element.value).toHaveLength(7);
    });

    it('appends a Bank Holidays row to a stored week when showBankHolidays has since been turned on', async () => {
        const { element } = await mountEditor(week(), { showBankHolidays: true });

        expect(element.value).toHaveLength(8);
        expect(element.value[7].dayoftheweek).toBe('Bank Holidays');
    });

    it('re-reads a value that arrives after it is connected (async workspace load)', async () => {
        const { element, $ } = await mountEditor();

        element.value = week({ 0: { isOpen: true, hoursOfBusiness: [hours('08:00:00', '12:00:00')] } });
        await element.updateComplete;

        expect($('.standard-day .hours-open')?.textContent?.trim()).toBe('Open');
    });
});

describe('standard hours editor: values saved by OpenOrClosed 3.x (#97)', () => {
    // 3.x left empty comment keys out of the stored JSON altogether.
    const legacyWeek = () =>
        DAY_NAMES.map((name, index) =>
            index === 0
                ? { dayoftheweek: name, day: 1, isOpen: true, hoursOfBusiness: [{ opensAt: '09:00:00', closesAt: '17:00:00' }] }
                : { dayoftheweek: name, day: (index + 1) % 7, isOpen: false, hoursOfBusiness: [] },
        );

    it('never shows "undefined" in a comment field', async () => {
        const { $$ } = await mountEditor(legacyWeek());

        const textareas = $$<HTMLTextAreaElement>('uui-textarea');
        expect(textareas.length).toBeGreaterThan(0);
        for (const textarea of textareas) {
            expect(textarea.value).toBe('');
        }
    });

    it('fills in the missing keys without reporting a change', async () => {
        const { element, changes } = await mountEditor(legacyWeek());

        expect(element.value[0].hoursOfBusiness[0].comment).toBe('');
        expect(element.value[6]).toMatchObject({ openComment: '', closedComment: '' });
        // Opening a document must not make it dirty.
        expect(changes()).toBe(0);
    });
});

describe('standard hours editor: opening and closing a day', () => {
    it('gives a day the default hours when it is opened', async () => {
        const { element, $$, changes } = await mountEditor(undefined, { defaultOpen: '08:30', defaultClose: '16:00' });

        await fire(element, $$('uui-toggle')[0], 'change');

        expect(element.value[0].isOpen).toBe(true);
        expect(element.value[0].hoursOfBusiness).toEqual([hours('08:30:00', '16:00:00')]);
        expect(changes()).toBe(1);
    });

    it('clears the hours when a day is closed', async () => {
        const { element, $$ } = await mountEditor(week({ 2: { isOpen: true, hoursOfBusiness: [hours('09:00:00', '17:00:00')] } }));

        await fire(element, $$('uui-toggle')[2], 'change');

        expect(element.value[2]).toMatchObject({ isOpen: false, hoursOfBusiness: [] });
    });

    it('closes the day when its last set of hours is removed', async () => {
        const { element, $ } = await mountEditor(week({ 0: { isOpen: true, hoursOfBusiness: [hours('09:00:00', '17:00:00')] } }));

        await fire(element, $('uui-button[label="Remove hours"]')!, 'click');

        expect(element.value[0]).toMatchObject({ isOpen: false, hoursOfBusiness: [] });
    });

    it('keeps the day open with no hours when hours are optional', async () => {
        const { element, $ } = await mountEditor(
            week({ 0: { isOpen: true, hoursOfBusiness: [hours('09:00:00', '17:00:00')] } }),
            { hoursOptional: true },
        );

        await fire(element, $('uui-button[label="Remove hours"]')!, 'click');

        expect(element.value[0]).toMatchObject({ isOpen: true, hoursOfBusiness: [] });
    });
});

describe('standard hours editor: adding hours', () => {
    it('starts a new set of hours a minute after the latest close, an hour long, rounded to 15 minutes', async () => {
        const { element, $ } = await mountEditor(week({ 0: { isOpen: true, hoursOfBusiness: [hours('09:00:00', '12:00:00')] } }));

        await fire(element, $('uui-button[label="Add hours"]')!, 'click');

        expect(element.value[0].hoursOfBusiness[1]).toMatchObject({ opensAt: '12:01:00', closesAt: '13:00:00' });
    });

    it('fills in a close time an hour after a newly entered open time', async () => {
        const { element, $ } = await mountEditor(week({ 0: { isOpen: true, hoursOfBusiness: [hours(null, null)] } }));

        await fire(element, $('uui-input[label="Open time"]')!, 'change', '10:20');

        expect(element.value[0].hoursOfBusiness[0]).toMatchObject({ opensAt: '10:20:00', closesAt: '11:15:00' });
    });
});

describe('standard hours editor: comments', () => {
    it('stores the reason for being closed', async () => {
        const { element, $$ } = await mountEditor(week());

        await fire(element, $$('uui-textarea')[1], 'change', 'Staff training');

        expect(element.value[1].closedComment).toBe('Staff training');
    });

    it('hides every comment field when hideCommentField is set, including as the string "1"', async () => {
        const { $$ } = await mountEditor(
            week({ 0: { isOpen: true, hoursOfBusiness: [hours('09:00:00', '17:00:00')] } }),
            { hideCommentField: '1' },
        );

        expect($$('uui-textarea')).toHaveLength(0);
    });
});

describe('standard hours editor: validation messages', () => {
    it('reports a close time that is not after the open time', async () => {
        const { $ } = await mountEditor(week({ 0: { isOpen: true, hoursOfBusiness: [hours('17:00:00', '09:00:00')] } }));

        expect($('.day-error')?.textContent).toBe('Close time must be after open time for hours 1');
    });

    it('reports an open day that has no hours', async () => {
        const { $ } = await mountEditor(week({ 0: { isOpen: true, hoursOfBusiness: [] } }));

        expect($('.day-error')?.textContent).toBe('At least one set of hours is required when open');
    });

    it('does not require a close time when closedHoursOptional is set', async () => {
        const { $ } = await mountEditor(
            week({ 0: { isOpen: true, hoursOfBusiness: [hours('09:00:00', null)] } }),
            { closedHoursOptional: true },
        );

        expect($('.day-error')).toBeNull();
    });
});

describe('standard hours editor: reversed values', () => {
    it('shows a stored closed day as open, with the toggle on', async () => {
        const { $, $$ } = await mountEditor(week(), { reversed: true });

        expect($$<HTMLInputElement>('uui-toggle')[0].checked).toBe(true);
        expect($('.standard-day .hours-open')?.textContent?.trim()).toBe('Open');
    });

    it('stores isOpen false, with hours, when a reversed day is switched on', async () => {
        const { element, $$ } = await mountEditor(week({ 0: { isOpen: true } }), { reversed: true });

        await fire(element, $$('uui-toggle')[0], 'change');

        expect(element.value[0].isOpen).toBe(false);
        expect(element.value[0].hoursOfBusiness).toHaveLength(1);
    });

    it('uses the configured labels', async () => {
        const { $ } = await mountEditor(week(), { labelOpen: 'Trading', labelClosed: 'Shut' });

        expect($('.standard-day .hours-closed')?.textContent?.trim()).toBe('Shut');
    });
});

describe('standard hours editor: time zone (#93)', () => {
    const line = (root: { $: (s: string) => HTMLElement | null }) =>
        root.$('ooc-time-zone-line') as (HTMLElement & { state: Record<string, unknown> }) | null;

    it('shows the data type zone line', async () => {
        const mounted = await mountEditor(week(), { timeZone: 'Australia/Sydney' });
        const zoneLine = line(mounted)!;
        await (zoneLine as unknown as { updateComplete: Promise<unknown> }).updateComplete;

        expect(zoneLine.state).toMatchObject({ zone: 'Australia/Sydney', source: 'dataType' });
        expect(zoneLine.shadowRoot!.querySelector('.line')).not.toBeNull();
        // Above the rows, not among them.
        expect(zoneLine.compareDocumentPosition(mounted.$('.standard-day')!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    });

    it('no zone settings, no line', async () => {
        const mounted = await mountEditor(week());
        const zoneLine = line(mounted);
        // Present but empty: a missing element would make the text check pass vacuously.
        expect(zoneLine).not.toBeNull();
        await (zoneLine as unknown as { updateComplete: Promise<unknown> }).updateComplete;

        expect(zoneLine!.shadowRoot!.textContent!.trim()).toBe('');
    });

    it('zone line does not mark the value changed on load', async () => {
        const { changes } = await mountEditor(week(), { timeZone: 'Australia/Sydney' });
        await new Promise((resolve) => setTimeout(resolve, 20));

        expect(changes()).toBe(0);
    });
});
