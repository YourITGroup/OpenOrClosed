using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.PropertyEditors.DeliveryApi;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.TimeZones;
using OpenOrClosed.Core.ViewModels;
using OpenOrClosed.Core.PropertyEditors;

namespace OpenOrClosed.Core.PropertyValueConverters;

public class SpecialHoursConverter(ILogger<SpecialHoursConverter>? logger = null) : PropertyValueConverterBase, IDeliveryApiPropertyValueConverter
{
    public override bool IsConverter(IPublishedPropertyType propertyType)
        => SpecialHoursPropertyEditor.EditorAlias == propertyType.EditorAlias;

    public override Type GetPropertyValueType(IPublishedPropertyType propertyType)
        => typeof(IEnumerable<SpecialDaysViewModel>);

    // "Remove old dates" is relative to today, so the converted value must not be cached -
    // a cached value goes stale as soon as the request crosses a day boundary.
    public override PropertyCacheLevel GetPropertyCacheLevel(IPublishedPropertyType propertyType)
        => PropertyCacheLevel.None;

    /// <summary>
    /// Deserializes the stored value. This is cached for the lifetime of the element, so it
    /// must stay free of anything time-dependent - see <see cref="ConvertIntermediateToObject"/>.
    /// </summary>
    public override object? ConvertSourceToIntermediate(IPublishedElement owner, IPublishedPropertyType propertyType, object? source, bool preview)
    {
        var sourceString = source?.ToString();
        if (string.IsNullOrWhiteSpace(sourceString))
        {
            return null;
        }

        return StoredValueJson.Deserialize<List<SpecialDaysViewModel>>(sourceString);
    }

    public override object? ConvertIntermediateToObject(IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel, object? inter, bool preview)
        => Anchor(owner, propertyType, inter);

    public PropertyCacheLevel GetDeliveryApiPropertyCacheLevel(IPublishedPropertyType propertyType)
        => GetPropertyCacheLevel(propertyType);

    public Type GetDeliveryApiPropertyValueType(IPublishedPropertyType propertyType)
        => GetPropertyValueType(propertyType);

    public object? ConvertIntermediateToDeliveryApiObject(IPublishedElement owner, IPublishedPropertyType propertyType, PropertyCacheLevel referenceCacheLevel, object? inter, bool preview, bool expanding)
        => Anchor(owner, propertyType, inter);

    private IEnumerable<SpecialDaysViewModel> Anchor(IPublishedElement owner, IPublishedPropertyType propertyType, object? inter)
    {
        var zone = HoursTimeZone.Resolve(owner, propertyType, logger);
        return AnchorToDates(inter as IEnumerable<SpecialDaysViewModel>, RemoveOldDates(propertyType), HoursDate.TodayIn(zone, DateTimeOffset.UtcNow), zone);
    }

    // TODO: There has to be a better way to get the configuration object...
    private static bool RemoveOldDates(IPublishedPropertyType propertyType)
    {
        var config = propertyType.DataType.ConfigurationAs<Dictionary<string, object>>();
        if (config?.TryGetValue(Core.Constants.PropertyEditors.PreValues.RemoveOldDates, out var value) != true)
        {
            return false;
        }

        // Toggles have been stored as booleans, as 1/0 and as "1"/"0" over the years, and an
        // unconverted System.Text.Json value can arrive here too - so never hard cast.
        return value switch
        {
            bool b => b,
            string s => s is "1" or "true" or "True",
            _ => value is not null && Convert.ToString(value) is "1" or "true" or "True",
        };
    }

    /// <summary>
    /// Moves each set of hours onto the date of the day it belongs to, dropping entries that have
    /// no date and, optionally, dates that have already passed, and returns them in ascending date order.
    /// </summary>
    /// <remarks>
    /// Always returns fresh instances - the intermediate value is shared and cached, so it must
    /// never be mutated here.
    /// </remarks>
    internal static IEnumerable<SpecialDaysViewModel> AnchorToDates(IEnumerable<SpecialDaysViewModel>? days, bool removeOldDates, DateTime today, ResolvedTimeZone? zone = null)
    {
        if (days is null)
        {
            return [];
        }

        // An entry with no date (never picked, or cleared) cannot be placed on a calendar. Its date
        // reads as default(DateTime), which would otherwise surface as 1 January of year 1.
        days = days.Where(day => day.Date != default);

        if (removeOldDates)
        {
            days = days.Where(day => day.Date.Date >= today);
        }

        // Stored in the order the editor added them, so order them here - OrderBy is stable, which
        // keeps same-day entries in their stored order, and it covers content saved before the
        // editor sorted its own list.
        return [.. days.OrderBy(day => day.Date.Date).Select(day => new SpecialDaysViewModel
        {
            Date = day.Date,
            TimeZone = zone?.Id,
            IsOpen = day.IsOpen,
            OpenComment = day.OpenComment,
            ClosedComment = day.ClosedComment,
            HasHours = day.HoursOfBusiness.Count > 0,
            HoursOfBusiness = [.. day.HoursOfBusiness.Select(hours => HoursDate.Place(day.Date.Date, hours, zone))],
        })];
    }
}
