using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;

namespace OpenOrClosed.Core.Holidays;

/// <summary>Adds the holiday calendar to every site that installs OpenOrClosed.</summary>
public sealed class HolidaysComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder) => builder.AddOpenOrClosedHolidays();
}
