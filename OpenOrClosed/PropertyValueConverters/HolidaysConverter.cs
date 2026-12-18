using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenOrClosed.Core.Extensions;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.TimeZones;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using Umbraco.Cms.Core.PublishedCache;

namespace OpenOrClosed.Core.PropertyValueConverters;

public class HolidaysConverter : PropertyValueConverterBase, IDeliveryApiPropertyValueConverter
{
    private readonly ILogger<HolidaysConverter>? logger;
    private readonly IHolidayCalendar? calendar;
    private readonly IVariationContextAccessor? variationContextAccessor;
    private readonly IDefaultCultureAccessor? defaultCultureAccessor;
    private readonly HolidayUsage? usage;

    /// <summary>Without a calendar: own fixed holidays only, and no <see cref="HolidaySchedule.Upcoming"/>.</summary>
    public HolidaysConverter(ILogger<HolidaysConverter>? logger = null)
        => this.logger = logger;

    /// <summary>
    /// The constructor Umbraco uses: region, rule and region-reference holidays are resolved. A
    /// service the container lacks is left null rather than failing the converter.
    /// </summary>
    [ActivatorUtilitiesConstructor]
    public HolidaysConverter(
        ILogger<HolidaysConverter>? logger,
        IHolidayCalendar? calendar = null,
        IVariationContextAccessor? variationContextAccessor = null,
        IDefaultCultureAccessor? defaultCultureAccessor = null,
        HolidayUsage? usage = null)
    {
        this.logger = logger;
        this.calendar = calendar;
        this.variationContextAccessor = variationContextAccessor;
        this.defaultCultureAccessor = defaultCultureAccessor;
        this.usage = usage;
    }

    public override bool IsConverter(IPublishedPropertyType propertyType)
        => HolidaysPropertyEditor.EditorAlias == propertyType.EditorAlias;

    public override Type GetPropertyValueType(IPublishedPropertyType propertyType)
        => typeof(HolidaySchedule);

