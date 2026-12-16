import { css, customElement, html, nothing, property, state, type PropertyValues } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { umbOpenModal } from '@umbraco-cms/backoffice/modal';
import { formatRange, sanitizeRanges, type HoursRange } from '../timeline/time-range.js';
import {
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    type OocHolidayRegistryApi,
    type OocRegionHoliday,
} from '../holiday-registry/holiday-registry.js';
import '../holiday-registry/ooc-region-picker.element.js';
import { OOC_HOLIDAY_MODAL } from './holiday-modal.token.js';
import {
    addDays,
    compareDates,
    holidayForRegionRow,
    isRegionHolidayEnabled,
    overrideFor,
    overrideFromRegionHoliday,
    withOverride,
    type RegionHolidayOverride,
} from './holiday.js';

/** One row per holiday id: its next occurrence. */
function firstOccurrences(holidays: OocRegionHoliday[], today: string): OocRegionHoliday[] {
    const seen = new Set<string>();
    return [...holidays]
        .filter((holiday) => compareDates(holiday.end, today) >= 0)
        .sort((left, right) => compareDates(left.start, right.start))
        .filter((holiday) => !seen.has(holiday.id) && seen.add(holiday.id));
}

/** A date as the editor reads it, e.g. "Fri 25 Dec 2026". Formatted at UTC midnight, so it can't shift a day. */
export function formatIsoDate(element: UmbLitElement, iso: string): string {
    return element.localize.date(`${iso}T00:00:00Z`, {
        weekday: 'short',
        day: 'numeric',
        month: 'short',
        year: 'numeric',
        timeZone: 'UTC',
    });
}

/**
 * The Public holidays section of the Holidays editor: a region, and its holidays switched on or off
 * with their hours. Dispatches `region-change` and `overrides-change`; the property editor commits.
 */
@customElement('ooc-public-holidays')
export class OocPublicHolidaysElement extends UmbLitElement {
    /** The value's own region: absent means the Default region applies, `''` means none. */
    @property({ attribute: false })
    region?: string;

    @property({ attribute: false })
    defaultRegion?: string;

    @property({ attribute: false })
    overrides: RegionHolidayOverride[] = [];

    @property({ attribute: false })
    today = '';

    @property({ attribute: false })
    defaultHours: HoursRange[] = [];

    @property({ attribute: false })
    presetHours: HoursRange[] = [];

    @property({ attribute: false })
    use24Hour = true;

    @property({ attribute: false })
    showAppointmentOnly = false;

    @property({ attribute: false })
    timeZone?: string;

    @state()
    private _rows?: OocRegionHoliday[];

    @state()
    private _failed = false;

    @state()
    private _showOthers = false;

    @state()
    private _registry?: OocHolidayRegistryApi;

    /** Bumped on every load; a response for an older one is dropped. */
    #generation = 0;
    #loadedKey?: string;

    constructor() {
        super();
        this.consumeContext(OOC_HOLIDAY_REGISTRY_CONTEXT, (registry) => {
            this._registry = registry;
        });
    }

    private get _effectiveRegion(): string {
        return (this.region ?? this.defaultRegion ?? '').trim();
    }

    protected override willUpdate(changed: PropertyValues<this>) {
        super.willUpdate(changed);
        const region = this._effectiveRegion;
        const key = `${region}|${this.today}`;
        if (!this._registry || !this.today || key === this.#loadedKey) return;

        this.#loadedKey = key;
        const generation = ++this.#generation;
        this._rows = undefined;
        this._failed = false;
        if (!region) return;

        this._registry.regionHolidays(region, this.today, addDays(this.today, 365)).then(
            (holidays) => {
                if (generation !== this.#generation) return;
                this._rows = firstOccurrences(holidays, this.today);
            },
            () => {
                if (generation !== this.#generation) return;
                this._failed = true;
            },
        );
    }

    #emit(type: 'region-change' | 'overrides-change', detail: object) {
        this.dispatchEvent(new CustomEvent(type, { detail, bubbles: true }));
    }

    #onRegionChange(event: CustomEvent<{ value: string }>) {
        event.stopPropagation();
        this.#emit('region-change', { region: event.detail.value });
    }

    #setOverride(next: RegionHolidayOverride, type: string) {
        this.#emit('overrides-change', { overrides: withOverride(this.overrides, next, type) });
    }

