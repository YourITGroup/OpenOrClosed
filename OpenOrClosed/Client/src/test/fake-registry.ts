import { UmbContextProvider } from '@umbraco-cms/backoffice/context-api';
import {
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    type OocHolidayPreview,
    type OocHolidayPreviewRequest,
    type OocRegion,
    type OocRegionHoliday,
} from '../holiday-registry/holiday-registry.js';

export const FAKE_REGIONS: OocRegion[] = [
    {
        path: 'AU',
        code: 'AU',
        name: 'Australia',
        children: [
            { path: 'AU/NSW', code: 'NSW', name: 'New South Wales', children: [] },
            { path: 'AU/VIC', code: 'VIC', name: 'Victoria', children: [] },
        ],
    },
    { path: 'CN', code: 'CN', name: 'China', children: [] },
];

const day = (id: string, name: string, start: string, end = start, type = 'public', substitute = false): OocRegionHoliday => ({
    id,
    name,
    start,
    end,
    type,
    substitute,
});

export const FAKE_HOLIDAYS: Record<string, OocRegionHoliday[]> = {
    'AU/VIC': [
        day('term-4-holidays', 'Term 4 holidays', '2026-12-19', '2026-12-30', 'school'),
        day('christmas-day', 'Christmas Day', '2026-12-25'),
        day('boxing-day', 'Boxing Day', '2026-12-26'),
        day('boxing-day-substitute', 'Boxing Day', '2026-12-28', '2026-12-28', 'public', true),
        day('new-year-s-day', "New Year's Day", '2027-01-01'),
    ],
    CN: [day('new-year-s-day', "New Year's Day", '2027-01-01'), day('spring-festival', 'Spring Festival', '2027-02-06')],
    AU: [day('christmas-day', 'Christmas Day', '2026-12-25')],
};

export interface FakeRegistryOptions {
    regions?: OocRegion[];
    holidays?: Record<string, OocRegionHoliday[]>;
    preview?: (request: OocHolidayPreviewRequest) => OocHolidayPreview;
    /** Every call rejects, as when the server is down or the session has expired. */
    fail?: boolean;
    /** Only region-holiday lists reject, as for a region the registry no longer has (404). */
    failRegionHolidays?: boolean;
}

export interface FakeRegistryCall {
    method: 'regions' | 'regionHolidays' | 'preview';
    args: unknown[];
}

/**
 * Provides OOC_HOLIDAY_REGISTRY_CONTEXT on `host` with canned data. `hold()` makes the calls that
 * follow wait in `held` until a test releases them, in any order, to stage out-of-order responses.
 */
export function provideFakeRegistry(host: HTMLElement, options: FakeRegistryOptions = {}) {
    const calls: FakeRegistryCall[] = [];
    const held: Array<() => void> = [];
    let holding = false;

    const answer = async <T>(method: FakeRegistryCall['method'], args: unknown[], value: () => T): Promise<T> => {
        calls.push({ method, args });
        if (holding) await new Promise<void>((resolve) => held.push(resolve));
        if (options.fail || (options.failRegionHolidays && method === 'regionHolidays')) {
            throw new Error('registry unavailable');
        }
        return value();
    };

    const registry = {
        getHostElement: () => host,
        regions: () => answer('regions', [], () => options.regions ?? FAKE_REGIONS),
        regionHolidays: (path: string, from: string, to: string) =>
            answer('regionHolidays', [path, from, to], () => (options.holidays ?? FAKE_HOLIDAYS)[path.toUpperCase()] ?? []),
        preview: (request: OocHolidayPreviewRequest) =>
            answer('preview', [request], () =>
                options.preview ? options.preview(request) : { status: 'ok' as const, reason: null, occurrences: [] },
            ),
    };

    new UmbContextProvider(host, OOC_HOLIDAY_REGISTRY_CONTEXT, registry).hostConnected();

    return {
        calls,
        held,
        hold() {
            holding = true;
        },
        release() {
            holding = false;
        },
    };
}

/** Lets pending promises and Lit updates settle. */
export async function settle(element?: { updateComplete: Promise<unknown> }, rounds = 3): Promise<void> {
    for (let round = 0; round < rounds; round += 1) {
        await new Promise((resolve) => setTimeout(resolve, 0));
        if (element) await element.updateComplete;
    }
}
