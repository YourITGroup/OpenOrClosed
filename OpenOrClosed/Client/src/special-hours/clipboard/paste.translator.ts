import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbClipboardPastePropertyValueTranslator } from '@umbraco-cms/backoffice/clipboard';
import { unwrapEntryValue, type OocClipboardEntryValue } from '../../clipboard/entry-value.js';
import { isKnownZone, readTimeZoneSettings, todayIn } from '../../shared/time-zone.js';
import type { SpecialDay } from '../ooc-property-editor-ui-special-hours.element.js';

/** Umbraco hands a property editor its config as this array, values sometimes stringified. */
export type OocPropertyEditorConfig = Array<{ alias: string; value: unknown }>;

/** `YYYY-MM-DD` from a stored date, ignoring any time or timezone that came with it. */
function dateKey(date: string): string {
    return /^(\d{4})-(\d{2})-(\d{2})/.exec(date)?.[0] ?? '';
}

function readBoolean(config: OocPropertyEditorConfig, alias: string, fallback: boolean): boolean {
    const entry = config.find((item) => item.alias === alias);
    if (entry === undefined) return fallback;
    if (typeof entry.value === 'string') return entry.value === '1' || entry.value === 'true';
    return !!entry.value;
}

/**
 * Special hours need no sanitising in `translate`: it gets no config, and the element's
 * `_removeOldDates` already runs against the pasted value.
 *
 * `isCompatibleValue` earns its place though. With `removeOldDates` on, an entry whose dates are
 * all in the past pastes successfully and is then filtered away to nothing, so the editor watches
 * a paste do nothing at all. Better to hide the entry from the picker.
 */
export class OocSpecialHoursClipboardPasteTranslator
    extends UmbControllerBase
    implements
        UmbClipboardPastePropertyValueTranslator<
            OocClipboardEntryValue<SpecialDay[]>,
            SpecialDay[],
            OocPropertyEditorConfig
        >
{
    async translate(entryValue: OocClipboardEntryValue<SpecialDay[]>): Promise<SpecialDay[]> {
        return unwrapEntryValue<SpecialDay[]>(entryValue);
    }

    async isCompatibleValue(
        propertyValue: SpecialDay[],
        config: OocPropertyEditorConfig,
    ): Promise<boolean> {
        // `removeOldDates` defaults to true in the data type's defaultData, so an absent setting is on.
        if (!readBoolean(config ?? [], 'removeOldDates', true)) return true;

        // A translator has no property dataset, so a zone held in the `timeZoneProperty` is out of
        // its sight: it uses the data type zone, or the browser's today. The element removes past
        // dates in the effective zone after the paste, so at worst an entry within a day of expiry
        // is offered and then trimmed, or hidden a day early. A junk setting must not throw here.
        const zone = readTimeZoneSettings(config ?? []).timeZone;
        const today = todayIn(zone && isKnownZone(zone) ? zone : undefined);

        return (propertyValue ?? []).some((day) => !day.date || dateKey(day.date) >= today);
    }
}

export { OocSpecialHoursClipboardPasteTranslator as api };
