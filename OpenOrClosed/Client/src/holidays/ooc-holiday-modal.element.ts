import { css, customElement, html, state } from '@umbraco-cms/backoffice/external/lit';
import { UmbModalBaseElement, umbOpenModal } from '@umbraco-cms/backoffice/modal';
import { formatRange, sanitizeRanges, type HoursRange } from '../timeline/time-range.js';
import { OOC_RANGE_MODAL } from '../timeline/range-modal.token.js';
import '../timeline/ooc-timeline.element.js';
import { formatIsoDate, formatIsoRange } from './format-date.js';
import './ooc-holiday-preview.element.js';
import '../holiday-registry/ooc-region-picker.element.js';
import {
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    type OocHolidayPreviewRequest,
    type OocHolidayRegistryApi,
    type OocRegionHoliday,
} from '../holiday-registry/holiday-registry.js';
import {
    MAX_WIDENING_DAYS,
    addDays,
    compareDates,
    emptyHoliday,
    endFollowingStart,
    holidayConsistencyError,
    holidayKind,
    isValidDate,
    todayIso,
    validateHoliday,
    type Holiday,
    type HolidayError,
    type HolidayHoursMode,
    type HolidayKind,
    type RegionHolidayReference,
} from './holiday.js';
import {
    buildRule,
    MAX_EASTER_OFFSET,
    MAX_WEEKS,
    parseRule,
    WEEKDAYS,
    type RuleKind,
    type RuleModel,
    type RuleNth,
    type Weekday,
} from './rule.js';

const DATE_KINDS: Array<{ value: HolidayKind; key: string }> = [
    { value: 'fixed', key: 'openOrClosed_datesFixed' },
    { value: 'rule', key: 'openOrClosed_datesRule' },
    { value: 'regionHoliday', key: 'openOrClosed_datesRegionHoliday' },
];

const RULE_KINDS: Array<{ value: RuleKind; key: string }> = [
    { value: 'date', key: 'openOrClosed_ruleKindDate' },
    { value: 'easter', key: 'openOrClosed_ruleKindEaster' },
    { value: 'weekday', key: 'openOrClosed_ruleKindWeekday' },
    { value: 'everyWeeks', key: 'openOrClosed_ruleKindEveryWeeks' },
];

/** The rule controls' values; anything not chosen yet is undefined, and buildRule then gives null. */
interface RuleFields {
    month?: number;
    day?: number;
    offset?: number;
    nth?: RuleNth;
    weekday?: Weekday;
    inMonth?: number | 'every';
    weeks?: number;
    since?: string;
}

function fieldsFromModel(model: RuleModel): RuleFields {
    switch (model.kind) {
        case 'date':
            return { month: model.month, day: model.day };
        case 'easter':
            return { offset: model.offset };
        case 'weekday':
            return { nth: model.nth, weekday: model.weekday, inMonth: model.month };
        case 'everyWeeks':
            return { weeks: model.weeks, since: model.since };
    }
}

function modelFromFields(kind: RuleKind, fields: RuleFields): RuleModel {
    switch (kind) {
        case 'date':
            return { kind, month: fields.month!, day: fields.day! };
        case 'easter':
            return { kind, offset: fields.offset! };
        case 'weekday':
            return { kind, nth: fields.nth!, weekday: fields.weekday!, month: fields.inMonth! };
        case 'everyWeeks':
            return { kind, weeks: fields.weeks!, since: fields.since! };
    }
}

/** `''` is "not given yet"; anything else a number, possibly one buildRule rejects. */
const optionalNumber = (raw: string): number | undefined => (raw.trim() === '' ? undefined : Number(raw));
import type { OocHolidayModalData, OocHolidayModalValue } from './holiday-modal.token.js';

const MODES: Array<{ value: HolidayHoursMode; key: string }> = [
    { value: 'default', key: 'general_default' },
    { value: 'closed', key: 'openOrClosed_hoursClosed' },
    { value: 'custom', key: 'openOrClosed_hoursCustom' },
];

/**
 * Edits one holiday in a sidebar. Removal comes back as a null holiday, the same way the range
 * modal returns a shorter array, so the caller needs no separate "removed" flag.
 */
@customElement('ooc-holiday-modal')
export class OocHolidayModalElement extends UmbModalBaseElement<
    OocHolidayModalData,
    OocHolidayModalValue
