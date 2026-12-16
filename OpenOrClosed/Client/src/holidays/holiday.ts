import { todayIn } from '../shared/time-zone.js';
import { sanitizeRanges, type HoursRange } from '../timeline/time-range.js';

export type HolidayHoursMode = 'default' | 'closed' | 'custom';

const MODES: HolidayHoursMode[] = ['default', 'closed', 'custom'];

const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

export interface Holiday {
    name: string;
    /** ISO `YYYY-MM-DD`. */
    start: string;
    /** ISO `YYYY-MM-DD`, inclusive. */
    end: string;
    repeatYearly: boolean;
    hoursMode: HolidayHoursMode;
    /** Ignored unless `hoursMode` is `custom`. */
    hours: HoursRange[];
    /**
     * A HolidayRules rule string. When present the server works out the dates from it and ignores
     * `start`, `end` and `repeatYearly`, which stay valid only so older readers can parse the value.
     */
    rule?: string;
    /** One holiday from a region's list. Wins over `rule`, as on the server. */
    regionHoliday?: RegionHolidayReference;
    /** Extra days before each occurrence, 1-366. Left out when 0. */
    daysBefore?: number;
    /** Extra days after each occurrence, 1-366. Left out when 0. */
    daysAfter?: number;
}

/** Mirrors the server's HolidayMatching.MaxWideningDays. */
export const MAX_WIDENING_DAYS = 366;

export interface RegionHolidayReference {
    /** A region path such as `CN` or `AU/VIC`, upper case. */
    region: string;
    id: string;
}

/**
 * What the editor changed about one holiday of the chosen region. Only differences from the
 * defaults are kept: a public holiday is observed and an observance is not, unless `enabled` says so.
 */
export interface RegionHolidayOverride {
    id: string;
    enabled?: boolean;
    name?: string;
    daysBefore?: number;
    daysAfter?: number;
    hoursMode?: HolidayHoursMode;
    hours?: HoursRange[];
}

export interface HolidaySchedule {
    defaultHours: HoursRange[];
    holidays: Holiday[];
    /**
     * The region whose public holidays apply. Absent means "use the data type's Default region";
     * `''` means "no region", chosen explicitly.
     */
    region?: string;
    regionHolidays?: RegionHolidayOverride[];
}

export type HolidayKind = 'fixed' | 'rule' | 'regionHoliday';

/** Where the holiday's dates come from. A reference wins over a rule, as on the server. */
export function holidayKind(holiday: Holiday): HolidayKind {
    if (holiday.regionHoliday) return 'regionHoliday';
    if (holiday.rule) return 'rule';
    return 'fixed';
}

/**
 * Why a holiday is not acceptable. A code rather than a sentence, because this module is DOM-free
 * and cannot reach Umbraco's localisation - the element translates it.
 */
export type HolidayError =
    | 'nameRequired'
    | 'startDateInvalid'
    | 'endDateInvalid'
    | 'endBeforeStart'
    | 'customNeedsHours'
    | 'ruleIncomplete'
    | 'regionHolidayRequired';

/** Today as ISO `YYYY-MM-DD` in `zone`, or the browser's own timezone (not UTC) when none is given. */
export function todayIso(zone?: string, now?: Date): string {
    return todayIn(zone, now);
}

/**
 * Whether `value` is a real calendar date in ISO form. Rejects 2026-02-29, which `new Date()`
 * would silently roll forward to 1 March.
 */
export function isValidDate(value: unknown): value is string {
    if (typeof value !== 'string' || !DATE_PATTERN.test(value)) return false;

    const [year, month, day] = value.split('-').map(Number);
    if (month < 1 || month > 12 || day < 1) return false;

    // Day 0 of the next month is the last day of this one.
    return day <= new Date(year, month, 0).getDate();
}

/**
 * `iso` moved by `days`, for request windows only - holiday dates themselves always come from the
 * server. Worked in UTC, so a daylight-saving change can't shift the day.
 */
export function addDays(iso: string, days: number): string {
    const date = new Date(`${iso}T00:00:00Z`);
    date.setUTCDate(date.getUTCDate() + days);
    return date.toISOString().slice(0, 10);
}

