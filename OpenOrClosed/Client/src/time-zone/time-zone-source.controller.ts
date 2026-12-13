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
}

type Probe = 'pending' | 'present' | 'missing' | 'variant';

const OBSERVER_ALIASES = ['_oocZoneValue', '_oocZoneProbe', '_oocZoneLabel'];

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
    #label?: string;
    #generation = 0;

    #state: OocTimeZoneState = { source: 'none' };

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
        this.#label = undefined;

        const alias = this.#alias;
        const dataset = this.#dataset;
        // No dataset (the data type settings UI) is the same as an alias that is not there.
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
        const fallback = (extra: Partial<OocTimeZoneState> = {}): OocTimeZoneState =>
            dataTypeZone
                ? { zone: dataTypeZone, source: 'dataType', ...extra }
                : { source: 'none', ...extra };

        if (!alias) return fallback();
        const propertyLabel = this.#label ?? alias;
        // Not yet known: show the data type zone rather than flash a note that may not apply.
        if (this.#probe === 'pending') return fallback();

        if (this.#probe === 'missing') {
            return fallback({ propertyLabel, note: 'missing', ...(dataTypeZone ? {} : { warning: 'missing' as const }) });
        }
        // A culture-variant zone is a modelling mistake even when the data type zone covers for it.
        if (this.#probe === 'variant') return fallback({ propertyLabel, note: 'variant', warning: 'variant' });

        const value = typeof this.#value === 'string' ? this.#value.trim() : '';
        if (value === '') return fallback({ propertyLabel, note: 'empty' });
        if (!isKnownZone(value)) return fallback({ propertyLabel, note: 'invalid' });
        return { zone: value, source: 'property', propertyLabel };
    }

    #publish() {
        const next = this.#compute();
        if (JSON.stringify(next) === JSON.stringify(this.#state)) return;
        this.#state = next;
        this.#onChange(next);
    }
}
