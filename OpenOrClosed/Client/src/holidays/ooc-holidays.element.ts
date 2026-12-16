import { css, customElement, html, property, state, type PropertyValues } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UmbChangeEvent } from '@umbraco-cms/backoffice/event';
import { umbOpenModal } from '@umbraco-cms/backoffice/modal';
import type {
    UmbPropertyEditorConfigCollection,
    UmbPropertyEditorUiElement,
} from '@umbraco-cms/backoffice/property-editor';
import {
    formatRange,
    sanitizePreset,
    sanitizeRanges,
    type HoursRange,
} from '../timeline/time-range.js';
import { OOC_RANGE_MODAL } from '../timeline/range-modal.token.js';
import '../timeline/ooc-timeline.element.js';
import { OOC_HOLIDAY_MODAL } from './holiday-modal.token.js';
import { OOC_COPY_TARGETS_MODAL } from '../copy-targets/copy-targets.token.js';
import { readTimeZoneSettings } from '../shared/time-zone.js';
import { OocTimeZoneSourceController, type OocTimeZoneState } from '../time-zone/time-zone-source.controller.js';
import '../time-zone/ooc-time-zone-line.element.js';
import './ooc-public-holidays.element.js';
import {
    findRegion,
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    type OocHolidayPreview,
    type OocHolidayPreviewRequest,
    type OocHolidayRegistryApi,
    type OocRegion,
} from '../holiday-registry/holiday-registry.js';
import { formatIsoDate, formatIsoRange } from './format-date.js';
import { parseRule, WEEKDAYS, type RuleModel } from './rule.js';
import {
    duplicateHoliday,
    emptyHoliday,
    formatDateRange,
    holidayKind,
    isExpired,
    sanitizeSchedule,
    sortHolidays,
    todayIso,
    type Holiday,
    type HolidaySchedule,
    type RegionHolidayOverride,
} from './holiday.js';

/** Passed to `_editHoliday` to mean "append a new one" rather than edit an existing row. */
const NEW_HOLIDAY = -1;

@customElement('ooc-holidays')
export class OocHolidaysElement extends UmbLitElement implements UmbPropertyEditorUiElement {
    @property({ type: Object })
    value: HolidaySchedule = { defaultHours: [], holidays: [] };

    @property({ attribute: false })
    config?: UmbPropertyEditorConfigCollection;

    /**
     * Which zone these holidays are in. Display and "today" only: expiry is shown, never applied,
     * so a zone arriving late re-renders the marking without touching `value`.
     */
    @state()
    private _zoneState: OocTimeZoneState = { source: 'none', settled: true };

    private _zoneSource = new OocTimeZoneSourceController(this, (state) => (this._zoneState = state));

    @state()
    private _regionTree?: OocRegion[];

    #registry?: OocHolidayRegistryApi;
    /** Next dates of rule and reference rows, by request; null when the request failed. */
    #previews = new Map<string, OocHolidayPreview | null>();
    #pending = new Set<string>();

    constructor() {
        super();
        this.consumeContext(OOC_HOLIDAY_REGISTRY_CONTEXT, (registry) => {
            this.#registry = registry;
            registry?.regions().then(
                (tree) => (this._regionTree = tree),
                () => {
                    // Region names fall back to the path.
                },
            );
            this.requestUpdate();
        });
    }

    /** What to ask the server for a rule or reference row: its next dates, a year ahead. */
    private _previewRequest(holiday: Holiday, today: string): OocHolidayPreviewRequest | null {
        const kind = holidayKind(holiday);
        if (kind === 'fixed') return null;
        return {
            ...(kind === 'rule' ? { rule: holiday.rule } : { regionHoliday: holiday.regionHoliday }),
            daysBefore: holiday.daysBefore ?? 0,
            daysAfter: holiday.daysAfter ?? 0,
            years: 1,
            from: today,
        };
    }

