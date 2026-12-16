import { isValidDate } from './holiday.js';

/**
 * The HolidayRules rule strings the holiday dialog writes, and reading them back.
 *
 * Only these forms are written, each checked against the engine through rule-contract.json, which
 * the server's RuleContractTests evaluate too. Anything else is a custom rule: `parseRule` gives
 * null, and the dialog keeps the raw string rather than rewriting it.
 */

export type Weekday = 'monday' | 'tuesday' | 'wednesday' | 'thursday' | 'friday' | 'saturday' | 'sunday';

export const WEEKDAYS: readonly Weekday[] = [
    'monday',
    'tuesday',
    'wednesday',
    'thursday',
    'friday',
    'saturday',
    'sunday',
];

export type RuleNth = 1 | 2 | 3 | 4 | 5 | 'last';

export type RuleModel =
    | { kind: 'date'; month: number; day: number }
    | { kind: 'easter'; offset: number }
    | { kind: 'weekday'; nth: RuleNth; weekday: Weekday; month: number | 'every' }
    | { kind: 'everyWeeks'; weeks: number; since: string };

export type RuleKind = RuleModel['kind'];

export const MAX_EASTER_OFFSET = 99;
export const MAX_WEEKS = 52;

// The engine reads month names only in English and only capitalised: `june` is invalid.
const MONTHS = [
    'January',
    'February',
    'March',
    'April',
    'May',
    'June',
    'July',
    'August',
    'September',
    'October',
    'November',
    'December',
];

const ORDINALS = ['1st', '2nd', '3rd', '4th', '5th'];

/** Days in each month, allowing 29 February: a rule repeats every year, leap or not. */
const MONTH_LENGTHS = [31, 29, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];

const pad = (value: number) => String(value).padStart(2, '0');

const isInteger = (value: unknown, min: number, max: number): value is number =>
    typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;

const isMonth = (value: unknown): value is number => isInteger(value, 1, 12);

/** The rule string for `model`, or null when the model is incomplete or out of range. */
export function buildRule(model: RuleModel): string | null {
    switch (model.kind) {
        case 'date':
            if (!isMonth(model.month) || !isInteger(model.day, 1, MONTH_LENGTHS[model.month - 1])) return null;
            return `${pad(model.month)}-${pad(model.day)}`;

        case 'easter':
            if (!isInteger(model.offset, -MAX_EASTER_OFFSET, MAX_EASTER_OFFSET)) return null;
            return model.offset === 0 ? 'easter' : `easter ${model.offset}`;

        case 'weekday': {
            if (!WEEKDAYS.includes(model.weekday)) return null;
            if (model.month === 'every') {
                if (model.nth === 'last') return `last ${model.weekday} in every month`;
                if (!isInteger(model.nth, 1, 5)) return null;
                return `${ORDINALS[model.nth - 1]} ${model.weekday} in every month`;
            }

            if (!isMonth(model.month)) return null;
            if (model.nth === 'last') {
                // The engine has no "last <weekday> in <month>"; the weekday strictly before the 1st
                // of the next month is the same day. December wraps to 1 January.
                return `${model.weekday} before ${pad((model.month % 12) + 1)}-01`;
            }
            // A 5th weekday spills into the next month in some years, so one month offers 1st-4th.
            if (!isInteger(model.nth, 1, 4)) return null;
            return `${ORDINALS[model.nth - 1]} ${model.weekday} in ${MONTHS[model.month - 1]}`;
        }

        case 'everyWeeks':
            if (!isInteger(model.weeks, 1, MAX_WEEKS) || !isValidDate(model.since)) return null;
            return `every ${model.weeks} ${model.weeks === 1 ? 'week' : 'weeks'} since ${model.since}`;
    }
}

const DATE_RULE = /^(\d{2})-(\d{2})$/;
const EASTER_RULE = /^easter(?: ([+-]?\d{1,2}))?$/;
const WEEKDAY_IN_RULE = /^(1st|2nd|3rd|4th|5th|last) ([a-z]+) in (every month|[A-Za-z]+)$/i;
const WEEKDAY_BEFORE_RULE = /^([a-z]+) before (\d{2})-01$/i;
const EVERY_WEEKS_RULE = /^every (\d{1,2}) weeks? since (\d{4}-\d{2}-\d{2})$/;

function weekdayOf(text: string): Weekday | null {
    const lower = text.toLowerCase() as Weekday;
    return WEEKDAYS.includes(lower) ? lower : null;
}

/** Only accepts what `buildRule` gives back unchanged. */
function confirmed(rule: string, model: RuleModel | null): RuleModel | null {
    if (model === null) return null;
    const built = buildRule(model);
    return built !== null && built.toLowerCase() === canonical(rule).toLowerCase() ? model : null;
}

/** Spellings the engine reads the same as the ones `buildRule` writes. */
function canonical(rule: string): string {
    return rule.replace(/^easter \+/, 'easter ').replace(/^(every 1) weeks /, '$1 week ');
}

/** The model for a rule the dialog can show, or null for anything else: a custom rule. */
export function parseRule(rule: string): RuleModel | null {
    const text = rule.trim();

    let match = DATE_RULE.exec(text);
    if (match) return confirmed(text, { kind: 'date', month: Number(match[1]), day: Number(match[2]) });

    match = EASTER_RULE.exec(text);
    if (match) return confirmed(text, { kind: 'easter', offset: match[1] ? Number(match[1]) : 0 });

    match = WEEKDAY_IN_RULE.exec(text);
    if (match) {
        const weekday = weekdayOf(match[2]);
        if (weekday === null) return null;

        const which = match[1].toLowerCase();
        const nth: RuleNth = which === 'last' ? 'last' : ((ORDINALS.indexOf(which) + 1) as RuleNth);

        if (match[3].toLowerCase() === 'every month') {
            return confirmed(text, { kind: 'weekday', nth, weekday, month: 'every' });
        }
        // Capitalised exactly, as the engine requires: `june` is a custom (and invalid) rule.
        const month = MONTHS.indexOf(match[3]) + 1;
        if (month === 0 || nth === 'last') return null;
        return confirmed(text, { kind: 'weekday', nth, weekday, month });
    }

    match = WEEKDAY_BEFORE_RULE.exec(text);
    if (match) {
        const weekday = weekdayOf(match[1]);
        const next = Number(match[2]);
        if (weekday === null || !isMonth(next)) return null;
        return confirmed(text, { kind: 'weekday', nth: 'last', weekday, month: next === 1 ? 12 : next - 1 });
    }

    match = EVERY_WEEKS_RULE.exec(text);
    if (match) return confirmed(text, { kind: 'everyWeeks', weeks: Number(match[1]), since: match[2] });

    return null;
}