> {
    @state() private _name = '';
    @state() private _start = '';
    @state() private _end = '';
    @state() private _repeatYearly = false;
    @state() private _hoursMode: HolidayHoursMode = 'default';
    @state() private _hours: HoursRange[] = [];
    @state() private _datesKind: HolidayKind = 'fixed';
    @state() private _ruleKind: RuleKind | '' = '';
    @state() private _rule: RuleFields = {};
    /** A stored rule the controls can't show; kept until the editor picks a kind. */
    @state() private _customRule?: string;
    @state() private _regionHoliday?: RegionHolidayReference;
    /** The region chosen in *A public holiday*, before one of its holidays is. */
    @state() private _pickRegion = '';
    /** That region's holidays, one per id; undefined while loading. */
    @state() private _regionOptions?: OocRegionHoliday[];
    @state() private _regionFailed = false;
    @state() private _daysBefore = 0;
    @state() private _daysAfter = 0;
    @state() private _error: HolidayError | null = null;

    /** The modal manager sets `data` asynchronously, so seed the fields the first time it arrives. */
    #seeded = false;

    #registry?: OocHolidayRegistryApi;
    /** The name last filled in from a chosen holiday, so a name the editor typed is never replaced. */
    #autoName?: string;
    /** Bumped per list load; a response for an older region is dropped. */
    #generation = 0;

    constructor() {
        super();
        this.consumeContext(OOC_HOLIDAY_REGISTRY_CONTEXT, (registry) => {
            this.#registry = registry;
            this.#loadRegionHolidays();
        });
    }

    /** The region's holidays from today to five years ahead, all types, one entry per id. */
    #loadRegionHolidays() {
        const region = this._pickRegion;
        const generation = ++this.#generation;
        this._regionOptions = undefined;
        this._regionFailed = false;
        if (!region || !this.#registry) return;

        const today = this._today;
        // Five years ahead, less a day: the 1st of the same month five years on, plus (day - 2) days.
        // Counting from the 1st keeps 29 February valid in any target year.
        const to = addDays(`${Number(today.slice(0, 4)) + 5}${today.slice(4, 7)}-01`, Number(today.slice(8)) - 2);
        this.#registry.regionHolidays(region, today, to).then(
            (holidays) => {
                if (generation !== this.#generation) return;
                const seen = new Set<string>();
                this._regionOptions = [...holidays]
                    .sort((left, right) => compareDates(left.start, right.start))
                    .filter((holiday) => !seen.has(holiday.id) && seen.add(holiday.id));
                // A saved reference whose name is still its holiday's own name was filled in, not typed.
                const chosen = this._regionOptions.find((holiday) => holiday.id === this._regionHoliday?.id);
                if (chosen && chosen.name === this._name) this.#autoName = chosen.name;
            },
            () => {
                if (generation !== this.#generation) return;
                this._regionFailed = true;
            },
        );
    }

    private _setPickRegion(region: string) {
        if (region.toUpperCase() === this._pickRegion.toUpperCase()) return;
        this._pickRegion = region;
        // The chosen id belonged to the old region.
        this._regionHoliday = undefined;
        this.#loadRegionHolidays();
    }

    private _setRegionHolidayId(id: string) {
        if (!id || !this._pickRegion) return;
        this._regionHoliday = { region: this._pickRegion.toUpperCase(), id };

        const holiday = this._regionOptions?.find((option) => option.id === id);
        if (holiday && (this._name.trim() === '' || this._name === this.#autoName)) {
            this._name = holiday.name;
            this.#autoName = holiday.name;
        }
    }

    willUpdate(changed: Map<string, unknown>) {
        super.willUpdate(changed);

        if (this.#seeded || !this.data) return;

        const holiday = this.data.holiday ?? emptyHoliday(todayIso(this.data.timeZone));

        this._name = holiday.name;
        this._start = holiday.start;
        this._end = holiday.end;
        this._repeatYearly = holiday.repeatYearly;
        this._hoursMode = holiday.hoursMode;
        this._hours = sanitizeRanges(holiday.hours);
        this._daysBefore = holiday.daysBefore ?? 0;
        this._daysAfter = holiday.daysAfter ?? 0;
        this._datesKind = this.data.region ? 'fixed' : holidayKind(holiday);
        this._regionHoliday = holiday.regionHoliday ? { ...holiday.regionHoliday } : undefined;
        this._pickRegion = holiday.regionHoliday?.region ?? '';
        if (holiday.rule && !holiday.regionHoliday) {
            const model = parseRule(holiday.rule);
            if (model) {
                this._ruleKind = model.kind;
                this._rule = fieldsFromModel(model);
            } else {
                this._customRule = holiday.rule;
            }
        }
        this.#seeded = true;
        if (this._pickRegion) this.#loadRegionHolidays();
    }

    /** One of the chosen region's holidays: name and dates are the registry's, read-only. */
    private get _regionMode(): boolean {
        return !!this.data?.region;
    }

    private get _today(): string {
        return todayIso(this.data?.timeZone);
    }

    /** The rule the controls describe, the stored custom rule while no kind is chosen, or null. */
    private get _builtRule(): string | null {
        if (!this._ruleKind) return this._customRule ?? null;
        return buildRule(modelFromFields(this._ruleKind, this._rule));
    }

    private get _current(): Holiday {
        const holiday: Holiday = {
            name: this._name,
            start: this._start,
            end: this._end,
            repeatYearly: this._repeatYearly,
            hoursMode: this._hoursMode,
            hours: this._hours,
        };

        const reference = this._datesKind === 'regionHoliday' ? this._regionHoliday : undefined;
        const rule = this._datesKind === 'rule' ? this._builtRule : null;
        if (reference || rule) {
            // The server ignores these dates now but still reads them, so they must stay valid.
            const fallback = isValidDate(this._start) ? this._start : isValidDate(this._end) ? this._end : this._today;
            holiday.start = isValidDate(this._start) ? this._start : fallback;
            holiday.end = isValidDate(this._end) ? this._end : fallback;
            holiday.repeatYearly = false;
            if (reference) holiday.regionHoliday = { ...reference };
            else holiday.rule = rule!;
        }

        if (this._daysBefore > 0) holiday.daysBefore = this._daysBefore;
        if (this._daysAfter > 0) holiday.daysAfter = this._daysAfter;
        return holiday;
    }

    private get _previewRequest(): OocHolidayPreviewRequest | null {
        const common = { daysBefore: this._daysBefore, daysAfter: this._daysAfter, years: 3, from: this._today };
        if (this._datesKind === 'rule') {
            const rule = this._builtRule;
            return rule ? { rule, ...common } : null;
        }
        if (this._datesKind === 'regionHoliday' && this._regionHoliday) {
            return { regionHoliday: { ...this._regionHoliday }, ...common };
        }
        return null;
    }

    private _setRuleKind(kind: RuleKind | '') {
        this._ruleKind = kind;
        this._customRule = undefined;
        if (kind === 'easter') this._rule = { ...this._rule, offset: this._rule.offset ?? 0 };
        if (kind === 'weekday') this._rule = { ...this._rule, nth: this._rule.nth ?? 1 };
        if (kind === 'everyWeeks') {
            this._rule = { ...this._rule, weeks: this._rule.weeks ?? 2, since: this._rule.since ?? this._today };
        }
    }

    private _setRule(change: Partial<RuleFields>) {
        const next = { ...this._rule, ...change };
        // A 5th weekday exists only for "every month"; a single month offers 1st-4th and last.
        if (next.inMonth !== 'every' && next.nth === 5) next.nth = undefined;
        this._rule = next;
    }

    /** A whole number of days, 0-366; anything unusable is 0. */
    private _days(raw: string): number {
        const value = Math.trunc(Number(raw));
        return Number.isFinite(value) ? Math.min(MAX_WIDENING_DAYS, Math.max(0, value)) : 0;
    }

    private _setStart(value: string) {
        this._start = value;
        this._end = endFollowingStart(value, this._end);
    }

    private async _editRange(index: number) {
        try {
            const result = await umbOpenModal(this, OOC_RANGE_MODAL, {
                data: {
                    ranges: this._hours,
                    index,
                    showAppointmentOnly: this.data?.showAppointmentOnly ?? false,
                },
            });

            this._hours = result.ranges;
        } catch {
            // Dismissed - leave the hours as they were.
        }
    }

    /**
     * Shown as the editor types. Falls back to the Save-time error so a required-field message
     * raised by Save is not wiped out by the next keystroke.
     */
    private get _visibleError(): HolidayError | null {
        return holidayConsistencyError(this._current) ?? this._error;
    }

    /** Turns a validation code into a sentence. The pure module cannot localise; this can. */
    private _errorText(error: HolidayError | null): string | null {
        return error
            ? this.localize.term(
                  `openOrClosed_error${error.charAt(0).toUpperCase()}${error.slice(1)}`,
              )
            : null;
    }

    private _save() {
        this._error =
            this._name.trim().length === 0
                ? 'nameRequired'
                : this._datesKind === 'rule' && !this._builtRule
                  ? 'ruleIncomplete'
                  : this._datesKind === 'regionHoliday' && !this._regionHoliday
                    ? 'regionHolidayRequired'
                    : validateHoliday(this._current);
        if (this._error) return;

        this.updateValue({ holiday: this._current });
        this._submitModal();
    }

    private _remove() {
        this.updateValue({ holiday: null });
        this._submitModal();
    }

    static styles = css`
        .field {
            margin-bottom: var(--uui-size-space-4);
        }
        .label {
            font-size: var(--uui-type-small-size);
            margin-bottom: var(--uui-size-space-1);
        }
        .dates {
            display: grid;
            grid-template-columns: 1fr 1fr;
            gap: var(--uui-size-space-3);
        }
        .triple {
            display: grid;
            grid-template-columns: 1fr 1fr 1fr;
            gap: var(--uui-size-space-3);
        }
        uui-select {
            width: 100%;
        }
        .hint {
            color: var(--uui-color-text-alt);
            font-size: var(--uui-type-small-size);
        }
        .error {
            color: var(--uui-color-danger);
            font-size: var(--uui-type-small-size);
        }
        .warning {
            color: var(--uui-color-warning-emphasis, var(--uui-color-warning));
            font-size: var(--uui-type-small-size);
        }
    `;

    private _renderHoursMode() {
        return html`
            <div class="field">
                <div class="label">${this.localize.term('openOrClosed_fieldHours')}</div>
                <uui-button-group>
                    ${MODES.map(
                        (mode) => html`
                            <uui-button
                                look=${this._hoursMode === mode.value ? 'primary' : 'secondary'}
                                label=${this.localize.term(mode.key)}
                                @click=${() => (this._hoursMode = mode.value)}>
                                ${this.localize.term(mode.key)}
                            </uui-button>
                        `,
                    )}
                </uui-button-group>
            </div>
        `;
    }

    private _renderDays() {
        return html`
            <div class="field dates">
                <div>
                    <div class="label">${this.localize.term('openOrClosed_daysBefore')}</div>
                    <uui-input
                        class="days-before"
                        type="number"
                        min="0"
                        max=${MAX_WIDENING_DAYS}
                        .value=${String(this._daysBefore)}
                        label=${this.localize.term('openOrClosed_daysBefore')}
                        @input=${(e: Event) => (this._daysBefore = this._days((e.target as HTMLInputElement).value))}>
                    </uui-input>
                </div>
                <div>
                    <div class="label">${this.localize.term('openOrClosed_daysAfter')}</div>
                    <uui-input
                        class="days-after"
                        type="number"
                        min="0"
                        max=${MAX_WIDENING_DAYS}
                        .value=${String(this._daysAfter)}
                        label=${this.localize.term('openOrClosed_daysAfter')}
                        @input=${(e: Event) => (this._daysAfter = this._days((e.target as HTMLInputElement).value))}>
                    </uui-input>
                </div>
            </div>
        `;
    }

    /** Region mode: what the registry says, as text. */
    private _renderRegionHoliday() {
        const region = this.data!.region!;
        return html`
            <div class="field">
                <div class="label">${this.localize.term('general_name')}</div>
                <div class="region-name">${region.name}</div>
            </div>
            <div class="field">
                <div class="label">${this.localize.term('openOrClosed_fieldDates')}</div>
                <div class="region-dates">${formatIsoRange(this, region.start, region.end)}</div>
                <div class="hint">${this.localize.term('openOrClosed_regionModeHint')}</div>
            </div>
            ${this._renderDays()}
        `;
    }

    private _renderDefaultHint() {
        const ranges = sanitizeRanges(this.data?.defaultHours);
        const use24Hour = this.data?.use24Hour ?? true;

        return html`<div class="field hint">
            ${ranges.length === 0
                ? this.localize.term('openOrClosed_defaultHoursEmptyHint')
                : this.localize.term(
                      'openOrClosed_defaultHoursHint',
                      ranges.map((range) => formatRange(range, use24Hour)).join(', '),
                  )}
        </div>`;
    }

    private _renderOwnFields() {
        return html`
                    <div class="field">
                        <div class="label">${this.localize.term('general_name')}</div>
                        <uui-input
                            .value=${this._name}
                            label=${this.localize.term('general_name')}
                            @input=${(e: Event) => (this._name = (e.target as HTMLInputElement).value)}>
                        </uui-input>
                    </div>

                    <div class="field">
                        <div class="label">${this.localize.term('openOrClosed_fieldDates')}</div>
                        <uui-button-group class="dates-kind">
                            ${DATE_KINDS.map(
                                (kind) => html`<uui-button
                                    look=${this._datesKind === kind.value ? 'primary' : 'secondary'}
                                    label=${this.localize.term(kind.key)}
                                    @click=${() => (this._datesKind = kind.value)}>
                                    ${this.localize.term(kind.key)}
                                </uui-button>`,
                            )}
                        </uui-button-group>
                    </div>

                    ${this._datesKind === 'fixed' ? this._renderFixedDates() : ''}
                    ${this._datesKind === 'rule' ? this._renderRule() : ''}
                    ${this._datesKind === 'regionHoliday' ? this._renderPublicHoliday() : ''}
                    ${this._renderDays()}
                    ${this._datesKind === 'fixed'
                        ? ''
                        : html`<ooc-holiday-preview class="field" .request=${this._previewRequest}></ooc-holiday-preview>`}
        `;
    }

    private _renderFixedDates() {
        return html`
                    <div class="field dates">
                        <div>
                            <div class="label">${this.localize.term('openOrClosed_startsOn')}</div>
                            <!--
                              Deliberately unconstrained. A max of _end would stop the start ever
                              moving past the end, which is exactly the gesture _setStart exists to
                              handle - the end follows instead.
                            -->
                            <uui-input
                                type="date"
                                .value=${this._start}
                                label=${this.localize.term('openOrClosed_startsOn')}
                                @change=${(e: Event) =>
                                    this._setStart((e.target as HTMLInputElement).value)}>
                            </uui-input>
                        </div>
                        <div>
                            <div class="label">${this.localize.term('openOrClosed_endsOn')}</div>
                            <uui-input
                                type="date"
                                .value=${this._end}
                                .min=${this._start}
                                label=${this.localize.term('openOrClosed_endsOn')}
                                @change=${(e: Event) =>
                                    (this._end = (e.target as HTMLInputElement).value)}>
                            </uui-input>
                        </div>
                    </div>

                    <div class="field">
                        <uui-toggle
                            .checked=${this._repeatYearly}
                            label=${this.localize.term('openOrClosed_repeatYearly')}
                            @change=${() => (this._repeatYearly = !this._repeatYearly)}>
                            ${this.localize.term('openOrClosed_repeatYearly')}
                        </uui-toggle>
                        <div class="hint">
                            ${this.localize.term('openOrClosed_repeatYearlyHint')}
                        </div>
                    </div>

        `;
    }

    /** *A public holiday*: a region, then one of its holidays. */
    private _renderPublicHoliday() {
        const chosen = this._regionHoliday?.id ?? '';
        const options = (this._regionOptions ?? []).map((holiday) => ({
            value: holiday.id,
            name: `${holiday.name} (${formatIsoDate(this, holiday.start)})`,
        }));
        // A stored id the region no longer lists stays selectable, so saving doesn't lose it.
        const missing = !!chosen && !!this._regionOptions && !options.some((option) => option.value === chosen);
        if (chosen && !options.some((option) => option.value === chosen)) options.push({ value: chosen, name: chosen });

        return html`
            <div class="field">
                <ooc-region-picker
                    .value=${this._pickRegion}
                    @region-change=${(e: CustomEvent<{ value: string }>) => {
                        e.stopPropagation();
                        this._setPickRegion(e.detail.value);
                    }}></ooc-region-picker>
            </div>
            ${this._pickRegion
                ? html`<div class="field">
                      ${this._select(
                          'region-holiday',
                          'openOrClosed_regionHolidayPick',
                          chosen,
                          options,
                          (value) => this._setRegionHolidayId(value),
                      )}
                      ${this._regionFailed
                          ? html`<div class="error">${this.localize.term('openOrClosed_registryUnavailable')}</div>`
                          : ''}
                      ${missing
                          ? html`<div class="warning">${this.localize.term('openOrClosed_regionHolidayMissing')}</div>`
                          : ''}
                  </div>`
                : ''}
        `;
    }

    private _monthName(month: number): string {
        return this.localize.date(`2026-${String(month).padStart(2, '0')}-01T00:00:00Z`, {
            month: 'long',
            timeZone: 'UTC',
        });
    }

    /** 5 January 2026 is a Monday. */
    private _weekdayName(weekday: Weekday): string {
        const day = 5 + WEEKDAYS.indexOf(weekday);
        return this.localize.date(`2026-01-${String(day).padStart(2, '0')}T00:00:00Z`, {
            weekday: 'long',
            timeZone: 'UTC',
        });
    }

    private _select(
        className: string,
        labelKey: string,
        value: string,
        options: Array<{ value: string; name: string }>,
        onChange: (value: string) => void,
    ) {
        return html`<div>
            <div class="label">${this.localize.term(labelKey)}</div>
            <uui-select
                class=${className}
                label=${this.localize.term(labelKey)}
                placeholder=" "
                .value=${value}
                .options=${options.map((option) => ({ ...option, selected: option.value === value }))}
                @change=${(e: Event) => onChange((e.target as HTMLSelectElement).value)}></uui-select>
        </div>`;
    }

    private _numberInput(
        className: string,
        labelKey: string,
        value: number | undefined,
        min: number,
        max: number,
        onInput: (value: number | undefined) => void,
    ) {
        return html`<div>
            <div class="label">${this.localize.term(labelKey)}</div>
            <uui-input
                class=${className}
                type="number"
                min=${min}
                max=${max}
                .value=${value === undefined || Number.isNaN(value) ? '' : String(value)}
                label=${this.localize.term(labelKey)}
                @input=${(e: Event) => onInput(optionalNumber((e.target as HTMLInputElement).value))}></uui-input>
        </div>`;
    }

    private _renderRuleControls() {
        const months = Array.from({ length: 12 }, (_, index) => ({
            value: String(index + 1),
            name: this._monthName(index + 1),
        }));
        const rule = this._rule;

        switch (this._ruleKind) {
            case 'date':
                return html`<div class="field dates">
                    ${this._select('rule-month', 'openOrClosed_ruleMonth', rule.month ? String(rule.month) : '', months, (v) =>
                        this._setRule({ month: optionalNumber(v) }),
                    )}
                    ${this._numberInput('rule-day', 'openOrClosed_ruleDay', rule.day, 1, 31, (day) => this._setRule({ day }))}
                </div>`;

            case 'easter':
                return html`<div class="field">
                    ${this._numberInput(
                        'rule-offset',
                        'openOrClosed_ruleEasterOffset',
                        rule.offset,
                        -MAX_EASTER_OFFSET,
                        MAX_EASTER_OFFSET,
                        (offset) => this._setRule({ offset }),
                    )}
                    <div class="hint">${this.localize.term('openOrClosed_ruleEasterOffsetHint')}</div>
                </div>`;

            case 'weekday': {
                const every = rule.inMonth === 'every';
                const nths = [
                    ...[1, 2, 3, 4, ...(every ? [5] : [])].map((n) => ({
                        value: String(n),
                        name: this.localize.term(`openOrClosed_ruleOrdinal${n}`),
                    })),
                    { value: 'last', name: this.localize.term('openOrClosed_ruleLast') },
                ];
                const weekdays = WEEKDAYS.map((weekday) => ({ value: weekday, name: this._weekdayName(weekday) }));
                const inOptions = [...months, { value: 'every', name: this.localize.term('openOrClosed_ruleEveryMonth') }];
                return html`<div class="field triple">
                    ${this._select('rule-nth', 'openOrClosed_ruleWhich', rule.nth ? String(rule.nth) : '', nths, (v) =>
                        this._setRule({ nth: v === 'last' ? 'last' : (optionalNumber(v) as RuleNth | undefined) }),
                    )}
                    ${this._select('rule-weekday', 'openOrClosed_ruleWeekday', rule.weekday ?? '', weekdays, (v) =>
                        this._setRule({ weekday: (v || undefined) as Weekday | undefined }),
                    )}
                    ${this._select(
                        'rule-in',
                        'openOrClosed_ruleIn',
                        rule.inMonth === undefined ? '' : String(rule.inMonth),
                        inOptions,
                        (v) => this._setRule({ inMonth: v === 'every' ? 'every' : optionalNumber(v) }),
                    )}
                </div>`;
            }

            case 'everyWeeks':
                return html`<div class="field dates">
                    ${this._numberInput('rule-weeks', 'openOrClosed_ruleWeeks', rule.weeks, 1, MAX_WEEKS, (weeks) =>
                        this._setRule({ weeks }),
                    )}
                    <div>
                        <div class="label">${this.localize.term('openOrClosed_ruleSince')}</div>
                        <uui-input
                            class="rule-since"
                            type="date"
                            .value=${rule.since ?? ''}
                            label=${this.localize.term('openOrClosed_ruleSince')}
                            @change=${(e: Event) => this._setRule({ since: (e.target as HTMLInputElement).value })}></uui-input>
                    </div>
                </div>`;

            default:
                return '';
        }
    }

    private _renderRule() {
        const kinds = RULE_KINDS.map((kind) => ({ value: kind.value, name: this.localize.term(kind.key) }));
        return html`
            <div class="field">
                ${this._select('rule-kind', 'openOrClosed_ruleKind', this._ruleKind, kinds, (v) =>
                    this._setRuleKind(v as RuleKind | ''),
                )}
                ${this._customRule && !this._ruleKind
                    ? html`<div class="hint custom-rule">${this.localize.term('openOrClosed_ruleCustom', this._customRule)}</div>`
                    : ''}
            </div>
            ${this._renderRuleControls()}
        `;
    }

    render() {
        return html`
            <umb-body-layout headline=${this._name || this.localize.term('openOrClosed_holiday')}>
                <uui-box>
                    ${this._regionMode ? this._renderRegionHoliday() : this._renderOwnFields()}

                    ${this._renderHoursMode()}
                    ${this._hoursMode === 'default' ? this._renderDefaultHint() : ''}
                    ${this._hoursMode === 'custom'
                        ? html`<div class="field">
                              <ooc-timeline
                                  .ranges=${this._hours}
                                  .preset=${this.data?.presetHours ?? []}
                                  .use24Hour=${this.data?.use24Hour ?? true}
                                  .showAppointmentOnly=${this.data?.showAppointmentOnly ?? false}
                                  .trackLabel=${this._name ||
                                  this.localize.term('openOrClosed_holiday')}
                                  @change=${(e: CustomEvent) => (this._hours = e.detail.ranges)}
                                  @edit-range=${(e: CustomEvent) => this._editRange(e.detail.index)}>
                              </ooc-timeline>
                          </div>`
                        : ''}
                    ${this._visibleError
                        ? html`<div class="error">${this._errorText(this._visibleError)}</div>`
                        : ''}
                </uui-box>

                ${this._regionMode
                    ? ''
                    : html`<uui-button
                          slot="actions"
                          look="secondary"
                          color="danger"
                          label=${this.localize.term('general_remove')}
                          @click=${this._remove}>
                          ${this.localize.term('general_remove')}
                      </uui-button>`}
                <uui-button
                    slot="actions"
                    look="secondary"
                    label=${this.localize.term('general_cancel')}
                    @click=${() => this._rejectModal()}>
                    ${this.localize.term('general_cancel')}
                </uui-button>
                <uui-button
                    slot="actions"
                    look="primary"
                    color="positive"
                    label=${this.localize.term('buttons_save')}
                    @click=${this._save}>
                    ${this.localize.term('buttons_save')}
                </uui-button>
            </umb-body-layout>
        `;
    }
}

export default OocHolidayModalElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-holiday-modal': OocHolidayModalElement;
    }
}
