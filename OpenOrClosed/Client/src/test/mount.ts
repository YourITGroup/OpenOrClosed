import type { LitElement } from '@umbraco-cms/backoffice/external/lit';
import { UmbPropertyEditorConfigCollection } from '@umbraco-cms/backoffice/property-editor';

/** A property editor's config as Umbraco hands it over: an array of alias/value pairs. */
export type EditorConfig = Record<string, unknown>;

export interface Mounted<E extends LitElement> {
    element: E;
    /** Number of change events the editor itself has dispatched since mounting. */
    changes: () => number;
    /** Query inside the element's shadow root. */
    $: <T extends Element = HTMLElement>(selector: string) => T | null;
    $$: <T extends Element = HTMLElement>(selector: string) => T[];
}

/**
 * Creates a property editor element the way the workspace does - config and value set before it
 * is connected - and waits for its first render.
 *
 * `parent` must already be in the document; it is where a test provides contexts such as the
 * property dataset. Without it the element goes straight into `document.body`.
 */
export async function mount<E extends LitElement & { value: unknown; config?: unknown }>(
    tagName: string,
    { value, config = {}, parent = document.body }: { value?: unknown; config?: EditorConfig; parent?: HTMLElement } = {},
): Promise<Mounted<E>> {
    const element = document.createElement(tagName) as E;
    // The collection the workspace hands over: an array that also answers `getValueByAlias`.
    element.config = new UmbPropertyEditorConfigCollection(
        Object.entries(config).map(([alias, configValue]) => ({ alias, value: configValue })),
    );
    // Assigned even when undefined, as the property wrapper does for a new document.
    element.value = value === undefined ? undefined : structuredClone(value);

    let count = 0;
    element.addEventListener('change', (event) => {
        // Only the editor's own UmbChangeEvent, not a child control's change bubbling out.
        if (event.target === element) count++;
    });

    parent.appendChild(element);
    await element.updateComplete;

    return {
        element,
        changes: () => count,
        $: (selector) => element.shadowRoot!.querySelector(selector),
        $$: (selector) => [...element.shadowRoot!.querySelectorAll(selector)] as never,
    };
}

/** Sets a control's value and fires the event the editor listens for, then waits for re-render. */
export async function fire(
    host: LitElement,
    target: Element,
    type: 'input' | 'change' | 'click',
    value?: string,
): Promise<void> {
    if (value !== undefined) (target as HTMLInputElement).value = value;
    target.dispatchEvent(type === 'click' ? new MouseEvent('click', { bubbles: true }) : new Event(type, { bubbles: true }));
    await host.updateComplete;
}

/** `YYYY-MM-DD` for a day relative to today, in the browser's local timezone. */
export function localDateKey(offsetDays = 0): string {
    const date = new Date();
    date.setDate(date.getDate() + offsetDays);
    const pad = (n: number) => String(n).padStart(2, '0');
    return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}