    protected override updated(changed: PropertyValues<this>) {
        super.updated(changed);
        const registry = this.#registry;
        if (!registry) return;

        const today = this._today();
        for (const holiday of this._schedule.holidays) {
            const request = this._previewRequest(holiday, today);
            if (!request) continue;
            const key = JSON.stringify(request);
            if (this.#previews.has(key) || this.#pending.has(key)) continue;

            this.#pending.add(key);
            registry.preview(request).then(
                (result) => this.#previewDone(key, result),
                () => this.#previewDone(key, null),
            );
        }
    }

    #previewDone(key: string, result: OocHolidayPreview | null) {
        this.#pending.delete(key);
        this.#previews.set(key, result);
        this.requestUpdate();
    }

    private _previewOf(holiday: Holiday, today: string): OocHolidayPreview | null | undefined {
        const request = this._previewRequest(holiday, today);
        return request ? this.#previews.get(JSON.stringify(request)) : undefined;
    }

    private _monthName(month: number): string {
        return this.localize.date(`2026-${String(month).padStart(2, '0')}-01T00:00:00Z`, { month: 'long', timeZone: 'UTC' });
    }

    private _weekdayName(weekday: string): string {
        // 5 January 2026 is a Monday.
        const day = 5 + WEEKDAYS.indexOf(weekday as never);
        return this.localize.date(`2026-01-${String(day).padStart(2, '0')}T00:00:00Z`, { weekday: 'long', timeZone: 'UTC' });
    }

    private _describeRule(model: RuleModel): string {
        switch (model.kind) {
            case 'date':
                return this.localize.term('openOrClosed_repeatsDate', model.day, this._monthName(model.month));
            case 'easter':
                return model.offset === 0
                    ? this.localize.term('openOrClosed_repeatsEasterSunday')
                    : this.localize.term('openOrClosed_repeatsEaster', model.offset);
            case 'weekday':
                return this.localize.term(
                    'openOrClosed_repeatsWeekday',
                    this.localize.term(model.nth === 'last' ? 'openOrClosed_repeatsLast' : `openOrClosed_repeatsOrdinal${model.nth}`),
                    this._weekdayName(model.weekday),
                    model.month === 'every'
                        ? this.localize.term('openOrClosed_repeatsEveryMonth')
                        : this._monthName(model.month),
                );
            case 'everyWeeks':
                return this.localize.term('openOrClosed_repeatsEveryWeeks', model.weeks, formatIsoDate(this, model.since));
        }
    }

    /** The Repeats column: yes or no for fixed dates, the rule in words, or where a reference is from. */
    private _repeatsText(holiday: Holiday): string {
        switch (holidayKind(holiday)) {
            case 'rule': {
                const model = parseRule(holiday.rule!);
                return model ? this._describeRule(model) : this.localize.term('openOrClosed_repeatsRule', holiday.rule!);
            }
            case 'regionHoliday': {
                const path = holiday.regionHoliday!.region;
                const name = (this._regionTree && findRegion(this._regionTree, path)?.name) ?? path;
                return this.localize.term('openOrClosed_repeatsFromRegion', name);
            }
            default:
                return this.localize.term(holiday.repeatYearly ? 'general_yes' : 'general_no');
        }
    }

    /** The Dates column: the stored dates, or a rule's or reference's next occurrence from the server. */
    private _datesText(holiday: Holiday, today: string): string {
        if (holidayKind(holiday) === 'fixed') {
            // A rule's or reference's next dates already include the extra days; a fixed holiday's
            // stored dates don't, so say so, or the widening would be invisible.
            const before = holiday.daysBefore ?? 0;
            const after = holiday.daysAfter ?? 0;
            return before || after
                ? `${formatDateRange(holiday)} (${this.localize.term('openOrClosed_extraDays', before, after)})`
                : formatDateRange(holiday);
        }

        const preview = this._previewOf(holiday, today);
        if (preview === undefined) return '…';
        const next = preview?.status === 'ok' ? preview.occurrences[0] : undefined;
        return next ? formatIsoRange(this, next.start, next.end) : '—';
    }

