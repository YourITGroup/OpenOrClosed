import { html, css, customElement, property, state, repeat } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UmbChangeEvent } from '@umbraco-cms/backoffice/event';
import { getClientTimeZone, getTimeZoneList } from '@umbraco-cms/backoffice/utils';
import type { UUIComboboxElement } from '@umbraco-cms/backoffice/external/uui';
import type { UmbPropertyEditorConfigCollection, UmbPropertyEditorUiElement } from '@umbraco-cms/backoffice/property-editor';
import { offsetLabel } from '../shared/time-zone.js';

/** What `Umb.PropertyEditorUi.TimeZonePicker` stores. */
interface TimeZonesSetting {
    mode?: 'all' | 'local' | 'custom';
    timeZones?: string[];
}

interface ZoneOption {
    value: string;
    label: string;
}

/** "UTC+10:00" for the zone as it is right now, or an empty string if the browser doesn't know the id. */
function currentOffset(zone: string): string {
    // A stored value is whatever was saved, so it may not be a zone at all; Intl throws on those.
    try {
        return offsetLabel(zone);
    } catch {
        return '';
    }
}

@customElement('ooc-property-editor-ui-time-zone')
export class OocPropertyEditorUiTimeZoneElement extends UmbLitElement implements UmbPropertyEditorUiElement {
    @property({ type: String })
    value: string | undefined = undefined;

    @property({ attribute: false })
    config?: UmbPropertyEditorConfigCollection;

    @state()
    private _search = '';

    get #setting(): TimeZonesSetting {
        // The workspace passes a collection; the component tests pass the plain alias/value array it wraps.
        const config = this.config as unknown;
        const setting = Array.isArray(config)
            ? (config.find((item: { alias: string }) => item.alias === 'timeZones') as { value?: unknown } | undefined)?.value
            : this.config?.getValueByAlias('timeZones');
        // An absent setting means every zone.
        return (setting as TimeZonesSetting | undefined) ?? { mode: 'all' };
    }

    #allowedZones(): Array<{ value: string; name: string }> {
        const { mode, timeZones } = this.#setting;
        if (mode === 'local') return [getClientTimeZone()];
        if (mode === 'custom') return getTimeZoneList(timeZones ?? []);
        return getTimeZoneList();
    }

    #optionsCache?: { config: unknown; value: string | undefined; options: ZoneOption[] };

    /**
     * The options the combobox offers, with a stored zone that is no longer allowed kept so it still
     * shows. Built once per config and value: every option needs an Intl formatter for its offset,
     * which in `all` mode is hundreds of them, and a search keystroke re-renders.
     */
    get _options(): ZoneOption[] {
        const cache = this.#optionsCache;
        if (cache && cache.config === this.config && cache.value === this.value) return cache.options;
        const options = this.#buildOptions();
        this.#optionsCache = { config: this.config, value: this.value, options };
        return options;
    }

    #buildOptions(): ZoneOption[] {
        const label = (name: string, id: string) => {
            const offset = currentOffset(id);
            return offset ? `${name} (${offset})` : name;
        };
        const options = this.#allowedZones().map((zone) => ({ value: zone.value, label: label(zone.name, zone.value) }));
        if (this.value && !options.some((option) => option.value === this.value)) {
            options.push({
                value: this.value,
                label: `${label(this.value, this.value)} (${this.localize.term('openOrClosed_timeZoneNotAllowed')})`,
            });
        }
        return options;
    }

    #onSearch(event: Event) {
        this._search = ((event.target as UUIComboboxElement).search ?? '').toLowerCase();
    }

    #onChange(event: Event) {
        // The combobox's own change must not reach the workspace as well as ours.
        event.stopPropagation();
        const next = (event.target as HTMLInputElement).value || undefined;
        if (next === this.value) return;
        this.value = next;
        this.dispatchEvent(new UmbChangeEvent());
    }

    render() {
        const options = this._options.filter(
            (option) => !this._search || option.label.toLowerCase().includes(this._search) || option.value === this.value,
        );
        return html`
            <uui-combobox
                pristine
                .value=${this.value ?? ''}
                @search=${this.#onSearch}
                @change=${this.#onChange}>
                <uui-combobox-list>
                    ${repeat(
                        options,
                        (option) => option.value,
                        (option) => html`<uui-combobox-list-option .value=${option.value} .displayValue=${option.label}>
                            ${option.label}
                        </uui-combobox-list-option>`,
                    )}
                </uui-combobox-list>
            </uui-combobox>
        `;
    }

    static styles = css`
        :host {
            display: block;
        }
    `;
}

export default OocPropertyEditorUiTimeZoneElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-property-editor-ui-time-zone': OocPropertyEditorUiTimeZoneElement;
    }
}
