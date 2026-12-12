import { afterEach, describe, expect, it } from 'vitest';
import { fire, localDateKey, mount, type EditorConfig } from '../test/mount.js';
import type { HoursOfBusiness } from '../shared/business-hours-base.element.js';
import './ooc-property-editor-ui-special-hours.element.js';
import type {
    OocPropertyEditorUiSpecialHoursElement,
    SpecialDay,
} from './ooc-property-editor-ui-special-hours.element.js';

const TAG = 'ooc-property-editor-ui-special-hours';

// Far enough ahead that "remove old dates" never touches them.
const CHRISTMAS = '2099-12-25';
const BOXING_DAY = '2099-12-26';
const NEW_YEAR = '2100-01-01';

function mountEditor(value?: unknown, config?: EditorConfig) {
    return mount<OocPropertyEditorUiSpecialHoursElement>(TAG, { value, config });
}

function hours(opensAt: string | null, closesAt: string | null): HoursOfBusiness {
    return { opensAt, closesAt, comment: '', byAppointmentOnly: false };
}

function closed(date: string | null, closedComment = ''): SpecialDay {
    return { date, isOpen: false, openComment: '', closedComment, hoursOfBusiness: [] };
}

const dates = (value: SpecialDay[]) => value.map((d) => d.date);

afterEach(() => {
    document.body.innerHTML = '';
});

describe('special hours editor: initial value', () => {
    it('starts an empty property with no special dates', async () => {
        const { element, $$ } = await mountEditor();

        expect(element.value).toEqual([]);
        expect($$('.special-day')).toHaveLength(0);
    });

    it('fills in comment keys that OpenOrClosed 3.x never stored, without reporting a change (#97)', async () => {
        const { element, $$, changes } = await mountEditor([{ date: CHRISTMAS, isOpen: false, hoursOfBusiness: [] }]);

        expect(element.value[0]).toMatchObject({ openComment: '', closedComment: '' });
        expect($$<HTMLTextAreaElement>('uui-textarea').map((t) => t.value)).toEqual(['']);
        expect(changes()).toBe(0);
    });
});

describe('special hours editor: removing old dates', () => {
    it('drops dates before today but keeps today, by default', async () => {
        const { element } = await mountEditor([
            closed(localDateKey(-1)),
            closed(localDateKey(0)),
            closed(localDateKey(1)),
        ]);

        expect(dates(element.value)).toEqual([localDateKey(0), localDateKey(1)]);
    });

    it('compares calendar dates, ignoring a time stored with the date', async () => {
        const { element } = await mountEditor([closed(`${localDateKey(0)}T00:00:00`)]);

        expect(element.value).toHaveLength(1);
    });

    it('keeps past dates when removeOldDates is off, including as the string "0"', async () => {
        const { element } = await mountEditor([closed('2001-01-01')], { removeOldDates: '0' });

        expect(dates(element.value)).toEqual(['2001-01-01']);
    });

    it('keeps an entry that has no date yet', async () => {
        const { element } = await mountEditor([closed(null)]);

        expect(element.value).toHaveLength(1);
    });
});