    protected override willUpdate(changed: PropertyValues<this>) {
        super.willUpdate(changed);
        if (changed.has('config')) this._zoneSource.setSettings(readTimeZoneSettings(this.config));
    }

    /** Today in the effective zone, or the browser's when there is none. */
    private _today(): string {
        return todayIso(this._zoneState.zone);
    }

    private _setting(alias: string): unknown {
        return this.config?.getValueByAlias(alias);
    }

    private get _use24Hour(): boolean {
        // Only an explicit false turns it off; an unset value keeps the 24-hour default.
        return this._setting('time_24hr') !== false;
    }

    private get _showAppointmentOnly(): boolean {
        return this._setting('showAppointmentOnly') === true;
    }

    /**
     * The configured blocks, ready to apply. The appointment flag is dropped here, as the setting is
     * read, rather than when a preset is applied - so the ghost preview shows exactly what a click
     * will produce.
     */
    private get _presetHours(): HoursRange[] {
        return sanitizePreset(this._setting('presetHours'), this._showAppointmentOnly);
    }

    private get _schedule(): HolidaySchedule {
        return sanitizeSchedule(this.value);
    }

    private _commit(schedule: HolidaySchedule) {
        this.value = schedule;

        // UmbChangeEvent is bubbles-but-not-composed on purpose: <umb-property> reads
        // composedPath()[0] and rejects anything whose target is not this element. That is why
        // ooc-timeline's own `change` event stays uncomposed - it must not escape this tree.
        this.dispatchEvent(new UmbChangeEvent());
    }

    private _setDefaultHours(defaultHours: HoursRange[]) {
        this._commit({ ...this._schedule, defaultHours });
    }

    /** The data type's Default region, used while the value has no region of its own. */
    private get _defaultRegion(): string | undefined {
        const setting = this._setting('defaultRegion');
        return typeof setting === 'string' && setting.trim() ? setting.trim() : undefined;
    }

    private _setRegion(region: string) {
        this._commit({ ...this._schedule, region });
    }

    private _setRegionHolidays(regionHolidays: RegionHolidayOverride[]) {
        this._commit({ ...this._schedule, regionHolidays });
    }

    private _setHolidays(holidays: Holiday[]) {
        this._commit({ ...this._schedule, holidays });
    }

    private async _editDefaultRange(index: number) {
        try {
            const result = await umbOpenModal(this, OOC_RANGE_MODAL, {
                data: {
                    ranges: this._schedule.defaultHours,
                    index,
                    showAppointmentOnly: this._showAppointmentOnly,
                },
            });

            this._setDefaultHours(result.ranges);
        } catch {
            // Dismissed - leave the default hours as they were.
        }
    }

    /** `index` is a position in the sorted list, or NEW_HOLIDAY to add one. */
    private async _editHoliday(index: number) {
        const schedule = this._schedule;
        const holidays = sortHolidays(schedule.holidays);
        const holiday = index === NEW_HOLIDAY ? emptyHoliday(this._today()) : holidays[index];

        if (!holiday) return;

        try {
            const result = await umbOpenModal(this, OOC_HOLIDAY_MODAL, {
                data: {
                    holiday,
                    defaultHours: schedule.defaultHours,
                    presetHours: this._presetHours,
                    use24Hour: this._use24Hour,
                    showAppointmentOnly: this._showAppointmentOnly,
                    timeZone: this._zoneState.zone,
                },
            });

            if (result.holiday === null) {
                this._setHolidays(holidays.filter((_, i) => i !== index));
                return;
            }

            this._setHolidays(
                index === NEW_HOLIDAY
                    ? [...holidays, result.holiday]
                    : holidays.map((entry, i) => (i === index ? result.holiday! : entry)),
            );
        } catch {
            // Dismissed - leave the holiday as it was.
        }
    }

