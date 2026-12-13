import { html, css, customElement, property, nothing } from '@umbraco-cms/backoffice/external/lit';
import { UmbLitElement } from '@umbraco-cms/backoffice/lit-element';
import { getTimeZoneName } from '@umbraco-cms/backoffice/utils';
import { offsetLabel } from '../shared/time-zone.js';
import type { OocTimeZoneNote, OocTimeZoneState } from './time-zone-source.controller.js';

const NOTE_KEYS: Record<OocTimeZoneNote, string | undefined> = {
    empty: 'openOrClosed_timeZoneNoteEmpty',
    missing: 'openOrClosed_timeZoneNoteMissing',
    invalid: 'openOrClosed_timeZoneNoteInvalid',
    // The variant warning already says it; a bracketed note would repeat it.
    variant: undefined,
};

/** A read-only line saying which time zone an hours editor's times are in, and why. */
@customElement('ooc-time-zone-line')
export class OocTimeZoneLineElement extends UmbLitElement {
    @property({ attribute: false })
    state: OocTimeZoneState = { source: 'none', settled: true };

    #zoneLine(state: OocTimeZoneState): string | undefined {
        // Only ever an id the source controller verified, so neither call throws.
        if (!state.zone) return undefined;
        const name = getTimeZoneName(state.zone);
        const offset = offsetLabel(state.zone);
        return state.source === 'property'
            ? this.localize.term('openOrClosed_timeZoneLine', name, offset, state.propertyLabel ?? '')
            : this.localize.term('openOrClosed_timeZoneLineDataType', name, offset);
    }

    override render() {
        const { state } = this;
        const line = this.#zoneLine(state);
        // The note explains the fallback, so it only goes with a zone line.
        const noteKey = line && state.note ? NOTE_KEYS[state.note] : undefined;
        const note = noteKey ? this.localize.term(noteKey, state.propertyLabel ?? '') : undefined;
        const warning = state.warning
            ? this.localize.term(
                  state.warning === 'missing' ? 'openOrClosed_timeZoneWarningMissing' : 'openOrClosed_timeZoneWarningVariant',
                  state.propertyLabel ?? '',
              )
            : undefined;

        if (!line && !warning) return nothing;

        // One wrapper carries the gap to the editor below, so an empty line adds no space.
        return html`<div class="zone">
            ${line ? html`<div class="line">${line}${note ? html` <span class="note">(${note})</span>` : nothing}</div>` : nothing}
            ${warning ? html`<div class="warning">${warning}</div>` : nothing}
        </div>`;
    }

    static override styles = css`
        :host {
            display: block;
            font-size: var(--uui-type-small-size);
        }
        .zone {
            margin-bottom: var(--uui-size-space-3);
        }
        .line {
            color: var(--uui-color-text-alt);
        }
        .warning {
            color: var(--uui-color-danger);
        }
    `;
}

declare global {
    interface HTMLElementTagNameMap {
        'ooc-time-zone-line': OocTimeZoneLineElement;
    }
}