/** ISO dates sort lexicographically, so no parsing is needed to compare them. */
export function compareDates(left: string, right: string): number {
    return left < right ? -1 : left > right ? 1 : 0;
}

/**
 * A repeating holiday never expires, because it recurs, and nor does one whose dates come from a
 * rule or a region's list. Mirrors the server rule exactly.
 */
export function isExpired(holiday: Holiday, today: string): boolean {
    return (
        holidayKind(holiday) === 'fixed' &&
        !holiday.repeatYearly &&
        compareDates(holiday.end, today) < 0
    );
}

/**
 * The end date to use after `start` changed: the existing `end` when it still makes sense, or
 * `start` itself when it has fallen behind or is unusable.
 *
 * An unusable `start` leaves `end` untouched - there is nothing to anchor to, and discarding a
 * value the editor may still be part-way through typing would be worse than leaving it invalid.
 */
export function endFollowingStart(start: string, end: string): string {
    if (!isValidDate(start)) return end;
    if (!isValidDate(end)) return start;

    return compareDates(end, start) < 0 ? start : end;
}

export function emptyHoliday(today: string): Holiday {
    return { name: '', start: today, end: today, repeatYearly: false, hoursMode: 'default', hours: [] };
}

/**
 * Problems visible without the form being finished: values that contradict each other, rather
 * than values not yet supplied.
 *
 * Safe to show on every keystroke, which is why the required-field rules are not in here - a new
 * holiday would otherwise open complaining about a name nobody has had a chance to type. Half-typed
 * dates are ignored for the same reason: there is nothing meaningful to compare yet.
 */
export function holidayConsistencyError(holiday: Holiday): HolidayError | null {
    if (
        holidayKind(holiday) === 'fixed' &&
        isValidDate(holiday.start) &&
        isValidDate(holiday.end) &&
        compareDates(holiday.end, holiday.start) < 0
    ) {
        return 'endBeforeStart';
    }

    if (holiday.hoursMode === 'custom' && holiday.hours.length === 0) {
        return 'customNeedsHours';
    }

    return null;
}

/** Returns the first problem with `holiday`, or null when it is fit to save. */
export function validateHoliday(holiday: Holiday): HolidayError | null {
    if (holiday.name.trim().length === 0) return 'nameRequired';
    if (holidayKind(holiday) === 'fixed') {
        if (!isValidDate(holiday.start)) return 'startDateInvalid';
        if (!isValidDate(holiday.end)) return 'endDateInvalid';
    }

    return holidayConsistencyError(holiday);
}

function sanitizeMode(raw: unknown): HolidayHoursMode {
    const value = typeof raw === 'string' ? (raw.toLowerCase() as HolidayHoursMode) : 'default';
    return MODES.includes(value) ? value : 'default';
}

/** A whole number of days, 0-366; 0 for anything unusable. */
function sanitizeDays(raw: unknown): number {
    if (typeof raw !== 'number' || !Number.isFinite(raw)) return 0;
    return Math.min(MAX_WIDENING_DAYS, Math.max(0, Math.trunc(raw)));
}

function sanitizeReference(raw: unknown): RegionHolidayReference | undefined {
    if (raw === null || typeof raw !== 'object') return undefined;

    const { region, id } = raw as Record<string, unknown>;
    if (typeof region !== 'string' || typeof id !== 'string') return undefined;
    if (region.trim().length === 0 || id.trim().length === 0) return undefined;

    return { region: region.trim().toUpperCase(), id: id.trim() };
}

