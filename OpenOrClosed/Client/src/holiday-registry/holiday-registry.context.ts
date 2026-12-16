import { UmbContextBase } from '@umbraco-cms/backoffice/class-api';
import type { UmbControllerHost } from '@umbraco-cms/backoffice/controller-api';
import { createRegistrySend } from './holiday-registry.http.js';
import {
    OOC_HOLIDAY_REGISTRY_CONTEXT,
    OocHolidayRegistryClient,
    type OocHolidayPreviewRequest,
    type OocHolidayRegistry,
} from './holiday-registry.js';

/** The registry for the whole backoffice, so its caches are shared by every editor on the page. */
export class OocHolidayRegistryContext extends UmbContextBase implements OocHolidayRegistry {
    #client: OocHolidayRegistryClient;

    constructor(host: UmbControllerHost) {
        super(host, OOC_HOLIDAY_REGISTRY_CONTEXT);
        this.#client = new OocHolidayRegistryClient(createRegistrySend(this));
    }

    regions() {
        return this.#client.regions();
    }

    regionHolidays(path: string, from: string, to: string) {
        return this.#client.regionHolidays(path, from, to);
    }

    preview(request: OocHolidayPreviewRequest) {
        return this.#client.preview(request);
    }
}

export { OocHolidayRegistryContext as api };
