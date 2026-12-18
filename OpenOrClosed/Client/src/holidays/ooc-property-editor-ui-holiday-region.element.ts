import { html, customElement, property } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { UmbChangeEvent } from '@umbraco-cms/backoffice/event';
import type { UmbPropertyEditorConfigCollection, UmbPropertyEditorUiElement } from '@umbraco-cms/backoffice/property-editor';
import '../holiday-registry/ooc-region-picker.element.js';

/** The Holidays data type's Default region setting: a region path, or nothing. */
@customElement('ooc-property-editor-ui-holiday-region')
export class OocPropertyEditorUiHolidayRegionElement extends UmbLitElement implements UmbPropertyEditorUiElement {
    @property({ type: String })
    value: string | undefined = undefined;

    @property({ attribute: false })
    config?: UmbPropertyEditorConfigCollection;

    #onRegionChange(event: CustomEvent<{ value: string }>) {
        event.stopPropagation();
        const next = event.detail.value || undefined;
        if (next === this.value) return;
        this.value = next;
        this.dispatchEvent(new UmbChangeEvent());
    }

    render() {
        return html`<ooc-region-picker
            allow-none
            .value=${this.value ?? ''}
            @region-change=${this.#onRegionChange}></ooc-region-picker>`;
    }
}

export default OocPropertyEditorUiHolidayRegionElement;

declare global {
    interface HTMLElementTagNameMap {
        'ooc-property-editor-ui-holiday-region': OocPropertyEditorUiHolidayRegionElement;
    }
}