function sanitizeHoliday(raw: unknown): Holiday | null {
    if (raw === null || typeof raw !== 'object') return null;

    const source = raw as Record<string, unknown>;
    const regionHoliday = sanitizeReference(source.regionHoliday);
    const rule =
        regionHoliday === undefined && typeof source.rule === 'string' && source.rule.trim().length > 0
            ? source.rule.trim()
            : undefined;
    const fixed = regionHoliday === undefined && rule === undefined;

    let first = source.start;
    let second = source.end;
    if (!fixed) {
        // The server ignores these dates for a rule or a reference, but still reads them as dates,
        // so an unusable one is replaced rather than written back.
        const fallback = isValidDate(first) ? first : isValidDate(second) ? second : '2000-01-01';
        if (!isValidDate(first)) first = fallback;
        if (!isValidDate(second)) second = fallback;
    }
    if (!isValidDate(first) || !isValidDate(second)) return null;

    // A reversed pair is a fixable mistake, so swap rather than discard the holiday - the same
    // reasoning that keeps expired holidays visible in the editor.
    const [start, end] = compareDates(first, second) <= 0 ? [first, second] : [second, first];

    const holiday: Holiday = {
        name: typeof source.name === 'string' ? source.name : '',
        start,
        end,
        repeatYearly: source.repeatYearly === true,
        hoursMode: sanitizeMode(source.hoursMode),
        hours: sanitizeRanges(source.hours),
    };

    if (rule !== undefined) holiday.rule = rule;
    if (regionHoliday !== undefined) holiday.regionHoliday = regionHoliday;

    const daysBefore = sanitizeDays(source.daysBefore);
    const daysAfter = sanitizeDays(source.daysAfter);
    if (daysBefore > 0) holiday.daysBefore = daysBefore;
    if (daysAfter > 0) holiday.daysAfter = daysAfter;

    return holiday;
}

function sanitizeOverride(raw: unknown): RegionHolidayOverride | null {
    if (raw === null || typeof raw !== 'object') return null;

    const source = raw as Record<string, unknown>;
    if (typeof source.id !== 'string' || source.id.trim().length === 0) return null;

    const override: RegionHolidayOverride = { id: source.id.trim() };
    if (typeof source.enabled === 'boolean') override.enabled = source.enabled;
    if (typeof source.name === 'string' && source.name.trim().length > 0) override.name = source.name;

    const daysBefore = sanitizeDays(source.daysBefore);
    const daysAfter = sanitizeDays(source.daysAfter);
    if (daysBefore > 0) override.daysBefore = daysBefore;
    if (daysAfter > 0) override.daysAfter = daysAfter;

    if (source.hoursMode !== undefined) {
        const mode = sanitizeMode(source.hoursMode);
        if (mode !== 'default') override.hoursMode = mode;
    }
    const hours = sanitizeRanges(source.hours);
    if (hours.length > 0) override.hours = hours;

    return override;
}

/**
 * Coerces a stored value of unknown provenance into a usable schedule.
 *
 * Writes only the keys that carry something, so a value saved before region holidays existed comes
 * back byte-identical and loading it never marks the document changed.
 */
export function sanitizeSchedule(raw: unknown): HolidaySchedule {
    if (raw === null || typeof raw !== 'object') return { defaultHours: [], holidays: [] };

    const source = raw as Record<string, unknown>;
    const holidays = Array.isArray(source.holidays) ? source.holidays : [];

    const schedule: HolidaySchedule = {
        defaultHours: sanitizeRanges(source.defaultHours),
        holidays: holidays
            .map(sanitizeHoliday)
            .filter((holiday): holiday is Holiday => holiday !== null),
    };

    if (typeof source.region === 'string') schedule.region = source.region.trim().toUpperCase();
    if (Array.isArray(source.regionHolidays)) {
        schedule.regionHolidays = source.regionHolidays
            .map(sanitizeOverride)
            .filter((override): override is RegionHolidayOverride => override !== null);
    }

    return schedule;
}

/** Whether a holiday of the region's list is observed: public ones are, others only when switched on. */
export function isRegionHolidayEnabled(type: string, override?: RegionHolidayOverride): boolean {
    return override?.enabled ?? type === 'public';
}

/** The override for `id`; the last one wins when a hand-edited value repeats an id, as on the server. */
export function overrideFor(
    overrides: RegionHolidayOverride[] | undefined,
    id: string,
): RegionHolidayOverride | undefined {
    if (!overrides) return undefined;
    for (let index = overrides.length - 1; index >= 0; index -= 1) {
        if (overrides[index].id === id) return overrides[index];
    }
    return undefined;
}

/**
 * `overrides` with every entry for `next.id` replaced by `next`, normalised: anything equal to the
 * default is left out, and an override left saying nothing is dropped altogether.
 */
