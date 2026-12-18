import { UmbContextToken, type UmbContextMinimal } from '@umbraco-cms/backoffice/context-api';
import type { RegionHolidayReference } from '../holidays/holiday.js';

/** A node of the region tree: a country, a state, or a region within a state. */
export interface OocRegion {
    /** `AU`, `AU/VIC`. */
    path: string;
    code: string;
    name: string;
    children: OocRegion[];
}

/** One occurrence of one of a region's holidays. */
export interface OocRegionHoliday {
    id: string;
    name: string;
    start: string;
    end: string;
    /** `public`, `bank`, `school`, `optional` or `observance`. */
    type: string;
    substitute: boolean;
}

export interface OocHolidayPreviewRequest {
    rule?: string;
    regionHoliday?: RegionHolidayReference;
    daysBefore: number;
    daysAfter: number;
    years: number;
    from?: string;
}

export interface OocHolidayPreview {
    status: 'ok' | 'unsupported' | 'invalid' | 'missing';
    reason: string | null;
    occurrences: Array<{ start: string; end: string }>;
}

/** The holiday registry endpoints. Every method rejects when the server can't be reached. */
export interface OocHolidayRegistry {
    regions(): Promise<OocRegion[]>;
    regionHolidays(path: string, from: string, to: string): Promise<OocRegionHoliday[]>;
    preview(request: OocHolidayPreviewRequest): Promise<OocHolidayPreview>;
}

/** What the context provides: the registry, plus what every Umbraco context has. */
export type OocHolidayRegistryApi = OocHolidayRegistry & UmbContextMinimal;

export const OOC_HOLIDAY_REGISTRY_CONTEXT = new UmbContextToken<OocHolidayRegistryApi>(
    'OpenOrClosed.Context.HolidayRegistry',
);

export type OocRegistrySend = (request: {
    method: 'GET' | 'POST';
    url: string;
    query?: Record<string, string>;
    body?: unknown;
}) => Promise<unknown>;

const BASE = '/umbraco/management/api/v1/open-or-closed/holidays';

/** How many region-holiday lists are kept; the oldest goes first. */
export const REGION_HOLIDAYS_CACHE_SIZE = 50;

/**
 * The registry client. `send` does the HTTP and rejects on any failure, which keeps this class
 * free of backoffice runtime code so it can be tested in node.
 */
export class OocHolidayRegistryClient implements OocHolidayRegistry {
    #send: OocRegistrySend;
    #regions?: Promise<OocRegion[]>;
    #regionHolidays = new Map<string, Promise<OocRegionHoliday[]>>();

    constructor(send: OocRegistrySend) {
        this.#send = send;
    }

    /** The tree, fetched once a session. A failure is forgotten, so the next call tries again. */
    regions(): Promise<OocRegion[]> {
        this.#regions ??= (this.#send({ method: 'GET', url: `${BASE}/regions` }) as Promise<OocRegion[]>).catch(
            (error: unknown) => {
                this.#regions = undefined;
                throw error;
            },
        );
        return this.#regions;
    }

    regionHolidays(path: string, from: string, to: string): Promise<OocRegionHoliday[]> {
        const key = `${path.toUpperCase()}|${from}|${to}`;
        const cached = this.#regionHolidays.get(key);
        if (cached) return cached;

        const request = (
            this.#send({
                method: 'GET',
                url: `${BASE}/regions/${encodeURIComponent(path)}`,
                query: { from, to },
            }) as Promise<OocRegionHoliday[]>
        ).catch((error: unknown) => {
            this.#regionHolidays.delete(key);
            throw error;
        });

        this.#regionHolidays.set(key, request);
        if (this.#regionHolidays.size > REGION_HOLIDAYS_CACHE_SIZE) {
            this.#regionHolidays.delete(this.#regionHolidays.keys().next().value!);
        }
        return request;
    }

    /** Never cached: the request is whatever the editor is typing. */
    preview(request: OocHolidayPreviewRequest): Promise<OocHolidayPreview> {
        return this.#send({ method: 'POST', url: `${BASE}/preview`, body: request }) as Promise<OocHolidayPreview>;
    }
}

/** The node at `path` in `tree`, matched without regard to case. */
export function findRegion(tree: OocRegion[], path: string): OocRegion | undefined {
    const wanted = path.trim().toUpperCase();
    if (!wanted) return undefined;

    for (const node of tree) {
        if (node.path.toUpperCase() === wanted) return node;
        if (wanted.startsWith(`${node.path.toUpperCase()}/`)) {
            const found = findRegion(node.children ?? [], wanted);
            if (found) return found;
        }
    }
    return undefined;
}

/** The nodes from the country down to `path`; empty when the path is not in the tree. */
export function regionTrail(tree: OocRegion[], path: string): OocRegion[] {
    const wanted = path.trim().toUpperCase();
    for (const node of tree) {
        const nodePath = node.path.toUpperCase();
        if (nodePath === wanted) return [node];
        if (wanted.startsWith(`${nodePath}/`)) {
            const rest = regionTrail(node.children ?? [], wanted);
            if (rest.length) return [node, ...rest];
        }
    }
    return [];
}
