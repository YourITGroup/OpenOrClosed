import { css, customElement, html, nothing, property, state, type PropertyValues } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import {
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    type OocHolidayPreview,
    type OocHolidayPreviewRequest,
    type OocHolidayRegistryApi,
} from '../holiday-registry/holiday-registry.js';
import { formatIsoRange } from './format-date.js';

/** How long the request must sit still before it is sent, so typing doesn't send one per key. */
export const PREVIEW_DEBOUNCE_MS = 300;

const SHOWN = 3;

/** The next dates of a rule or a region holiday, as the server works them out. */
@customElement('ooc-holiday-preview')
export class OocHolidayPreviewElement extends UmbLitElement {
    @property({ attribute: false })
    request: OocHolidayPreviewRequest | null = null;

    @state()
    private _result?: OocHolidayPreview;

    @state()
    private _failed = false;

    #registry?: OocHolidayRegistryApi;
    #timer?: ReturnType<typeof setTimeout>;
    #lastSent?: string;
    /** Bumped per request sent; a response for an older one is dropped. */
    #generation = 0;

    constructor() {
        super();
        this.consumeContext(OOC_HOLIDAY_REGISTRY_CONTEXT, (registry) => {
            this.#registry = registry;
            this.#schedule();
        });
    }

    protected override willUpdate(changed: PropertyValues<this>) {
        super.willUpdate(changed);
        if (changed.has('request')) this.#schedule();
    }

    override disconnectedCallback() {
        super.disconnectedCallback();
        clearTimeout(this.#timer);
    }

    #schedule() {
        clearTimeout(this.#timer);
        if (!this.request) {
            this.#generation += 1;
            this.#lastSent = undefined;
            this._result = undefined;
            this._failed = false;
            return;
        }
        this.#timer = setTimeout(() => this.#send(), PREVIEW_DEBOUNCE_MS);
    }

    #send() {
        const request = this.request;
        const registry = this.#registry;
        if (!request || !registry) return;

        const key = JSON.stringify(request);
        if (key === this.#lastSent) return;
        this.#lastSent = key;

        const generation = ++this.#generation;
        registry.preview(request).then(
            (result) => {
                if (generation !== this.#generation) return;
                this._result = result;
                this._failed = false;
            },
            () => {
                if (generation !== this.#generation) return;
                // Forget it, so the same request is tried again after a failure.
                this.#lastSent = undefined;
                this._result = undefined;
                this._failed = true;
            },
        );
    }

    #renderBody() {
        if (this._failed) {
            return html`<p class="error">${this.localize.term('openOrClosed_registryUnavailable')}</p>`;
        }
        const result = this._result;
        if (!result) return nothing;

        switch (result.status) {
            case 'invalid':
                return html`<p class="error">${this.localize.term('openOrClosed_previewInvalid', result.reason ?? '')}</p>`;
            case 'unsupported':
                return html`<p class="error">
                    ${this.localize.term('openOrClosed_previewUnsupported', result.reason ?? '')}
                </p>`;
            case 'missing':
                return html`<p class="warning">${this.localize.term('openOrClosed_regionHolidayMissing')}</p>`;
        }

        if (result.occurrences.length === 0) {
            return html`<p class="hint">${this.localize.term('openOrClosed_previewNone')}</p>`;
        }
        return html`<ul>
            ${result.occurrences
                .slice(0, SHOWN)
                .map((occurrence) => html`<li>${formatIsoRange(this, occurrence.start, occurrence.end)}</li>`)}
        </ul>`;
    }

    render() {
        if (!this.request) return nothing;
        return html`<div class="label">${this.localize.term('openOrClosed_previewHeading')}</div>
            ${this.#renderBody()}`;
    }

    static styles = css`
        :host {
            display: block;
            font-size: var(--uui-type-small-size);
        }
        .label {
            margin-bottom: var(--uui-size-space-1);
        }
        ul {
            margin: 0;
            padding-left: var(--uui-size-space-5);
        }
        p {
            margin: 0;
        }
        .error {
            color: var(--uui-color-danger);
        }
        .warning {
            color: var(--uui-color-warning-emphasis, var(--uui-color-warning));
        }
        .hint {
            color: var(--uui-color-text-alt);
        }
    `;
}

export default OocHolidayPreviewElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-holiday-preview': OocHolidayPreviewElement;
    }
}
