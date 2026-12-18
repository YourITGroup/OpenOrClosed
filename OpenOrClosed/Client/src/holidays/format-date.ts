import type { UmbLocalizationController } from '@umbraco-cms/backoffice/localization-api';

const DATE_FORMAT: Intl.DateTimeFormatOptions = {
    weekday: 'short',
    day: 'numeric',
    month: 'short',
    year: 'numeric',
    // The ISO date is read at UTC midnight and shown in UTC, so no zone can move it a day.
    timeZone: 'UTC',
};

/** A date as the editor reads it, e.g. "Fri 25 Dec 2026", in the backoffice user's language. */
export function formatIsoDate(host: { localize: UmbLocalizationController }, iso: string): string {
    return host.localize.date(`${iso}T00:00:00Z`, DATE_FORMAT);
}

/** One date, or "start – end". */
export function formatIsoRange(host: { localize: UmbLocalizationController }, start: string, end: string): string {
    return start === end ? formatIsoDate(host, start) : `${formatIsoDate(host, start)} – ${formatIsoDate(host, end)}`;
}