    // Expiry is relative to today, so the converted value must not be cached - a cached value
    // goes stale as soon as a request crosses a day boundary.
    public override PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType)
        => PropertyCacheLevel.None;

    /// <summary>
    /// Deserializes the stored value. This is cached for the lifetime of the element, so it must
    /// stay free of anything time-dependent - see <see cref="Project"/>. Holiday dates are resolved
    /// there, never here. It is also where <see cref="HolidayUsage"/> learns which features the value
    /// uses: once per element, not on every request.
    /// </summary>
    public override object? ConvertSourceToIntermediate(
        IPublishedElement owner, IPublishedPropertyType propertyType, object? source, bool preview)
    {
        var sourceString = source?.ToString();

        var stored = string.IsNullOrWhiteSpace(sourceString)
            ? null
            : StoredValueJson.Deserialize<HolidaySchedule>(sourceString);

        // Telemetry counts what visitors see: a draft shown in preview isn't in use yet.
        if (!preview)
        {
            Record(stored, propertyType);
        }

        return stored;
    }

    // Telemetry must never cost a page its value.
    private void Record(HolidaySchedule? stored, IPublishedPropertyType propertyType)
    {
        if (usage is null)
        {
            return;
        }

        try
        {
            // An empty value still shows the data type's default region (see Project), so it counts.
            usage.Record(stored ?? new HolidaySchedule(), DataTypeConfig.Text(propertyType, Constants.PropertyEditors.PreValues.DefaultRegion));
        }
        catch (Exception exception)
        {
            logger?.LogDebug(exception, "Could not record which holiday features a value uses.");
        }
    }

    public override object? ConvertIntermediateToObject(
        IPublishedElement owner, IPublishedPropertyType propertyType,
        PropertyCacheLevel referenceCacheLevel, object? inter, bool preview)
        => ProjectInZone(owner, propertyType, inter);

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevel(IPublishedPropertyType propertyType)
        => GetPropertyCacheLevel(propertyType);

    public Type GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType)
        => GetPropertyValueType(propertyType);

    public object? ConvertIntermediateToDeliveryApiObject(
        IPublishedElement owner, IPublishedPropertyType propertyType,
        PropertyCacheLevel referenceCacheLevel, object? inter, bool preview, bool expanding)
        => ProjectInZone(owner, propertyType, inter);

    // One resolution per conversion, so "today" and the reported zone can never disagree.
    private HolidaySchedule ProjectInZone(IPublishedElement owner, IPublishedPropertyType propertyType, object? inter)
    {
        var zone = HoursTimeZone.Resolve(owner, propertyType, logger);

        return Project(
            inter as HolidaySchedule,
            RemoveExpired(propertyType),
            DateOnly.FromDateTime(HoursDate.TodayIn(zone, DateTimeOffset.UtcNow)),
            zone?.Id,
            calendar,
            calendar is null ? null : Languages(),
            logger,
            DataTypeConfig.Text(propertyType, Constants.PropertyEditors.PreValues.DefaultRegion));
    }

    // The request's culture first, then the site's default; the calendar falls back to each
    // country's own language after these.
    private IReadOnlyList<string> Languages()
        => HolidayNames.Languages(variationContextAccessor?.VariationContext?.Culture, defaultCultureAccessor?.DefaultCulture);

    private static bool RemoveExpired(IPublishedPropertyType propertyType)
        => DataTypeConfig.Toggle(
            propertyType, Constants.PropertyEditors.PreValues.RemoveExpiredHolidays, fallback: true);

    /// <summary>
    /// Projects the stored schedule into the converted value, optionally dropping holidays that
    /// have already finished, and with a calendar works out every holiday's dates.
    /// </summary>
    /// <remarks>
    /// Always returns fresh instances - the intermediate value is shared and cached, so it must
    /// never be mutated here. <paramref name="today"/> is a parameter so this is testable against
    /// fixed dates. With <paramref name="calendar"/>, the schedule is resolved once, from 1 January
    /// last year to 31 December next year: <see cref="HolidaySchedule.Resolved"/> gets the entries
    /// the matching code needs and <see cref="HolidaySchedule.Upcoming"/> those from today to a year
    /// ahead.
    /// <para>A value with no <c>region</c> of its own takes <paramref name="defaultRegion"/>, the data
    /// type's Default region; <c>""</c> is an explicit "no region" and is kept. The editor never
    /// writes the default into the value, so opening a document doesn't mark it changed.</para>
    /// </remarks>
    internal static HolidaySchedule Project(
        HolidaySchedule? stored,
        bool removeExpired,
        DateOnly today,
        string? timeZone = null,
        IHolidayCalendar? calendar = null,
        IReadOnlyList<string>? languages = null,
        ILogger? logger = null,
        string? defaultRegion = null)
    {
        var fallbackRegion = string.IsNullOrWhiteSpace(defaultRegion) ? null : defaultRegion.Trim();

        if (stored is null)
        {
            if (fallbackRegion is null)
            {
                return new HolidaySchedule { TimeZone = timeZone };
            }

            stored = new HolidaySchedule();
        }

        IEnumerable<Holiday> holidays = (stored.Holidays ?? []).Where(holiday => holiday is not null);

        if (removeExpired)
        {
            holidays = holidays.Where(holiday => !IsExpired(holiday, today));
        }

        var projected = new HolidaySchedule
        {
            TimeZone = timeZone,
            Region = stored.Region ?? fallbackRegion,
            RegionHolidays =
            [
                .. (stored.RegionHolidays ?? []).Where(entry => entry is not null).Select(entry => new RegionHolidayOverride
                {
                    Id = entry.Id,
                    Enabled = entry.Enabled,
                    Name = entry.Name,
                    DaysBefore = entry.DaysBefore,
                    DaysAfter = entry.DaysAfter,
                    HoursMode = entry.HoursMode,
                    Hours = Copy(entry.Hours),
                }),
            ],
            DefaultHours = Copy(stored.DefaultHours),
            Holidays =
            [
                // Start then name, matching the editor's sortHolidays - a consumer should not
                // see a different order than the person who typed them in.
                .. holidays
                    .OrderBy(holiday => holiday.Start)
                    .ThenBy(holiday => holiday.Name, StringComparer.CurrentCulture)
                    .Select(holiday => new Holiday
                    {
                        Name = holiday.Name,
                        Start = holiday.Start,
                        End = holiday.End,
                        RepeatYearly = holiday.RepeatYearly,
                        HoursMode = holiday.HoursMode,
                        Hours = Copy(holiday.Hours),
                        Rule = holiday.Rule,
                        RegionHoliday = holiday.RegionHoliday is { } reference
                            ? new RegionHolidayReference { Region = reference.Region, Id = reference.Id }
                            : null,
                        DaysBefore = holiday.DaysBefore,
                        DaysAfter = holiday.DaysAfter,
                    }),
            ],
        };

        return calendar is null ? projected : Resolve(projected, today, calendar, languages ?? [], logger);
    }

    private static HolidaySchedule Resolve(
        HolidaySchedule projected, DateOnly today, IHolidayCalendar calendar, IReadOnlyList<string> languages, ILogger? logger)
    {
        IReadOnlyList<ResolvedHoliday> resolved;
        try
        {
            resolved = calendar.Resolve(
                projected,
                new DateOnly(Math.Max(1, today.Year - 1), 1, 1),
                new DateOnly(Math.Min(9999, today.Year + 1), 12, 31),
                languages);
        }
        catch (Exception exception)
        {
            // A page must still render: without the calendar it has the own fixed holidays.
            logger?.LogError(exception, "Could not work out the holiday dates; only fixed holidays apply.");
            return projected;
        }

        var yearAhead = today.AddDays(365);
        return new HolidaySchedule
        {
            TimeZone = projected.TimeZone,
            Region = projected.Region,
            RegionHolidays = projected.RegionHolidays,
            DefaultHours = projected.DefaultHours,
            Holidays = projected.Holidays,
            Resolved = [.. resolved.Where(entry => !entry.IsFixed)],
            Upcoming = [.. resolved.Where(entry => entry.End >= today && entry.Start <= yearAhead).OrderBy(entry => entry.Start)],
        };
    }

    /// <summary>
    /// A repeating holiday never expires, because it recurs; nor do rule and region-reference
    /// holidays, whose stored dates mean nothing.
    /// </summary>
    private static bool IsExpired(Holiday holiday, DateOnly today)
        => HolidayMatching.IsFixed(holiday) && !holiday.RepeatYearly && holiday.End < today;

    private static IReadOnlyList<HoursRange> Copy(IReadOnlyList<HoursRange>? ranges)
        =>
        [
            .. (ranges ?? []).OrderBy(range => range.Start).Select(range => new HoursRange
            {
                Start = range.Start,
                End = range.End,
                Label = range.Label,
                ByAppointmentOnly = range.ByAppointmentOnly,
            }),
        ];
}
