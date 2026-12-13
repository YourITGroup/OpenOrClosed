/** The zone-related settings a data type can carry. Blank values are `undefined`. */
export interface OocTimeZoneSettings {
    timeZone?: string;
    timeZoneProperty?: string;
}

/**
 * Today as ISO `YYYY-MM-DD` in `zone`, or in the browser's own zone when none is given. Built from
 * the formatted parts because a locale's date pattern is CLDR data that changes between releases.
 */
export function todayIn(zone?: string, now: Date = new Date()): string {
    const parts = new Intl.DateTimeFormat('en', {
        timeZone: zone,
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
    }).formatToParts(now);
    const part = (type: Intl.DateTimeFormatPartTypes) => parts.find((p) => p.type === type)?.value ?? '';
    return `${part('year')}-${part('month')}-${part('day')}`;
}

/**
 * Whether this runtime recognises `zone` as an IANA time zone id. Intl also accepts offsets such as
 * `+10:00`, which the server's `TimeZoneInfo` does not, so those are refused to keep the two agreeing.
 */
export function isKnownZone(zone: string): boolean {
    if (/^[+\-\u2212]/.test(zone.trim())) return false;
    try {
        new Intl.DateTimeFormat('en', { timeZone: zone });
        return true;
    } catch {
        return false;
    }
}

/** The zone's offset at `now`, for example `UTC+11:00`. Taken at `now` because daylight saving moves it. */
export function offsetLabel(zone: string, now: Date = new Date()): string {
    const part = new Intl.DateTimeFormat('en', { timeZone: zone, timeZoneName: 'longOffset' })
        .formatToParts(now)
        .find((p) => p.type === 'timeZoneName')?.value;
    // Intl reports a zero offset as bare "GMT"; otherwise "GMT+11:00".
    if (!part || part === 'GMT') return 'UTC+00:00';
    return part.replace('GMT', 'UTC');
}

/** A data type's config entries; `UmbPropertyEditorConfigCollection` is one, with `value` optional. */
type ConfigEntries = ReadonlyArray<{ alias: string; value?: unknown }>;

function readSetting(config: ConfigEntries, alias: string): string | undefined {
    const value = config.find((c) => c.alias === alias)?.value;
    if (typeof value !== 'string') return undefined;
    const trimmed = value.trim();
    return trimmed === '' ? undefined : trimmed;
}

/** Reads the zone settings from a data type's config, trimming strings and turning blanks into `undefined`. */
export function readTimeZoneSettings(config: ConfigEntries | undefined): OocTimeZoneSettings {
    const entries = config ?? [];
    return {
        timeZone: readSetting(entries, 'timeZone'),
        timeZoneProperty: readSetting(entries, 'timeZoneProperty'),
    };
}
