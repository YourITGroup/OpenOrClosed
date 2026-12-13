import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { UMB_PROPERTY_CONTEXT, UMB_PROPERTY_DATASET_CONTEXT } from '@umbraco-cms/backoffice/property';
import { UMB_PROPERTY_STRUCTURE_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/content-type';
import { isKnownZone, type OocTimeZoneSettings } from '../shared/time-zone.js';

/** Why the `timeZoneProperty` was not used. */
export type OocTimeZoneNote = 'empty' | 'missing' | 'invalid' | 'variant';

export interface OocTimeZoneState {
    /** The effective IANA id. Always one `isKnownZone` accepts, so it is safe to format. */
    zone?: string;
    source: 'none' | 'dataType' | 'property';
    /** The property's name when known, else its alias. */
    propertyLabel?: string;
    note?: OocTimeZoneNote;
    /** A developer mistake, shown instead of or beside the zone line. */
    warning?: 'missing' | 'variant';
    /**
     * True once this is the final answer for the current settings: no `timeZoneProperty` is
     * configured, the property turned out to be missing or culture-variant, or its value has
     * arrived. Until then `zone` is the data type fallback shown while the property is read, so
     * anything that acts on "today" while loading (Special Hours removing past dates) must wait for
     * this rather than act on the fallback and then again on the real zone.
     */
    settled: boolean;
}

type Probe = 'pending' | 'present' | 'missing' | 'variant';

const OBSERVER_ALIASES = ['_oocZoneValue', '_oocZoneProbe', '_oocZoneLabel'];

/**
 * The zone text a property value holds, trimmed, or '' when it holds none. Umbraco's Dropdown UI
 * keeps an array even for a single choice, while the server's converter hands back the string, so
 * an array of exactly one string counts as that string.
 */
function zoneText(value: unknown): string {
    const single = Array.isArray(value) && value.length === 1 ? value[0] : value;
    return typeof single === 'string' ? single.trim() : '';
}

/**
 * Works out which time zone applies to an hours editor: the value of a sibling property when the
 * data type names one and it holds a usable zone, otherwise the data type's own zone.
 *
 * The nearest `UMB_PROPERTY_DATASET_CONTEXT` decides what "sibling" means, so on a document it is
 * the document's properties and inside a block it is that block's element properties.
 */
export class OocTimeZoneSourceController extends UmbControllerBase {
    #onChange: (state: OocTimeZoneState) => void;
    #dataset?: typeof UMB_PROPERTY_DATASET_CONTEXT.TYPE;
    #settings: OocTimeZoneSettings = {};
    #ownAlias?: string;

    #probe: Probe = 'pending';
    #value: unknown;
    #valueArrived = false;
    #label?: string;
    #generation = 0;

    // No settings yet means no zone property, which is already the final answer.
    #state: OocTimeZoneState = { source: 'none', settled: true };

    constructor(host: UmbControllerHost, onChange: (state: OocTimeZoneState) => void) {
        super(host, 'OocTimeZoneSourceController');
        this.#onChange = onChange;

        this.consumeContext(UMB_PROPERTY_CONTEXT, (context) => {
            this.observe(
                context?.alias,
                (alias) => {
                    if (alias === this.#ownAlias) return;
                    this.#ownAlias = alias;
                    this.#refresh();
                },
                '_oocZoneOwnAlias',
            );
        });

        this.consumeContext(UMB_PROPERTY_DATASET_CONTEXT, (context) => {
            this.#dataset = context;
            this.#refresh();
        });
    }

    get state(): OocTimeZoneState {
        return this.#state;
    }

    setSettings(settings: OocTimeZoneSettings): void {
        // The host pushes its config on every update; rebuilding the observers for an unchanged
        // config would reset the probe and flash the fallback.
        if (JSON.stringify(settings) === JSON.stringify(this.#settings)) return;
        this.#settings = settings;
        this.#refresh();
    }

    /** The alias to read, or undefined when the data type names none or names this very property. */
    get #alias(): string | undefined {
        const alias = this.#settings.timeZoneProperty;
        return alias && alias !== this.#ownAlias ? alias : undefined;
    }

    #refresh() {
        void this.#build(++this.#generation);
    }

    async #build(generation: number) {
        for (const alias of OBSERVER_ALIASES) this.removeUmbControllerByAlias(alias);
        this.#value = undefined;
        this.#valueArrived = false;
        this.#label = undefined;

        const alias = this.#alias;
        const dataset = this.#dataset;
        // No dataset (the data type settings UI) shows as an alias that is not there, but it does
        // not settle: the context can still arrive, and `#compute` keeps that case unsettled.
        this.#probe = !alias ? 'pending' : dataset ? 'pending' : 'missing';
        this.#publish();
        if (!alias || !dataset) return;

        // `propertyVariantId` is backed by the content type structure, so it is undefined only
        // when the alias genuinely is not on the type, and it resolves against the block's element
        // type inside a block. `getProperties()` would drop empty properties and look like a miss.
        const variantId = await dataset.propertyVariantId?.(alias);
        if (generation !== this.#generation) return;
        // A dataset without `propertyVariantId` cannot tell; stay permissive.
        if (variantId) {
            this.observe(
                variantId,
                (id) => {
                    this.#probe = id === undefined ? 'missing' : id.culture != null ? 'variant' : 'present';
                    this.#publish();
                },
                '_oocZoneProbe',
            );
        } else {
            this.#probe = 'present';
        }

        const value = await dataset.propertyValueByAlias(alias);
        if (generation !== this.#generation) return;
        this.observe(
            value,
            (current) => {
                this.#value = current;
                this.#valueArrived = true;
                this.#publish();
            },
            '_oocZoneValue',
        );

        // Outside a workspace there is no structure; the alias stands in for the name.
        this.consumeContext(UMB_PROPERTY_STRUCTURE_WORKSPACE_CONTEXT, async (structure) => {
            const property = await structure?.structure.propertyStructureByAlias(alias);
            if (generation !== this.#generation) return;
            this.observe(
                property,
                (model) => {
                    this.#label = model?.name || undefined;
                    this.#publish();
                },
                '_oocZoneLabel',
            );
        });
    }

    #compute(): OocTimeZoneState {
        const alias = this.#alias;
        const dataTypeZone = this.#settings.timeZone && isKnownZone(this.#settings.timeZone) ? this.#settings.timeZone : undefined;
        const settled = this.#isSettled();
        const fallback = (extra: Partial<OocTimeZoneState> = {}): OocTimeZoneState =>
            dataTypeZone
                ? { zone: dataTypeZone, source: 'dataType', ...extra, settled }
                : { source: 'none', ...extra, settled };

        if (!alias) return fallback();
        const propertyLabel = this.#label ?? alias;
        // Not yet known: show the data type zone rather than flash a note that may not apply.
        if (this.#probe === 'pending') return fallback();

        if (this.#probe === 'missing') {
            return fallback({ propertyLabel, note: 'missing', ...(dataTypeZone ? {} : { warning: 'missing' as const }) });
        }
        // A culture-variant zone is a modelling mistake even when the data type zone covers for it.
        if (this.#probe === 'variant') return fallback({ propertyLabel, note: 'variant', warning: 'variant' });

        const value = zoneText(this.#value);
        if (value === '') return fallback({ propertyLabel, note: 'empty' });
        if (!isKnownZone(value)) return fallback({ propertyLabel, note: 'invalid' });
        return { zone: value, source: 'property', propertyLabel, settled };
    }

    #isSettled(): boolean {
        if (!this.#alias) return true;
        // Without a dataset the 'missing' probe is provisional: one can still be provided.
        if (!this.#dataset) return false;
        if (this.#probe === 'missing' || this.#probe === 'variant') return true;
        return this.#probe === 'present' && this.#valueArrived;
    }

    #publish() {
        const next = this.#compute();
        if (JSON.stringify(next) === JSON.stringify(this.#state)) return;
        this.#state = next;
        this.#onChange(next);
    }
}
