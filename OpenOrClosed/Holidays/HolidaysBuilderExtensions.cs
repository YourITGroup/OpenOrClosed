using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Extensions;

namespace OpenOrClosed.Core.Holidays;

/// <summary>Registers the holiday calendar and the background refresh from the HolidayRules registry.</summary>
public static class HolidaysBuilderExtensions
{
    /// <summary>
    /// Adds the holiday services. <see cref="HolidaysComposer"/> calls this; a site that removes the
    /// composer can call it itself.
    /// </summary>
    public static IUmbracoBuilder AddOpenOrClosedHolidays(this IUmbracoBuilder builder)
    {
        builder.Services.AddOpenOrClosedHolidayServices(builder.Config);
        return builder;
    }

    internal static IServiceCollection AddOpenOrClosedHolidayServices(this IServiceCollection services, IConfiguration config)
    {
        // A second call (a site calling AddOpenOrClosedHolidays as well as the composer) adds nothing.
        if (services.Any(descriptor => descriptor.ServiceType == typeof(HolidayCacheDirectory)))
        {
            return services;
        }

        services.Configure<HolidaysSettings>(config.GetSection(HolidaysSettings.SectionName));

        services.AddSingleton(provider => new HolidayCacheDirectory(Path.Combine(
            provider.GetRequiredService<IHostEnvironment>().MapPathContentRoot(Umbraco.Cms.Core.Constants.SystemDirectories.Data),
            "OpenOrClosed",
            "Holidays")));
        services.AddSingleton<IHolidayCatalogProvider, HolidayCatalogProvider>();
        services.AddSingleton<HolidayDatesStore>();
        services.AddSingleton<RegionHolidaySource>();
        services.AddSingleton<HolidayRegionTracker>();
        // HolidayUsage is public (the converter's constructor takes it) but its constructor is not.
        services.AddSingleton(provider => new HolidayUsage(
            provider.GetRequiredService<HolidayCacheDirectory>(),
            provider.GetRequiredService<ILogger<HolidayUsage>>()));
        services.AddSingleton<IHolidayCalendar, HolidayCalendar>();

        services.AddHttpClient(HolidayRegistryRefresher.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.AddSingleton<HolidayRegistryRefresher>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddHostedService<HolidayRegistryRefreshService>();

        return services;
    }
}
