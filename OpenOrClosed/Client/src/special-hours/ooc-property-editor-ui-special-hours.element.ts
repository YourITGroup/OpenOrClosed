import { html, css, customElement } from '@umbraco-cms/backoffice/external/lit';
import { BusinessHoursBaseElement, type BaseDayInterface, type BaseHoursConfig } from '../shared/business-hours-base.element.js';
import { umbBindToValidation } from '@umbraco-cms/backoffice/validation';
import { normalizeComments } from '../shared/normalize-comments.js';
import { todayIn } from '../shared/time-zone.js';
import type { OocTimeZoneState } from '../time-zone/time-zone-source.controller.js';
import { sortByDate } from './sort-days.js';
import type { UmbPropertyEditorUiElement } from '@umbraco-cms/backoffice/property-editor';

export interface SpecialDay extends BaseDayInterface {
    date: string | null;
}

interface SpecialHoursConfig extends BaseHoursConfig {
    defaultToClosed?: boolean;
    removeOldDates?: boolean;
    dateFormat?: string;
}

@customElement('ooc-property-editor-ui-special-hours')
export class OocPropertyEditorUiSpecialHoursElement extends BusinessHoursBaseElement<SpecialDay, SpecialHoursConfig> implements UmbPropertyEditorUiElement {

    protected _defaultConfig: SpecialHoursConfig = {
        excludeTimes: false,
        defaultToClosed: false,
        defaultOpen: "09:00",
        defaultClose: "17:00",
        showAppointmentOnly: false,
        removeOldDates: true,
        dateFormat: "YYYY-MM-DD",
        timeFormat: "HH:mm:ss",
        time_24hr: true,
        labelOpen: 'Open',
        labelClosed: 'Closed',
        hoursOptional: false,
        closedHoursOptional: false,
        hideCommentField: false,
        reversed: false
    };

    protected _mergeConfig() {
        super._mergeConfig();
        
        // Add special hours specific boolean props
        const specialBooleanProps = ['defaultToClosed', 'removeOldDates'];
        specialBooleanProps.forEach(prop => {
            if (typeof this._config[prop] === 'string') {
                this._config[prop] = this._config[prop] === '1' || this._config[prop] === 'true';
            }
        });
    }

    /**
     * Set while past dates are due to be removed but the zone is still being read from the
     * `timeZoneProperty`. Removing under the data type fallback's today, and then under the
     * property's, could drop an entry the real today keeps (Review Focus 5). The removal itself is
     * idempotent and may run again on a later re-initialise; this only stops it acting on a zone
     * that is about to be replaced.
     */
    private _removalPending = false;

    protected _updateValue() {
        // Once the editor has edited, its value is what the workspace holds: pruning it when the
        // zone settles afterwards would remove dates without the editor ever seeing it happen.
        this._removalPending = false;
        super._updateValue();
    }

    protected _initializeValue() {
        if (!this.value || !Array.isArray(this.value)) {
            this.value = [];
        }

        this._removalPending = false;
        if (this._config.removeOldDates) {
            const zone = this._zoneSource.state;
            if (zone.settled) this._removeOldDates(todayIn(zone.zone));
            else this._removalPending = true;
        }
        
        this.value = sortByDate(normalizeComments(this.value));
        this._days = [...this.value];
        this.requestUpdate();
    }

    protected _onZoneState(state: OocTimeZoneState) {
        if (!this._removalPending || !state.settled) return;
        this._removalPending = false;

        // Part of loading, like the removal in `_initializeValue`, so no change event: the value
        // the workspace holds is only replaced once the editor makes a real edit.
        this._removeOldDates(todayIn(state.zone));
        this._days = [...this.value];
    }

    /**
     * `today` is `YYYY-MM-DD` in the effective zone. Dates are compared as plain calendar dates:
     * `new Date('2026-08-19')` is parsed as UTC midnight, so comparing it against a local Date
     * drops today's entry in negative UTC offsets.
     */
    private _removeOldDates(today: string) {
        this.value = this.value.filter(day => {
            if (!day.date) return true;
            return this._dateKey(day.date) >= today;
        });
    }

    /** `YYYY-MM-DD` from the stored value, ignoring any time or timezone that came with it. */
    private _dateKey(date: string): string {
        const match = date.match(/^(\d{4})-(\d{2})-(\d{2})/);
        if (match) return match[0];

        const parsed = new Date(date);
        if (isNaN(parsed.getTime())) return '';
        return this._toDateKey(parsed.getFullYear(), parsed.getMonth() + 1, parsed.getDate());
    }

    private _toDateKey(year: number, month: number, day: number): string {
        return `${year}-${month.toString().padStart(2, '0')}-${day.toString().padStart(2, '0')}`;
    }

