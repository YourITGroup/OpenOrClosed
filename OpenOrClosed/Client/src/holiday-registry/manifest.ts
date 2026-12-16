export const manifests: Array<UmbExtensionManifest> = [
    {
        type: 'globalContext',
        alias: 'OpenOrClosed.GlobalContext.HolidayRegistry',
        name: 'Open Or Closed Holiday Registry',
        api: () => import('./holiday-registry.context.js'),
    },
];