    /** Appends a copy and opens it, because the date is the reason you duplicated it. */
    private async _duplicateHoliday(index: number) {
        const holidays = sortHolidays(this._schedule.holidays);
        const source = holidays[index];
        if (!source) return;

        const copy = duplicateHoliday(
            source,
            holidays.map((entry) => entry.name),
            this.localize.term('openOrClosed_copyWord'),
        );

        const appended = [...holidays, copy];
        this._setHolidays(appended);

        // Re-sorted, so the copy is not where it was appended.
        void this._editHoliday(sortHolidays(appended).indexOf(copy));
    }

    /** Copies one holiday's whole hours setting - mode and blocks - onto others. */
    private async _copyHolidayHours(index: number) {
        const holidays = sortHolidays(this._schedule.holidays);
        const source = holidays[index];
        if (!source) return;

        try {
            const result = await umbOpenModal(this, OOC_COPY_TARGETS_MODAL, {
                data: {
                    sourceLabel: source.name || this.localize.term('openOrClosed_holiday'),
                    targets: holidays
                        .map((entry, position) => ({ entry, position }))
                        .filter(({ position }) => position !== index)
                        .map(({ entry, position }) => ({
                            id: String(position),
                            label: entry.name || this.localize.term('openOrClosed_holiday'),
                            // Only custom blocks are work worth warning about losing.
                            occupied:
                                entry.hoursMode === 'custom' &&
                                sanitizeRanges(entry.hours).length > 0,
                        })),
                },
            });

            const positions = new Set(result.ids.map(Number).filter(Number.isInteger));
            if (positions.size === 0) return;

            this._setHolidays(
                holidays.map((entry, position) =>
                    positions.has(position)
                        ? {
                              ...entry,
                              hoursMode: source.hoursMode,
                              hours: source.hours.map((range) => ({ ...range })),
                          }
                        : entry,
                ),
            );
        } catch {
            // Dismissed - nothing copied.
        }
    }

    private _clearHolidayHours(index: number) {
        const holidays = sortHolidays(this._schedule.holidays);
        if (!holidays[index]) return;

        this._setHolidays(
            holidays.map((entry, position) =>
                position === index ? { ...entry, hoursMode: 'default' as const, hours: [] } : entry,
            ),
        );
    }

    private _removeExpired() {
        const today = this._today();
        this._setHolidays(this._schedule.holidays.filter((holiday) => !isExpired(holiday, today)));
    }

    /** The pill in the Hours column: what this holiday actually resolves to. */
    private _hoursSummary(holiday: Holiday): string {
        if (holiday.hoursMode === 'closed') return this.localize.term('openOrClosed_hoursClosed');
        if (holiday.hoursMode === 'default') return this.localize.term('general_default');

        const ranges = sanitizeRanges(holiday.hours);
        if (ranges.length === 0) return this.localize.term('openOrClosed_hoursClosed');

        const first = formatRange(ranges[0], this._use24Hour);
        return ranges.length > 1 ? `${first} +${ranges.length - 1}` : first;
    }

