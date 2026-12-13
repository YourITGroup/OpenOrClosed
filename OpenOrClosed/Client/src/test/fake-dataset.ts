import { UmbContextProvider } from '@umbraco-cms/backoffice/context-api';
import { UMB_PROPERTY_DATASET_CONTEXT } from '@umbraco-cms/backoffice/property';
import { UmbBasicState, UmbObjectState } from '@umbraco-cms/backoffice/observable-api';

export interface FakeProperty {
    value?: unknown;
    /** `null` (the default) is an invariant property; a string makes it vary by culture. */
    culture?: string | null;
}

/**
 * Provides the slice of `UMB_PROPERTY_DATASET_CONTEXT` that the zone source controller reads, on
 * `host`. An alias that is not in `properties` is "not on the type": `propertyVariantId` resolves
 * to `undefined` for it, as the real dataset does. Returns `set` so a test can change a value live.
 */
export function provideFakeDataset(host: HTMLElement, properties: Record<string, FakeProperty>) {
    const values = new UmbObjectState<Record<string, unknown>>(
        Object.fromEntries(Object.entries(properties).map(([alias, p]) => [alias, p.value])),
    );

    const dataset = {
        getHostElement: () => host,
        getVariantId: () => ({ culture: null, segment: null }),
        async propertyValueByAlias(alias: string) {
            return values.asObservablePart((all) => all[alias]);
        },
        async propertyVariantId(alias: string) {
            const property = properties[alias];
            const id = property ? { culture: property.culture ?? null, segment: null } : undefined;
            return new UmbBasicState(id as never).asObservable();
        },
    };

    new UmbContextProvider(host, UMB_PROPERTY_DATASET_CONTEXT, dataset as never).hostConnected();

    return {
        set(alias: string, value: unknown) {
            values.update({ [alias]: value });
        },
    };
}
