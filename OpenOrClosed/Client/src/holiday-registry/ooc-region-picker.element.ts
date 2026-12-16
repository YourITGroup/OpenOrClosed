import { html, css, customElement, property, state, nothing, repeat, live } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import type { UUIComboboxElement } from '@umbraco-cms/backoffice/external/uui';
import { OOC_HOLIDAY_REGISTRY_CONTEXT, regionTrail, type OocRegion } from './holiday-registry.js';

/** The option value for "No region": a combobox can't tell `''` from nothing chosen. */
const NONE = '-';

const LEVEL_LABELS = ['openOrClosed_regionCountry', 'openOrClosed_regionState', 'openOrClosed_regionSubregion'];

const byName = (left: OocRegion, right: OocRegion) => left.name.localeCompare(right.name);

/**
 * Country ▾, State or region ▾, Region ▾ - each level shown once the one above has children.
 * Emits `region-change` with the chosen path (`''` for "No region"); never on a value set from outside.
 */
@customElement('ooc-region-picker')
export class OocRegionPickerElement extends UmbLitElement {
    /** A region path such as `AU/VIC`, or `''`. */
    @property({ type: String })
    value = '';

    /** Offer "No region" first among the countries. */
    @property({ type: Boolean, attribute: 'allow-none' })
    allowNone = false;

    @state()
    private _tree?: OocRegion[];

    @state()
    private _failed = false;

    @state()
    private _search: string[] = ['', '', ''];

    constructor() {
        super();
        this.consumeContext(OOC_HOLIDAY_REGISTRY_CONTEXT, (registry) => {
            if (!registry) return;
            registry.regions().then(
                (tree) => {
                    this._tree = tree;
                    this._failed = false;
                },
                () => {
                    this._failed = true;
                },
            );
        });
    }

    #onSearch(level: number, event: Event) {
        const next = [...this._search];
        next[level] = ((event.target as UUIComboboxElement).search ?? '').toLowerCase();
        this._search = next;
    }

    #onChange(event: Event) {
        // The combobox's own change must not reach the property editor as ours.
        event.stopPropagation();
        const target = event.target as HTMLInputElement;
        const raw = target.value ?? '';
        let next = raw === NONE ? '' : raw;

        if (raw === '') {
            // The combobox's clear (✕) sends ''. On a lower level that means "all of the level
            // above", never "No region"; on the country it means none only where none is offered.
            const level = Number(target.dataset.level ?? 0);
            const trail = this._tree ? regionTrail(this._tree, this.value) : [];
            if (level > 0 && trail[level - 1]) {
                next = trail[level - 1].path;
            } else if (!this.allowNone) {
                this.requestUpdate();
                return;
            }
        }

        if (next.toUpperCase() === this.value.toUpperCase()) {
            this.requestUpdate();
            return;
        }

        this.value = next;
        this._search = ['', '', ''];
        this.dispatchEvent(new CustomEvent('region-change', { detail: { value: next }, bubbles: true }));
    }

    #renderLevel(level: number, nodes: OocRegion[], selected: string, whole?: OocRegion) {
        const search = this._search[level];
        const options: Array<{ value: string; label: string }> = [];
        if (level === 0 && this.allowNone) {
            options.push({ value: NONE, label: this.localize.term('openOrClosed_regionNone') });
        }
        if (whole) {
            options.push({ value: whole.path, label: this.localize.term('openOrClosed_regionWhole', whole.name) });
        }
        options.push(...[...nodes].sort(byName).map((node) => ({ value: node.path, label: node.name })));

        const shown = options.filter(
            (option) => !search || option.label.toLowerCase().includes(search) || option.value === selected,
        );

        return html`
            <uui-combobox
                data-level=${level}
                pristine
                label=${this.localize.term(LEVEL_LABELS[level])}
                .value=${live(selected)}
                @search=${(event: Event) => this.#onSearch(level, event)}
                @change=${this.#onChange}>
                <uui-combobox-list>
                    ${repeat(
                        shown,
                        (option) => option.value,
                        (option) =>
                            html`<uui-combobox-list-option .value=${option.value} .displayValue=${option.label}
                                >${option.label}</uui-combobox-list-option
                            >`,
                    )}
                </uui-combobox-list>
            </uui-combobox>
        `;
    }

    render() {
        if (this._failed) {
            return html`<p class="error">${this.localize.term('openOrClosed_registryUnavailable')}</p>
                ${this.value ? html`<span class="stored">${this.value}</span>` : nothing}`;
        }
        if (!this._tree) return html`<uui-loader-bar></uui-loader-bar>`;

        const trail = this.value ? regionTrail(this._tree, this.value) : [];
        const unknown = this.value && trail.length === 0;
        const countrySelected = trail[0]?.path ?? (this.allowNone && !this.value ? NONE : '');

        const levels = [this.#renderLevel(0, this._tree, countrySelected)];
        for (let level = 1; level < 3; level += 1) {
            const parent = trail[level - 1];
            if (!parent?.children?.length) break;
            levels.push(this.#renderLevel(level, parent.children, trail[level]?.path ?? parent.path, parent));
        }

        return html`<div class="levels">${levels}</div>
            ${unknown
                ? html`<p class="stored">${this.localize.term('openOrClosed_regionUnknown', this.value)}</p>`
                : nothing}`;
    }

    static styles = css`
        :host {
            display: block;
        }
        .levels {
            display: flex;
            flex-wrap: wrap;
            gap: var(--uui-size-space-3);
        }
        .error {
            color: var(--uui-color-danger);
            margin: 0;
        }
        .stored {
            font-family: var(--uui-font-monospace, monospace);
        }
    `;
}

export default OocRegionPickerElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-region-picker': OocRegionPickerElement;
    }
}
