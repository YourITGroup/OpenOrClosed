using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.PropertyValueConverters;
using Umbraco.Cms.Core.Composing;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>The holiday services as a site gets them (#91).</summary>
public sealed class HolidaysCompositionTests : IDisposable
{
    private readonly TempCacheDirectory _temp = new();

    public void Dispose() => _temp.Dispose();

    private ServiceProvider Services()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OpenOrClosed:Holidays:Offline"] = "true" })
            .Build();
        var hosting = Substitute.For<IHostEnvironment>();
        hosting.ContentRootPath.Returns(_temp.Root);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(hosting);
        services.AddOpenOrClosedHolidayServices(config);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void Services_Resolve_AndConverterGetsTheCalendar()
    {
        using var provider = Services();

        provider.GetRequiredService<IHolidayCalendar>().Should().NotBeNull();
        provider.GetRequiredService<HolidayCacheDirectory>().Root.Should().StartWith(_temp.Root).And.EndWith(Path.Combine("OpenOrClosed", "Holidays"));
        provider.GetServices<IHostedService>().Should().ContainSingle(s => s is HolidayRegistryRefreshService);

        var converter = ActivatorUtilities.CreateInstance<HolidaysConverter>(provider);
        var projected = (HolidaySchedule)converter.ConvertIntermediateToObject(
            TestDoubles.PublishedElementStub.For(),
            TestDoubles.PropertyTypeStub.For(Core.PropertyEditors.HolidaysPropertyEditor.EditorAlias),
            Umbraco.Cms.Core.PropertyEditors.PropertyCacheLevel.None,
            new HolidaySchedule { Region = "AU/VIC" },
            false)!;

        projected.Upcoming.Should().NotBeEmpty();
    }

    [Fact]
    public void The_converter_records_what_it_reads()
    {
        using var provider = Services();
        var usage = provider.GetRequiredService<HolidayUsage>();
        var converter = ActivatorUtilities.CreateInstance<HolidaysConverter>(provider);

        converter.ConvertSourceToIntermediate(
            TestDoubles.PublishedElementStub.For(),
            TestDoubles.PropertyTypeStub.For(
                Core.PropertyEditors.HolidaysPropertyEditor.EditorAlias,
                new Dictionary<string, object> { ["defaultRegion"] = "AU" }),
            """{"holidays":[{"name":"x","rule":"easter"}]}""",
            false);

        usage.Snapshot().Regions.Should().BeTrue();
        usage.Snapshot().RuleKinds.Should().Equal("easter");
    }

    [Fact]
    public void An_empty_value_on_a_data_type_with_a_default_region_uses_regions()
    {
        using var provider = Services();
        var usage = provider.GetRequiredService<HolidayUsage>();
        var converter = ActivatorUtilities.CreateInstance<HolidaysConverter>(provider);

        converter.ConvertSourceToIntermediate(
            TestDoubles.PublishedElementStub.For(),
            TestDoubles.PropertyTypeStub.For(
                Core.PropertyEditors.HolidaysPropertyEditor.EditorAlias,
                new Dictionary<string, object> { ["defaultRegion"] = "AU" }),
            null,
            false);

        usage.Snapshot().Regions.Should().BeTrue();
    }

    [Fact]
    public void A_value_converted_for_preview_is_not_recorded()
    {
        using var provider = Services();
        var usage = provider.GetRequiredService<HolidayUsage>();
        var converter = ActivatorUtilities.CreateInstance<HolidaysConverter>(provider);

        var converted = converter.ConvertSourceToIntermediate(
            TestDoubles.PublishedElementStub.For(),
            TestDoubles.PropertyTypeStub.For(Core.PropertyEditors.HolidaysPropertyEditor.EditorAlias),
            """{"region":"AU","holidays":[{"name":"x","rule":"easter"}]}""",
            preview: true);

        converted.Should().NotBeNull();
        usage.Snapshot().Should().BeEquivalentTo(new HolidayUsageSnapshot(false, false, false, false, []));
    }

    [Fact]
    public void Composer_IsDiscoverable()
    {
        typeof(HolidaysComposer).IsPublic.Should().BeTrue();
        typeof(IComposer).IsAssignableFrom(typeof(HolidaysComposer)).Should().BeTrue();
    }
}
