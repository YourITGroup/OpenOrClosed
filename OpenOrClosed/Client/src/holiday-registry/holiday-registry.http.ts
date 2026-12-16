import { umbHttpClient } from '@umbraco-cms/backoffice/http-client';
import { tryExecute } from '@umbraco-cms/backoffice/resources';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import type { OocRegistrySend } from './holiday-registry.js';

/**
 * Sends registry requests with the backoffice's own client, so they carry the signed-in user's
 * token exactly as Umbraco's generated SDK does. Rejects on any failure; notifications are off
 * because the elements show their own error.
 */
export function createRegistrySend(host: UmbControllerHost): OocRegistrySend {
    return async ({ method, url, query, body }) => {
        const options = { security: [{ scheme: 'bearer' as const, type: 'http' as const }], url, query };
        const call =
            method === 'GET'
                ? umbHttpClient.get(options)
                : umbHttpClient.post({ ...options, body, headers: { 'Content-Type': 'application/json' } });

        const { data, error } = await tryExecute(host, call, { disableNotifications: true });
        if (error) throw error;
        return data;
    };
}
