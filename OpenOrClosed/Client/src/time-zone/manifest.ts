export const manifests: Array<UmbExtensionManifest> = [
    {
        type: 'propertyEditorUi',
        alias: 'OpenOrClosed.PropertyEditorUi.TimeZone',
        name: 'Time Zone Property Editor UI',
        element: () => import('./ooc-property-editor-ui-time-zone.element.js'),
        meta: {
            label: '#openOrClosed_timeZoneLabel',
            icon: 'icon-globe',
            group: 'pickers',
            propertyEditorSchemaAlias: 'OpenOrClosed.TimeZone',
            settings: {
                properties: [
                    {
                        alias: 'timeZones',
                        label: '#openOrClosed_settingTimeZones',
                        description: '{#openOrClosed_settingTimeZonesDescription}',
                        propertyEditorUiAlias: 'Umb.PropertyEditorUi.TimeZonePicker',
                    },
                ],
                defaultData: [{ alias: 'timeZones', value: { mode: 'all', timeZones: [] } }],
            },
        },
    },
];
