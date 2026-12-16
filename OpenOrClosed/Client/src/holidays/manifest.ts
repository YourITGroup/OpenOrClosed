export const manifests: Array<UmbExtensionManifest> = [
    {
        type: 'propertyEditorUi',
        alias: 'OpenOrClosed.PropertyEditorUi.Holidays',
        name: 'Holidays Property Editor UI',
        element: () => import('./ooc-holidays.element.js'),
        meta: {
            label: '#openOrClosed_holidaysLabel',
            icon: 'icon-calendar',
            group: 'richContent',
            propertyEditorSchemaAlias: 'OpenOrClosed.Holidays',
            settings: {
                properties: [
                    {
                        alias: 'removeExpiredHolidays',
                        label: '#openOrClosed_settingRemoveExpired',
                        description: '{#openOrClosed_settingRemoveExpiredDescription}',
                        propertyEditorUiAlias: 'Umb.PropertyEditorUi.Toggle',
                    },
                    {
                        alias: 'time_24hr',
                        label: '#openOrClosed_settingTimeFormat',
                        description: '{#openOrClosed_settingTimeFormatDescription}',
                        propertyEditorUiAlias: 'Umb.PropertyEditorUi.Toggle',
                    },
                    {
                        alias: 'showAppointmentOnly',
                        label: '#openOrClosed_settingAppointmentOnly',
                        description: '{#openOrClosed_settingAppointmentOnlyDescription}',
                        propertyEditorUiAlias: 'Umb.PropertyEditorUi.Toggle',
                    },
                    {
                        alias: 'presetHours',
                        label: '#openOrClosed_settingPresetHours',
                        description: '{#openOrClosed_settingPresetHoursDescription}',
                        propertyEditorUiAlias: 'OpenOrClosed.PropertyEditorUi.PresetHours',
                    },
                    {
                        alias: 'defaultRegion',
                        label: '#openOrClosed_settingDefaultRegion',
                        description: '{#openOrClosed_settingDefaultRegionDescription}',
                        propertyEditorUiAlias: 'OpenOrClosed.PropertyEditorUi.HolidayRegion',
                    },
                    {
                        alias: 'timeZone',
                        label: '#openOrClosed_settingTimeZone',
                        description: '{#openOrClosed_settingTimeZoneDescription}',
                        propertyEditorUiAlias: 'OpenOrClosed.PropertyEditorUi.TimeZone',
                    },
                    {
                        alias: 'timeZoneProperty',
                        label: '#openOrClosed_settingTimeZoneProperty',
                        description: '{#openOrClosed_settingTimeZonePropertyDescription}',
                        propertyEditorUiAlias: 'Umb.PropertyEditorUi.TextBox',
                    },
                ],
                defaultData: [
                    { alias: 'removeExpiredHolidays', value: true },
                    { alias: 'time_24hr', value: true },
                    { alias: 'showAppointmentOnly', value: false },
                    { alias: 'presetHours', value: [] },
                ],
            },
        },
    },
    {
        // Settings only: the Default region of a Holidays data type.
        type: 'propertyEditorUi',
        alias: 'OpenOrClosed.PropertyEditorUi.HolidayRegion',
        name: 'Holiday Region Property Editor UI',
        element: () => import('./ooc-property-editor-ui-holiday-region.element.js'),
        meta: {
            label: '#openOrClosed_holidayRegionLabel',
            icon: 'icon-globe',
            group: 'common',
        },
    },
    {
        type: 'modal',
        alias: 'OpenOrClosed.Modal.Holiday',
        name: 'Open Or Closed Holiday Modal',
        element: () => import('./ooc-holiday-modal.element.js'),
    },
];