    private _createSpecialDay(): SpecialDay {
        const isOpen = !this._config.defaultToClosed;
        return {
            date: null,
            isOpen: isOpen,
            openComment: '',
            closedComment: '',
            hoursOfBusiness: isOpen ? [this._createHours()] : []
        };
    }

    private _addSpecialDay() {
        const newDay = this._createSpecialDay();
        this._days = [...this._days, newDay];
        this._updateValue();
    }

    private _removeSpecialDay(index: number) {
        this._days = this._days.filter((_, i) => i !== index);
        this._updateValue();
    }

    private _updateDate(dayIndex: number, value: string) {
        const day = { ...this._days[dayIndex] };
        day.date = value;
        this._days = [...this._days];
        this._days[dayIndex] = day;
        this._updateValue();
    }

    /**
     * Re-sorts once the date is committed (not while it is still being typed, which would make the
     * row jump away from under the editor's cursor).
     */
    private _commitDate() {
        const sorted = sortByDate(this._days);
        if (sorted.every((day, index) => day === this._days[index])) return;

        this._days = sorted;
        this._updateValue();
    }

    protected _validateDay(day: SpecialDay, dayIndex: number): string[] {
        const errors = super._validateDay(day, dayIndex);
        
        // Special Hours specific validation: date is always required
        if (!day.date) {
            errors.push('Date is required for special hours');
        }
        
        return errors;
    }

    static styles = css`
        :host {
            display: block;
        }

        .special-day {
            border: 1px solid var(--uui-color-border);
            border-radius: var(--uui-border-radius);
            padding: var(--uui-size-space-4);
            margin-bottom: var(--uui-size-space-4);
        }

        .day-header {
            display: flex;
            align-items: center;
            gap: var(--uui-size-space-3);
            margin-bottom: var(--uui-size-space-3);
        }

        .hours-section {
            margin-left: var(--uui-size-space-6);
        }

        .hours-row {
            display: flex;
            align-items: center;
            gap: var(--uui-size-space-3);
            margin-bottom: var(--uui-size-space-3);
        }

        .time-range {
            display: flex;
            align-items: center;
            gap: var(--uui-size-space-2);
        }

        .hours-open {
            color: var(--uui-color-positive);
        }

        .hours-closed {
            color: var(--uui-color-danger);
        }

        .comment-field {
            width: 100%;
            margin-top: var(--uui-size-space-2);
        }

        .add-button {
            margin-top: var(--uui-size-space-4);
        }

        .day-errors {
            margin-bottom: var(--uui-size-space-2);
        }

        .day-error {
            color: var(--uui-color-danger);
            font-size: var(--uui-type-small-size);
        }
    `;

    render() {
        return html`
            ${this._renderTimeZoneLine()}
            <div>
                ${this._days.map((day, dayIndex) => html`
                    <div class="special-day">
                        <div class="day-header" id="day_${dayIndex}">
                            <div class="day-date">
                                    <uui-input
                                        type="date"
                                        .value=${day.date || ''}
                                        @input=${(e: Event) => this._updateDate(dayIndex, (e.target as HTMLInputElement).value)}
                                        @change=${() => this._commitDate()}
                                        placeholder="Select date"
                                        label="Select date"
                                        required
                                        ${umbBindToValidation(this, `date_${dayIndex}`)}>
                                    </uui-input>
                            </div>
                            
                            <uui-toggle
                                .checked=${this._isToggleChecked(day)}
                                @change=${() => this._toggleDayOpen(dayIndex)}
                                label="Toggle open/closed status">
                            </uui-toggle>
                            
                            <span class=${this._getDisplayClass(day)}>
                                ${this._getDisplayLabel(day)}
                            </span>
                            
                            <uui-button
                                look="secondary"
                                color="danger"
                                @click=${() => this._removeSpecialDay(dayIndex)}
                                label="Remove special date">
                                <uui-icon name="delete"></uui-icon>
                            </uui-button>
                            <uui-form-validation-message for="day_${dayIndex}">
                            </uui-form-validation-message>
                        </div>

                        ${this._renderDayErrors(day, dayIndex)}
                        ${this._renderClosedCommentField(day, dayIndex)}
                        ${this._renderHoursSection(day, dayIndex)}
                    </div>
                `)}
                
                <uui-button
                    look="secondary"
                    class="add-button"
                    @click=${this._addSpecialDay}
                    label="Add special date">
                    <uui-icon name="add"></uui-icon>
                    Add Special Date
                </uui-button>
            </div>
        `;
    }
}

export default OocPropertyEditorUiSpecialHoursElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-property-editor-ui-special-hours': OocPropertyEditorUiSpecialHoursElement;
    }
}