    static styles = css`
        :host {
            display: block;
        }
        .section {
            margin-bottom: var(--uui-size-space-5);
        }
        .section-head {
            display: flex;
            align-items: center;
            justify-content: space-between;
            margin-bottom: var(--uui-size-space-2);
        }
        h4 {
            margin: 0;
            font-size: var(--uui-type-small-size);
        }
        table {
            width: 100%;
            border-collapse: collapse;
            margin-bottom: var(--uui-size-space-2);
        }
        th {
            text-align: left;
            font-size: var(--uui-type-small-size);
            color: var(--uui-color-text-alt);
            font-weight: normal;
            padding: var(--uui-size-space-2);
            border-bottom: 1px solid var(--uui-color-border);
        }
        td {
            padding: var(--uui-size-space-2);
            border-bottom: 1px solid var(--uui-color-border);
            font-size: var(--uui-type-small-size);
        }
        tr.row {
            cursor: pointer;
        }
        tr.row:hover td {
            background: var(--uui-color-surface-alt);
        }
        /* Expired rows stay visible: a mistyped date nobody can see is one nobody can fix. */
        tr.expired td {
            opacity: 0.6;
        }
        .row-action {
            padding: 0;
            border: none;
            background: none;
            color: inherit;
            font: inherit;
            text-align: left;
            cursor: pointer;
        }
        .row-action:focus-visible {
            outline: 2px solid var(--uui-color-focus);
            outline-offset: 2px;
        }
        .pill {
            display: inline-block;
            padding: 0 var(--uui-size-space-2);
            border: 1px solid var(--uui-color-border);
            border-radius: 1em;
        }
        td.actions {
            width: 1%;
            text-align: right;
        }
        .sr-only {
            position: absolute;
            width: 1px;
            height: 1px;
            overflow: hidden;
            clip: rect(0 0 0 0);
            white-space: nowrap;
        }
        .warning {
            color: var(--uui-color-warning-emphasis, var(--uui-color-warning));
        }
        .empty {
            padding: var(--uui-size-space-4) 0;
            color: var(--uui-color-text-alt);
            font-size: var(--uui-type-small-size);
        }
    `;

    private _renderHolidayMenu(holiday: Holiday, index: number) {
        const hasOwnHours = holiday.hoursMode !== 'default' || holiday.hours.length > 0;

        return html`
            <umb-dropdown
                compact
                hide-expand
                look="secondary"
                label=${this.localize.term('openOrClosed_holidayActions', holiday.name)}>
                <uui-symbol-more slot="label"></uui-symbol-more>
                <uui-menu-item
                    label=${this.localize.term('openOrClosed_duplicateHoliday')}
                    @click-label=${() => this._duplicateHoliday(index)}></uui-menu-item>
                <uui-menu-item
                    label=${this.localize.term('openOrClosed_copyHoursTo')}
                    @click-label=${() => this._copyHolidayHours(index)}></uui-menu-item>
                <uui-menu-item
                    label=${this.localize.term('openOrClosed_clearHours')}
                    ?disabled=${!hasOwnHours}
                    @click-label=${() => this._clearHolidayHours(index)}></uui-menu-item>
            </umb-dropdown>
        `;
    }

    private _renderRow(holiday: Holiday, index: number, today: string) {
        const expired = isExpired(holiday, today);

        return html`
            <tr class="row ${expired ? 'expired' : ''}" @click=${() => this._editHoliday(index)}>
                <td>
                    <!--
                      A real button, not tabindex+role on the <tr>: role="button" on a row
                      destroys the table semantics screen readers rely on.
                    -->
                    <button
                        class="row-action"
                        type="button"
                        aria-label=${this.localize.term(
                            'openOrClosed_openHolidayAction',
                            holiday.name,
                        )}
                        @click=${(e: Event) => {
                            // The row also handles click; without this the modal opens twice.
                            e.stopPropagation();
                            this._editHoliday(index);
                        }}>
                        ${holiday.name}
                    </button>
                    ${expired
                        ? html` <em>${this.localize.term('openOrClosed_expiredSuffix')}</em>`
                        : ''}
                    ${this._previewOf(holiday, today)?.status === 'missing'
                        ? html`<div class="warning">${this.localize.term('openOrClosed_regionHolidayMissing')}</div>`
                        : ''}
                </td>
                <td>${this._datesText(holiday, today)}</td>
                <td>${this._repeatsText(holiday)}</td>
                <td><span class="pill">${this._hoursSummary(holiday)}</span></td>
                <!--
                  stopPropagation is not optional: the <tr> opens the holiday sidebar on click, so
                  without it opening this menu would open the holiday too.
                -->
                <td class="actions" @click=${(e: Event) => e.stopPropagation()}>
                    ${this._renderHolidayMenu(holiday, index)}
                </td>
            </tr>
        `;
    }

