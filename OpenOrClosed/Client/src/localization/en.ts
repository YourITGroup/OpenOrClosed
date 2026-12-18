/**
 * The only place English lives. Keys are referenced as `openOrClosed_<key>`.
 *
 * Built-in Umbraco keys are used instead of duplicating them here: general_name,
 * general_cancel, general_remove, general_label, general_yes, general_no,
 * general_default, general_all, general_actions, and buttons_save (there is no general_save).
 */
export default {
    openOrClosed: {
        // Property editor manifests
        weeklyHoursLabel: 'Weekly Hours',
        holidaysLabel: 'Holidays',
        presetHoursLabel: 'Preset Hours',
        holidayRegionLabel: 'Holiday Region',
        timeZoneLabel: 'Time Zone',
        timeZoneNotAllowed: 'not allowed',

        // Zone line above an hours editor
        timeZoneLine: (zone: string, offset: string, property: string) => `Times are in ${zone} (${offset}) · from "${property}"`,
        timeZoneLineDataType: (zone: string, offset: string) => `Times are in ${zone} (${offset}) · from data type`,
        timeZoneNoteEmpty: (property: string) => `"${property}" is empty`,
        timeZoneNoteMissing: (property: string) => `"${property}" isn't on this element`,
        timeZoneNoteInvalid: (property: string) => `"${property}" isn't a recognised time zone`,
        timeZoneWarningMissing: (property: string) => `No property "${property}" here, and no data type time zone to fall back on`,
        timeZoneWarningVariant: (property: string) => `"${property}" varies by culture - make it invariant`,

        // Data type settings
        settingTimeFormat: 'Time Format',
        settingTimeFormatDescription: '12/24 hour clock',
        settingDefaultOpen: 'Default Open Time',
        settingDefaultOpenDescription:
            'Start time for a newly added set of hours — defaults to 09:00',
        settingDefaultClose: 'Default Close Time',
        settingDefaultCloseDescription:
            'End time for a newly added set of hours — defaults to 17:00',
        settingAppointmentOnly: 'Enable Appointment Only?',
        settingAppointmentOnlyDescription: 'Show the appointment only option for a set of hours',
        settingRemoveExpired: 'Remove Expired Holidays?',
        settingRemoveExpiredDescription:
            'Hide finished holidays from the converted value and the Delivery API. They stay visible in this editor so a mistyped date can still be corrected.',
        settingPresetHours: 'Preset Hours',
        settingPresetHoursDescription:
            'Blocks of hours you can add to a day in one click. On Holidays this is a pattern held in the data type — not the Default holiday hours this node falls back to. Leave it empty to add hours one block at a time.',
        settingDefaultRegion: 'Default Region',
        settingDefaultRegionDescription:
            "The region a new value starts with, so editors on a single-country site needn't choose. Editors can change it per value.",

        // Region picker
        regionCountry: 'Country',
        regionState: 'State or region',
        regionSubregion: 'Region',
        regionWhole: (name: string) => `All of ${name}`,
        regionNone: 'No region',
        regionUnknown: (path: string) => `${path} (not in the holiday data)`,
        // Public holidays section
        publicHolidays: 'Public holidays',
        pickRegionHint: 'Pick a region to add its public holidays.',
        regionFromDataType: "The data type's default region",
        columnHoliday: 'Holiday',
        columnNext: 'Next',
        columnObserve: 'Observe',
        normalHours: 'Normal hours',
        substituteSuffix: '(substitute)',
        showOtherObservances: 'Show other observances',
        hideOtherObservances: 'Hide other observances',
        observeAction: (name: string) => `Observe ${name}`,
        editRegionHolidayAction: (name: string) => `Edit hours for ${name}`,
        noRegionHolidays: 'No public holidays in the next year.',
        savedOverrides: 'Saved changes to this region:',
        overrideObserved: (id: string) => `${id}: observed`,
        overrideNotObserved: (id: string) => `${id}: not observed`,
        overrideChanged: (id: string) => `${id}: hours or days changed`,
        // Holiday dialog: extra days and the date preview
        fieldDates: 'Dates',
        datesFixed: 'Fixed dates',
        datesRule: 'A rule',
        datesRegionHoliday: 'A public holiday',
        regionHolidayPick: 'Holiday',
        ruleKind: 'Repeats',
        ruleKindDate: 'Same date each year',
        ruleKindEaster: 'Days around Easter',
        ruleKindWeekday: 'Weekday of a month',
        ruleKindEveryWeeks: 'Every N weeks',
        ruleMonth: 'Month',
        ruleDay: 'Day',
        ruleEasterOffset: 'Days from Easter Sunday',
        ruleEasterOffsetHint: 'Negative numbers are before Easter: -2 is Good Friday.',
        ruleWhich: 'Which',
        ruleWeekday: 'Weekday',
        ruleIn: 'Of',
        ruleEveryMonth: 'Every month',
        ruleOrdinal1: '1st',
        ruleOrdinal2: '2nd',
        ruleOrdinal3: '3rd',
        ruleOrdinal4: '4th',
        ruleOrdinal5: '5th',
        ruleLast: 'Last',
        ruleWeeks: 'Every how many weeks',
        ruleSince: 'Starting on',
        ruleCustom: (rule: string) =>
            `This holiday uses a rule this dialog can't show: ${rule}. It is kept unless you choose a kind above.`,
        regionModeHint: 'Dates come from the public holiday list. You can add extra days and set the hours.',
        daysBefore: 'Extra days before',
        daysAfter: 'Extra days after',
        extraDays: (before: number, after: number) => {
            const days = (n: number) => `${n} ${n === 1 ? 'day' : 'days'}`;
            return [before ? `${days(before)} before` : '', after ? `${days(after)} after` : '']
                .filter(Boolean)
                .join(', ');
        },
        previewHeading: 'Next dates',
        previewNone: 'No dates in the next three years.',
        previewInvalid: (reason: string) => `This rule can't be worked out: ${reason}`,
        previewUnsupported: (reason: string) => `The installed HolidayRules engine doesn't support this rule yet: ${reason}`,
        regionHolidayMissing:
            "This holiday is no longer in that region's list, so it has no dates. It is kept in case it returns.",
        registryUnavailable: "Public holiday data couldn't be loaded. What is saved is shown; try again later.",

        settingTimeZones: 'Time zones',
        settingTimeZonesDescription: 'The time zones an editor can choose from. Leave on all to offer every zone.',
        settingTimeZone: 'Time zone',
        settingTimeZoneDescription:
            'The time zone these hours are in. Used when the property below is not set, is empty, or is not on the page.',
        settingTimeZoneProperty: 'Time zone property',
        settingTimeZonePropertyDescription:
            'Alias of a property on the same page or block that holds the time zone - for example a Time Zone picker. Must not vary by culture.',

        // Holidays editor
        defaultHolidayHours: 'Default holiday hours',
        noHolidaysYet: 'No holidays yet.',
        addHoliday: 'Add holiday',
        removeExpired: 'Remove expired',
        columnDates: 'Dates',
        columnYearly: 'Repeats',
        repeatsDate: (day: number, month: string) => `Every year on ${day} ${month}`,
        repeatsEasterSunday: 'Easter Sunday',
        repeatsEaster: (offset: number) => {
            const days = Math.abs(offset);
            return `${days} ${days === 1 ? 'day' : 'days'} ${offset < 0 ? 'before' : 'after'} Easter`;
        },
        repeatsWeekday: (which: string, weekday: string, month: string) => `${which} ${weekday} of ${month}`,
        repeatsOrdinal1: 'First',
        repeatsOrdinal2: 'Second',
        repeatsOrdinal3: 'Third',
        repeatsOrdinal4: 'Fourth',
        repeatsOrdinal5: 'Fifth',
        repeatsLast: 'Last',
        repeatsEveryMonth: 'every month',
        repeatsEveryWeeks: (weeks: number, since: string) =>
            weeks === 1 ? `Every week from ${since}` : `Every ${weeks} weeks from ${since}`,
        repeatsRule: (rule: string) => `Rule: ${rule}`,
        repeatsFromRegion: (name: string) => `From ${name}'s public holidays`,
        columnHours: 'Hours',
        expiredSuffix: '(Expired)',
        hoursClosed: 'Closed',
        hoursCustom: 'Custom',
        openHolidayAction: (name: string) => `Edit ${name || 'holiday'}`,

        // Holiday modal
        holiday: 'Holiday',
        fieldHours: 'Hours',
        startsOn: 'Starts on',
        endsOn: 'Ends on',
        repeatYearly: 'Repeat yearly',
        repeatYearlyHint: 'A repeating holiday never expires.',
        defaultHoursHint: (hours: string) => `Uses the default holiday hours: ${hours}.`,
        defaultHoursEmptyHint: 'No default holiday hours are set, so this holiday is closed.',

        // Range modal
        editHours: 'Edit hours',
        startsAt: 'Starts at',
        endsAt: 'Ends at',
        allDay: 'All day',
        labelOptional: '(optional)',
        byAppointmentOnly: 'By appointment only',

        // Copy targets modal
        copyHoursFrom: (source: string) => `Copy hours from ${source}`,
        copyTargetsHint: 'Choose where to copy them. Anything already there is replaced.',
        copyTargetsOccupied: 'has hours, will be replaced',
        copyTargetsEmpty: 'There is nowhere else to copy these hours to.',
        copyHoursAction: 'Copy hours',
        copyHoursTo: 'Copy hours to…',
        clearHours: 'Clear hours',
        dayActions: (day: string) => `Actions for ${day}`,
        groupWeekdays: 'Weekdays',
        groupWeekend: 'Weekend',
        duplicateHoliday: 'Duplicate',
        // A bare word only because duplicateHoliday builds a parenthetical around it and, being
        // DOM-free, cannot localise for itself.
        copyWord: 'copy',
        holidayActions: (name: string) => `Actions for ${name || 'holiday'}`,

        // Timeline accessible names
        byAppointmentOnlyShort: 'by appointment only',
        addPresetHours: (hours: string) => `Add ${hours}`,

        // Validation — one key per error code
        errorNameRequired: 'A name is required',
        errorStartDateInvalid: 'A valid start date is required',
        errorEndDateInvalid: 'A valid end date is required',
        errorEndBeforeStart: 'The end date must be on or after the start date',
        errorCustomNeedsHours: 'Custom hours need at least one set of hours',
        errorRuleIncomplete: 'Finish the rule: every field is needed.',
        errorRegionHolidayRequired: 'Choose a region and one of its holidays.',
        errorOutsideDay: 'Hours must fall within the day.',
        errorEndNotAfterStart: 'The end time must be after the start time.',
        errorTooShort: (minutes: number) => `Hours must be at least ${minutes} minutes long.`,
        errorOverlaps: 'These hours overlap another set on the same day.',
    },
};
