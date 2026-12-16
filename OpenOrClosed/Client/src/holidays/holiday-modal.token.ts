import { UmbModalToken } from '@umbraco-cms/backoffice/modal';
import type { HoursRange } from '../timeline/time-range.js';
import type { Holiday } from './holiday.js';

export interface OocHolidayModalData {
    /** The holiday being edited. A new one arrives already defaulted to today. */
    holiday: Holiday;
    /** Shown as a hint when the mode is Default, so the editor can see what it resolves to. */
    defaultHours: HoursRange[];
    /** The data type's configured preset, for the Custom track. Already sanitised by the caller. */
    presetHours: HoursRange[];
    use24Hour: boolean;
    showAppointmentOnly: boolean;
    /** The effective zone, already validated, so a new holiday defaults to that zone's today. */
    timeZone?: string;
    /**
     * Set when the holiday is one of the chosen region's: the dialog shows its name and dates
     * read-only and edits only the extra days and hours.
     */
    region?: OocRegionHolidayModalInfo;
}

/** The region holiday the dialog is editing, as the registry lists it. */
export interface OocRegionHolidayModalInfo {
    id: string;
    name: string;
    start: string;
    end: string;
    type: string;
}

export interface OocHolidayModalValue {
    /** Null means the editor asked to remove this holiday. */
    holiday: Holiday | null;
}

export const OOC_HOLIDAY_MODAL = new UmbModalToken<OocHolidayModalData, OocHolidayModalValue>(
    'OpenOrClosed.Modal.Holiday',
    {
        modal: {
            type: 'sidebar',
            size: 'small',
        },
    },
);