    render() {
        const schedule = this._schedule;
        const holidays = sortHolidays(schedule.holidays);
        const today = this._today();
        const hasExpired = holidays.some((holiday) => isExpired(holiday, today));

        return html`
            <ooc-time-zone-line .state=${this._zoneState}></ooc-time-zone-line>
            <div class="section">
                <div class="section-head">
                    <h4>${this.localize.term('openOrClosed_defaultHolidayHours')}</h4>
                </div>
                <ooc-timeline
                    .ranges=${schedule.defaultHours}
                    .preset=${this._presetHours}
                    .use24Hour=${this._use24Hour}
                    .showAppointmentOnly=${this._showAppointmentOnly}
                    .trackLabel=${this.localize.term('openOrClosed_defaultHolidayHours')}
                    @change=${(e: CustomEvent) => this._setDefaultHours(e.detail.ranges)}
                    @edit-range=${(e: CustomEvent) => this._editDefaultRange(e.detail.index)}>
                </ooc-timeline>
            </div>

            <ooc-public-holidays
                class="section"
                .region=${schedule.region}
                .defaultRegion=${this._defaultRegion}
                .overrides=${schedule.regionHolidays ?? []}
                .today=${today}
                .defaultHours=${schedule.defaultHours}
                .presetHours=${this._presetHours}
                .use24Hour=${this._use24Hour}
                .showAppointmentOnly=${this._showAppointmentOnly}
                .timeZone=${this._zoneState.zone}
                @region-change=${(e: CustomEvent<{ region: string }>) => {
                    e.stopPropagation();
                    this._setRegion(e.detail.region);
                }}
                @overrides-change=${(e: CustomEvent<{ overrides: RegionHolidayOverride[] }>) => {
                    e.stopPropagation();
                    this._setRegionHolidays(e.detail.overrides);
                }}></ooc-public-holidays>

            <div class="section">
                <div class="section-head">
                    <h4>${this.localize.term('openOrClosed_holidaysLabel')}</h4>
                    ${hasExpired
                        ? html`<uui-button
                              look="secondary"
                              label=${this.localize.term('openOrClosed_removeExpired')}
                              @click=${this._removeExpired}>
                              ${this.localize.term('openOrClosed_removeExpired')}
                          </uui-button>`
                        : ''}
                </div>

                ${holidays.length === 0
                    ? html`<div class="empty">
                          ${this.localize.term('openOrClosed_noHolidaysYet')}
                      </div>`
                    : html`<table>
                          <thead>
                              <tr>
                                  <th scope="col">${this.localize.term('general_name')}</th>
                                  <th scope="col">
                                      ${this.localize.term('openOrClosed_columnDates')}
                                  </th>
                                  <th scope="col">
                                      ${this.localize.term('openOrClosed_columnYearly')}
                                  </th>
                                  <th scope="col">
                                      ${this.localize.term('openOrClosed_columnHours')}
                                  </th>
                                  <th scope="col">
                                      <span class="sr-only"
                                          >${this.localize.term('general_actions')}</span
                                      >
                                  </th>
                              </tr>
                          </thead>
                          <tbody>
                              ${holidays.map((holiday, index) => this._renderRow(holiday, index, today))}
                          </tbody>
                      </table>`}

                <uui-button
                    look="placeholder"
                    label=${this.localize.term('openOrClosed_addHoliday')}
                    @click=${() => this._editHoliday(NEW_HOLIDAY)}>
                    + ${this.localize.term('openOrClosed_addHoliday')}
                </uui-button>
            </div>
        `;
    }
}

export default OocHolidaysElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-holidays': OocHolidaysElement;
    }
}