export function withOverride(
    overrides: RegionHolidayOverride[] | undefined,
    next: RegionHolidayOverride,
    type: string,
): RegionHolidayOverride[] {
    const others = (overrides ?? []).filter((override) => override.id !== next.id);
    const normalised = sanitizeOverride(next);
    if (normalised === null) return others;

    if (normalised.enabled === (type === 'public')) delete normalised.enabled;

    return Object.keys(normalised).length > 1 ? [...others, normalised] : others;
}

/** The holiday the dialog edits for one row of the region's list. */
export function holidayForRegionRow(
    row: { id: string; name: string; start: string; end: string },
    override?: RegionHolidayOverride,
): Holiday {
    const holiday: Holiday = {
        name: override?.name ?? row.name,
        start: row.start,
        end: row.end,
        repeatYearly: false,
        hoursMode: override?.hoursMode ?? 'default',
        hours: (override?.hours ?? []).map((range) => ({ ...range })),
    };
    if (override?.daysBefore) holiday.daysBefore = override.daysBefore;
    if (override?.daysAfter) holiday.daysAfter = override.daysAfter;
    return holiday;
}

/**
 * The override after the dialog saved `edited` for region holiday `id`: days and hours come from the
 * dialog, while `enabled` and `name`, which the dialog does not edit, are kept from `existing`.
 * Not yet normalised - pass the result through `withOverride`.
 */
export function overrideFromRegionHoliday(
    existing: RegionHolidayOverride | undefined,
    id: string,
    edited: Holiday,
    type: string,
): RegionHolidayOverride {
    const override: RegionHolidayOverride = { id };
    if (existing?.enabled !== undefined) override.enabled = existing.enabled;
    if (existing?.name) override.name = existing.name;
    if (edited.daysBefore) override.daysBefore = edited.daysBefore;
    if (edited.daysAfter) override.daysAfter = edited.daysAfter;
    if (edited.hoursMode !== 'default') override.hoursMode = edited.hoursMode;
    if (edited.hoursMode === 'custom' && edited.hours.length > 0) {
        override.hours = edited.hours.map((range) => ({ ...range }));
    }

    return withOverride([], override, type)[0] ?? { id };
}

/**
 * Fixed holidays by start date, then name; holidays whose dates come from a rule or a region's list
 * after them, by name, since their stored start means nothing.
 */
export function sortHolidays(holidays: Holiday[]): Holiday[] {
    return [...holidays].sort((left, right) => {
        const leftFixed = holidayKind(left) === 'fixed';
        const rightFixed = holidayKind(right) === 'fixed';
        if (leftFixed !== rightFixed) return leftFixed ? -1 : 1;

        return (
            (leftFixed ? compareDates(left.start, right.start) : 0) ||
            left.name.localeCompare(right.name)
        );
    });
}

export function formatDateRange(holiday: Holiday): string {
    return holiday.start === holiday.end ? holiday.start : `${holiday.start} – ${holiday.end}`;
}

/**
 * A copy of `holiday` under a name nothing in `existingNames` is using.
 *
 * `copyWord` is supplied by the caller because this module is DOM-free and cannot reach Umbraco's
 * localisation - the same reason HolidayError is a code rather than a sentence.
 *
 * `hours` is deep-copied: sharing the array would make editing the duplicate edit the original.
 */
export function duplicateHoliday(
    holiday: Holiday,
    existingNames: string[],
    copyWord: string,
): Holiday {
    const taken = new Set(existingNames);
    const base = holiday.name.trim();
    const suffix = (attempt: number) =>
        attempt === 1 ? `(${copyWord})` : `(${copyWord} ${attempt})`;
    const nameFor = (attempt: number) => (base ? `${base} ${suffix(attempt)}` : suffix(attempt));

    let attempt = 1;
    while (taken.has(nameFor(attempt))) attempt += 1;

    const copy: Holiday = {
        ...holiday,
        name: nameFor(attempt),
        hours: holiday.hours.map((range) => ({ ...range })),
    };
    if (holiday.regionHoliday) copy.regionHoliday = { ...holiday.regionHoliday };
    return copy;
}
