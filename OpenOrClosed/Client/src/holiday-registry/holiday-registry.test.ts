import { describe, expect, it, vi } from 'vitest';
import {
    findRegion,
    OocHolidayRegistryClient,
    regionTrail,
    REGION_HOLIDAYS_CACHE_SIZE,
    type OocRegion,
    type OocRegistrySend,
} from './holiday-registry.js';

const BASE = '/umbraco/management/api/v1/open-or-closed/holidays';

const tree: OocRegion[] = [
    {
        path: 'AU',
        code: 'AU',
        name: 'Australia',
        children: [{ path: 'AU/VIC', code: 'VIC', name: 'Victoria', children: [] }],
    },
    { path: 'CN', code: 'CN', name: 'China', children: [] },
];

const sendReturning = (value: unknown = []) => vi.fn<OocRegistrySend>(async () => value);

describe('OocHolidayRegistryClient', () => {
    it('encodes the region path and sends the window as the query', async () => {
        const send = sendReturning();
        await new OocHolidayRegistryClient(send).regionHolidays('AU/VIC', '2026-12-20', '2027-12-20');

        expect(send).toHaveBeenCalledWith({
            method: 'GET',
            url: `${BASE}/regions/AU%2FVIC`,
            query: { from: '2026-12-20', to: '2027-12-20' },
        });
    });

    it('posts the preview request as given, uncached', async () => {
        const send = sendReturning({ status: 'ok', reason: null, occurrences: [] });
        const client = new OocHolidayRegistryClient(send);
        const request = { rule: 'easter -2', daysBefore: 0, daysAfter: 3, years: 3, from: '2026-12-20' };

        await client.preview(request);
        await client.preview(request);

        expect(send).toHaveBeenCalledTimes(2);
        expect(send).toHaveBeenCalledWith({ method: 'POST', url: `${BASE}/preview`, body: request });
    });

    it('fetches the region tree once', async () => {
        const send = sendReturning(tree);
        const client = new OocHolidayRegistryClient(send);

        expect(await client.regions()).toBe(tree);
        await client.regions();

        expect(send).toHaveBeenCalledTimes(1);
        expect(send).toHaveBeenCalledWith({ method: 'GET', url: `${BASE}/regions` });
    });

    it('retries the region tree after a failure', async () => {
        const send = vi.fn<OocRegistrySend>().mockRejectedValueOnce(new Error('401')).mockResolvedValueOnce(tree);
        const client = new OocHolidayRegistryClient(send);

        await expect(client.regions()).rejects.toThrow('401');
        expect(await client.regions()).toBe(tree);
    });

    it('caches region holidays by path and window, forgetting failures', async () => {
        const send = vi.fn<OocRegistrySend>().mockRejectedValueOnce(new Error('down')).mockResolvedValue([]);
        const client = new OocHolidayRegistryClient(send);

        await expect(client.regionHolidays('CN', 'a', 'b')).rejects.toThrow('down');
        await client.regionHolidays('CN', 'a', 'b');
        await client.regionHolidays('cn', 'a', 'b');
        await client.regionHolidays('CN', 'a', 'c');

        expect(send).toHaveBeenCalledTimes(3);
    });

    it(`keeps ${REGION_HOLIDAYS_CACHE_SIZE} region-holiday lists and drops the oldest`, async () => {
        const send = sendReturning();
        const client = new OocHolidayRegistryClient(send);

        for (let index = 0; index <= REGION_HOLIDAYS_CACHE_SIZE; index += 1) {
            await client.regionHolidays(`R${index}`, 'a', 'b');
        }
        await client.regionHolidays(`R${REGION_HOLIDAYS_CACHE_SIZE}`, 'a', 'b');
        expect(send).toHaveBeenCalledTimes(REGION_HOLIDAYS_CACHE_SIZE + 1);

        await client.regionHolidays('R0', 'a', 'b');
        expect(send).toHaveBeenCalledTimes(REGION_HOLIDAYS_CACHE_SIZE + 2);
    });
});

describe('findRegion', () => {
    it('finds a nested node regardless of case', () => {
        expect(findRegion(tree, 'au/vic')?.name).toBe('Victoria');
        expect(findRegion(tree, 'CN')?.name).toBe('China');
    });

    it('gives undefined for an unknown or empty path', () => {
        expect(findRegion(tree, 'AU/NSW')).toBeUndefined();
        expect(findRegion(tree, '')).toBeUndefined();
    });
});

describe('regionTrail', () => {
    it('lists the nodes from the country down', () => {
        expect(regionTrail(tree, 'au/vic').map((node) => node.path)).toEqual(['AU', 'AU/VIC']);
        expect(regionTrail(tree, 'XX')).toEqual([]);
    });
});