    #onObserve(row: OocRegionHoliday, event: Event) {
        event.stopPropagation();
        const enabled = (event.target as HTMLInputElement).checked;
        const existing = overrideFor(this.overrides, row.id);
        this.#setOverride({ ...(existing ?? { id: row.id }), id: row.id, enabled }, row.type);
    }

    async #edit(row: OocRegionHoliday) {
        const existing = overrideFor(this.overrides, row.id);
        try {
            const result = await umbOpenModal(this, OOC_HOLIDAY_MODAL, {
                data: {
                    holiday: holidayForRegionRow(row, existing),
                    defaultHours: this.defaultHours,
                    presetHours: this.presetHours,
                    use24Hour: this.use24Hour,
                    showAppointmentOnly: this.showAppointmentOnly,
                    timeZone: this.timeZone,
                    region: { id: row.id, name: row.name, start: row.start, end: row.end, type: row.type },
                },
            });
            if (!result?.holiday) return;

            this.#setOverride(overrideFromRegionHoliday(existing, row.id, result.holiday, row.type), row.type);
        } catch {
            // Dismissed - nothing changed.
        }
    }

    #hoursSummary(override?: RegionHolidayOverride): string {
        const mode = override?.hoursMode ?? 'default';
        if (mode === 'closed') return this.localize.term('openOrClosed_hoursClosed');
        if (mode === 'default') return this.localize.term('openOrClosed_defaultHolidayHours');

        const ranges = sanitizeRanges(override?.hours);
        if (ranges.length === 0) return this.localize.term('openOrClosed_hoursClosed');
        const first = formatRange(ranges[0], this.use24Hour);
        return ranges.length > 1 ? `${first} +${ranges.length - 1}` : first;
    }

    #renderRow(row: OocRegionHoliday) {
        const override = overrideFor(this.overrides, row.id);
        const enabled = isRegionHolidayEnabled(row.type, override);
        const name = override?.name ?? row.name;

        return html`
            <tr class="region-row ${enabled ? '' : 'off'}">
                <td>
                    <span class="name"
                        >${name}${row.substitute
                            ? ` ${this.localize.term('openOrClosed_substituteSuffix')}`
                            : nothing}</span
                    >
                </td>
                <td>${formatIsoDate(this, row.start)}</td>
                <td>
                    <uui-checkbox
                        label=${this.localize.term('openOrClosed_observeAction', name)}
                        .checked=${enabled}
                        @change=${(event: Event) => this.#onObserve(row, event)}></uui-checkbox>
                </td>
                <td>
                    ${enabled
                        ? html`<span class="pill">${this.#hoursSummary(override)}</span>
                              <uui-button
                                  class="edit"
                                  compact
                                  label=${this.localize.term('openOrClosed_editRegionHolidayAction', name)}
                                  @click=${() => this.#edit(row)}>
                                  <span aria-hidden="true">✎</span>
                              </uui-button>`
                        : html`<span class="muted">${this.localize.term('openOrClosed_normalHours')}</span>`}
                </td>
            </tr>
        `;
    }

    #renderTable() {
        if (this._failed) return this.#renderUnavailable();
        if (!this._rows) return html`<uui-loader-bar></uui-loader-bar>`;

        // Public holidays always show, switched off or not; other observances only once switched on.
        const visible = (row: OocRegionHoliday) =>
            this._showOthers ||
            row.type === 'public' ||
            isRegionHolidayEnabled(row.type, overrideFor(this.overrides, row.id));
        const rows = this._rows.filter(visible);
        const hidden = this._rows.length - rows.length;

        return html`
            ${rows.length === 0
                ? html`<div class="empty">${this.localize.term('openOrClosed_noRegionHolidays')}</div>`
                : html`<table>
                      <thead>
                          <tr>
                              <th scope="col">${this.localize.term('openOrClosed_columnHoliday')}</th>
                              <th scope="col">${this.localize.term('openOrClosed_columnNext')}</th>
                              <th scope="col">${this.localize.term('openOrClosed_columnObserve')}</th>
                              <th scope="col">${this.localize.term('openOrClosed_columnHours')}</th>
                          </tr>
                      </thead>
                      <tbody>
                          ${rows.map((row) => this.#renderRow(row))}
                      </tbody>
                  </table>`}
            ${hidden > 0 || this._showOthers
                ? html`<uui-button
                      class="show-others"
                      look="secondary"
                      label=${this.localize.term(
                          this._showOthers ? 'openOrClosed_hideOtherObservances' : 'openOrClosed_showOtherObservances',
                      )}
                      @click=${() => (this._showOthers = !this._showOthers)}></uui-button>`
                : nothing}
        `;
    }

    /** No connection: what is saved, read-only. The editor's own holidays below still work. */
    #renderUnavailable() {
        const overrides = this.overrides.filter((override) => override.id);
        return html`
            <p class="error">${this.localize.term('openOrClosed_registryUnavailable')}</p>
            ${overrides.length
                ? html`<p>${this.localize.term('openOrClosed_savedOverrides')}</p>
                      <ul class="saved">
                          ${overrides.map((override) => {
                              const key =
                                  override.enabled === true
                                      ? 'openOrClosed_overrideObserved'
                                      : override.enabled === false
                                        ? 'openOrClosed_overrideNotObserved'
                                        : 'openOrClosed_overrideChanged';
                              return html`<li>${this.localize.term(key, override.id)}</li>`;
                          })}
                      </ul>`
                : nothing}
        `;
    }

    render() {
        const region = this._effectiveRegion;
        const fromDefault = this.region === undefined && !!this.defaultRegion?.trim();

        return html`
            <div class="section-head">
                <h4>${this.localize.term('openOrClosed_publicHolidays')}</h4>
            </div>
            ${this._failed
                ? html`<span class="stored">${region}</span>`
                : html`<ooc-region-picker
                      allow-none
                      .value=${region}
                      @region-change=${this.#onRegionChange}></ooc-region-picker>`}
            ${fromDefault ? html`<p class="hint">${this.localize.term('openOrClosed_regionFromDataType')}</p>` : nothing}
            ${region
                ? this.#renderTable()
                : html`<p class="hint">${this.localize.term('openOrClosed_pickRegionHint')}</p>`}
        `;
    }

    static styles = css`
        :host {
            display: block;
        }
        .section-head {
            margin-bottom: var(--uui-size-space-2);
        }
        h4 {
            margin: 0;
            font-size: var(--uui-type-small-size);
        }
        table {
            width: 100%;
            border-collapse: collapse;
            margin: var(--uui-size-space-2) 0;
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
        tr.off .name,
        .muted,
        .hint,
        .empty {
            color: var(--uui-color-text-alt);
        }
        .hint {
            font-size: var(--uui-type-small-size);
            margin: var(--uui-size-space-2) 0;
        }
        .pill {
            display: inline-block;
            padding: 0 var(--uui-size-space-2);
            border: 1px solid var(--uui-color-border);
            border-radius: 1em;
        }
        .error {
            color: var(--uui-color-danger);
        }
        .stored {
            font-family: var(--uui-font-monospace, monospace);
        }
    `;
}

export default OocPublicHolidaysElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-public-holidays': OocPublicHolidaysElement;
    }
}