describe('special hours editor: date order (#96)', () => {
    it('shows stored entries in date order whatever order they were saved in', async () => {
        const { element } = await mountEditor([closed(CHRISTMAS), closed(NEW_YEAR), closed(BOXING_DAY)]);

        expect(dates(element.value)).toEqual([CHRISTMAS, BOXING_DAY, NEW_YEAR]);
    });

    it('re-sorts once a date is committed', async () => {
        const { element, $$ } = await mountEditor([closed(CHRISTMAS), closed(NEW_YEAR), closed(null)]);
        const newEntry = $$('.special-day uui-input[type="date"]')[2];

        await fire(element, newEntry, 'input', BOXING_DAY);
        await fire(element, newEntry, 'change');

        expect(dates(element.value)).toEqual([CHRISTMAS, BOXING_DAY, NEW_YEAR]);
    });

    it('does not move a row while its date is still being typed', async () => {
        const { element, $$ } = await mountEditor([closed(CHRISTMAS), closed(NEW_YEAR), closed(null)]);

        await fire(element, $$('.special-day uui-input[type="date"]')[2], 'input', BOXING_DAY);

        expect(dates(element.value)).toEqual([CHRISTMAS, NEW_YEAR, BOXING_DAY]);
    });

    it('reports no extra change when committing a date leaves the order as it was', async () => {
        const { element, $$, changes } = await mountEditor([closed(CHRISTMAS), closed(null)]);
        const newEntry = $$('.special-day uui-input[type="date"]')[1];

        await fire(element, newEntry, 'input', NEW_YEAR);
        await fire(element, newEntry, 'change');

        // One change for the typed date, none for a sort that moved nothing.
        expect(changes()).toBe(1);
    });

    it('moves the rest of the entry with its date', async () => {
        const { element, $$ } = await mountEditor([closed(CHRISTMAS, 'Christmas'), closed(NEW_YEAR, 'New Year')]);
        const christmas = $$('.special-day uui-input[type="date"]')[0];

        await fire(element, christmas, 'input', '2100-01-02');
        await fire(element, christmas, 'change');

        expect(element.value.map((d) => [d.date, d.closedComment])).toEqual([
            [NEW_YEAR, 'New Year'],
            ['2100-01-02', 'Christmas'],
        ]);
    });

    it('moves the validation message with its row', async () => {
        const { element, $$ } = await mountEditor([
            { date: BOXING_DAY, isOpen: true, openComment: '', closedComment: '', hoursOfBusiness: [hours('17:00:00', '09:00:00')] },
            closed(NEW_YEAR),
        ]);
        const newYear = $$('.special-day uui-input[type="date"]')[1];

        await fire(element, newYear, 'input', CHRISTMAS);
        await fire(element, newYear, 'change');

        const rows = $$('.special-day');
        expect(rows[0].querySelector('.day-error')).toBeNull();
        expect(rows[1].querySelector('.day-error')?.textContent).toBe('Close time must be after open time for hours 1');
        expect(dates(element.value)).toEqual([CHRISTMAS, BOXING_DAY]);
    });
});

describe('special hours editor: adding and removing dates', () => {
    it('adds an open entry with the default hours, at the bottom', async () => {
        const { element, $, changes } = await mountEditor([closed(CHRISTMAS)]);

        await fire(element, $('uui-button[label="Add special date"]')!, 'click');

        expect(element.value).toHaveLength(2);
        expect(element.value[1]).toMatchObject({ date: null, isOpen: true, hoursOfBusiness: [hours('09:00:00', '17:00:00')] });
        expect(changes()).toBe(1);
    });

    it('adds a closed entry with no hours when defaultToClosed is set', async () => {
        const { element, $ } = await mountEditor(undefined, { defaultToClosed: true });

        await fire(element, $('uui-button[label="Add special date"]')!, 'click');

        expect(element.value[0]).toMatchObject({ isOpen: false, hoursOfBusiness: [] });
    });

    it('removes the entry whose delete button was pressed', async () => {
        const { element, $$ } = await mountEditor([closed(CHRISTMAS), closed(BOXING_DAY), closed(NEW_YEAR)]);

        await fire(element, $$('uui-button[label="Remove special date"]')[1], 'click');

        expect(dates(element.value)).toEqual([CHRISTMAS, NEW_YEAR]);
    });

    it('asks for a date on an entry that has none', async () => {
        const { $ } = await mountEditor([closed(null)]);

        expect($('.day-error')?.textContent).toBe('Date is required for special hours');
    });
});

describe('special hours editor: opening a date', () => {
    it('gives an opened date the default hours, and clears them when closed again', async () => {
        const { element, $ } = await mountEditor([closed(CHRISTMAS)], { defaultOpen: '10:00', defaultClose: '14:00' });

        await fire(element, $('uui-toggle')!, 'change');
        expect(element.value[0].hoursOfBusiness).toEqual([hours('10:00:00', '14:00:00')]);

        await fire(element, $('uui-toggle')!, 'change');
        expect(element.value[0]).toMatchObject({ isOpen: false, hoursOfBusiness: [] });
    });

    it('offers no time inputs or add button when excludeTimes is set', async () => {
        const { $ } = await mountEditor(
            [{ date: CHRISTMAS, isOpen: true, openComment: '', closedComment: '', hoursOfBusiness: [] }],
            { excludeTimes: true },
        );

        expect($('uui-input[type="time"]')).toBeNull();
        expect($('uui-button[label="Add hours"]')).toBeNull();
        expect($('.day-error')).toBeNull();
    });

    it('stores the appointment-only flag when it is enabled', async () => {
        const { element, $$ } = await mountEditor(
            [{ date: CHRISTMAS, isOpen: true, openComment: '', closedComment: '', hoursOfBusiness: [hours('09:00:00', '12:00:00')] }],
            { showAppointmentOnly: true },
        );

        // The first toggle is the day's open/closed switch; the second is appointment-only.
        await fire(element, $$('uui-toggle')[1], 'change');

        expect(element.value[0].hoursOfBusiness[0].byAppointmentOnly).toBe(true);
    });
});
