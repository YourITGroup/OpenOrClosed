using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.Serialization;
using OpenOrClosed.Core.Telemetry;
using OpenOrClosed.Tests.Holidays;
using OpenOrClosed.Tests.TestDoubles;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using YourITGroup.PackageTelemetry;
using YourITGroup.PackageTelemetry.Contract;
using TelemetryLevel = YourITGroup.PackageTelemetry.Contract.TelemetryLevel;

namespace OpenOrClosed.Tests.Telemetry;

/// <summary>What OpenOrClosed adds to the daily telemetry report.</summary>
public sealed class OpenOrClosedTelemetryProviderTests : IDisposable
{
    private static readonly string[] EditorAliases =
    [
        StandardHoursPropertyEditor.EditorAlias,
        SpecialHoursPropertyEditor.EditorAlias,
        WeeklyHoursPropertyEditor.EditorAlias,
        HolidaysPropertyEditor.EditorAlias,
        TimeZonePropertyEditor.EditorAlias,
    ];

    private readonly TempCacheDirectory _temp = new();
    private readonly List<IDataType> _dataTypes = [];
    private readonly IDataTypeService _dataTypeService = Substitute.For<IDataTypeService>();
    private readonly TestOptionsMonitor<HolidaysSettings> _settings = new(new HolidaysSettings());
    private readonly HolidayUsage _usage;
    private readonly HolidayRegionTracker _regions;

    public OpenOrClosedTelemetryProviderTests()
    {
        _regions = new HolidayRegionTracker(_temp.Cache, NullLogger<HolidayRegionTracker>.Instance);
        _usage = new HolidayUsage(_temp.Cache, NullLogger<HolidayUsage>.Instance);
        _dataTypeService.GetByEditorAliasAsync(Arg.Any<string[]>())
            .Returns(call => Task.FromResult<IEnumerable<IDataType>>(
                _dataTypes.Where(d => call.Arg<string[]>().Contains(d.EditorAlias)).ToList()));
    }

    public void Dispose() => _temp.Dispose();

    private OpenOrClosedTelemetryProvider Provider() => new(_dataTypeService, _settings, _usage, _regions);

    private void AddDataType(string editorAlias, Dictionary<string, object>? configuration = null)
    {
        var dataType = Substitute.For<IDataType>();
        dataType.EditorAlias.Returns(editorAlias);
        dataType.ConfigurationData.Returns(configuration ?? []);
        _dataTypes.Add(dataType);
    }

    private async Task<IReadOnlyList<TelemetryFeature>> Features() => await Provider().GetFeaturesAsync(default);

    private async Task<TelemetryValue> Feature(string key) => (await Features()).Single(f => f.Key == key).Value;

    private static TelemetryFeature Basic(string key, TelemetryValue value) => new(key, value, TelemetryLevel.Basic);

    private void RecordValue(string json, string? defaultRegion = null) =>
        _usage.Record(StoredValueJson.Deserialize<HolidaySchedule>(json), defaultRegion);

    [Fact]
    public void Reports_the_packages_id_and_a_plain_version()
    {
        var provider = Provider();

        provider.PackageId.Should().Be("OpenOrClosed");
        provider.PackageVersion.Should().NotBeNullOrWhiteSpace().And.NotContain("+");
        provider.PackageVersion.Should().MatchRegex(@"^\d+\.\d+\.\d+");
    }

    [Fact]
    public async Task With_nothing_configured_every_key_is_sent_with_its_zero_value()
    {
        (await Features()).Should().Equal(
            Basic("editors.standardHours", 0),
            Basic("editors.specialHours", 0),
            Basic("editors.weeklyHours", 0),
            Basic("editors.holidays", 0),
            Basic("editors.timeZone", 0),
            Basic("timezones.configured", false),
            Basic("holidays.source", "Rules"),
            Basic("holidays.customRegistry", false),
            Basic("holidays.defaultRegion", 0),
            Basic("holidays.regions", false),
            Basic("holidays.overrides", false),
            Basic("holidays.regionReferences", false),
            Basic("holidays.extraDays", false),
            Basic("holidays.ruleKinds", Array.Empty<string>()),
            new TelemetryFeature("holidays.countries", Array.Empty<string>(), TelemetryLevel.Detailed));
    }

    [Fact]
    public async Task Asks_for_the_five_editors_in_one_call()
    {
        await Features();

        await _dataTypeService.Received(1).GetByEditorAliasAsync(Arg.Is<string[]>(a => a.Order().SequenceEqual(EditorAliases.Order())));
    }

    [Fact]
    public async Task Counts_data_types_per_editor()
    {
        AddDataType(StandardHoursPropertyEditor.EditorAlias);
        AddDataType(StandardHoursPropertyEditor.EditorAlias);
        AddDataType(HolidaysPropertyEditor.EditorAlias);

        (await Feature("editors.standardHours")).Should().Be(TelemetryValue.Of(2));
        (await Feature("editors.holidays")).Should().Be(TelemetryValue.Of(1));
        (await Feature("editors.weeklyHours")).Should().Be(TelemetryValue.Of(0));
    }

    [Fact]
    public async Task A_zone_or_zone_property_on_any_data_type_counts_as_time_zones_configured()
    {
        AddDataType(StandardHoursPropertyEditor.EditorAlias, new() { ["timeZone"] = " " });
        (await Feature("timezones.configured")).Should().Be(TelemetryValue.Of(false));

        AddDataType(WeeklyHoursPropertyEditor.EditorAlias, new() { ["timeZoneProperty"] = "zone" });
        (await Feature("timezones.configured")).Should().Be(TelemetryValue.Of(true));

        _dataTypes.Clear();
        AddDataType(SpecialHoursPropertyEditor.EditorAlias, new() { ["timeZone"] = "Australia/Sydney" });
        (await Feature("timezones.configured")).Should().Be(TelemetryValue.Of(true));
    }

    [Fact]
    public async Task Configuration_values_stored_as_json_elements_count()
    {
        AddDataType(HolidaysPropertyEditor.EditorAlias, new() { ["defaultRegion"] = JsonSerializer.SerializeToElement("AU") });
        AddDataType(StandardHoursPropertyEditor.EditorAlias, new() { ["timeZone"] = JsonSerializer.SerializeToElement("Europe/Paris") });

        (await Feature("holidays.defaultRegion")).Should().Be(TelemetryValue.Of(1));
        (await Feature("timezones.configured")).Should().Be(TelemetryValue.Of(true));
    }

    [Fact]
    public async Task Counts_holidays_data_types_with_a_default_region()
    {
        AddDataType(HolidaysPropertyEditor.EditorAlias, new() { ["defaultRegion"] = "AU/VIC" });
        AddDataType(HolidaysPropertyEditor.EditorAlias, new() { ["defaultRegion"] = "" });
        AddDataType(HolidaysPropertyEditor.EditorAlias);
        AddDataType(StandardHoursPropertyEditor.EditorAlias, new() { ["defaultRegion"] = "AU" });

        (await Feature("holidays.defaultRegion")).Should().Be(TelemetryValue.Of(1));
    }

    [Fact]
    public async Task Reports_the_source_and_whether_the_registry_is_custom_never_the_url()
    {
        _settings.CurrentValue = new HolidaysSettings { Source = HolidayDataSource.Dates, RegistryUrl = "https://example.org/fork" };

        var features = await Features();

        features.Single(f => f.Key == "holidays.source").Value.Should().Be(TelemetryValue.Of("Dates"));
        features.Single(f => f.Key == "holidays.customRegistry").Value.Should().Be(TelemetryValue.Of(true));
        string.Join("|", features.Select(f => f.Value.ToString())).Should().NotContain("example.org");

        _settings.CurrentValue = new HolidaysSettings { RegistryUrl = "https://youritgroup.github.io/HolidayRules" };
        (await Feature("holidays.customRegistry")).Should().Be(TelemetryValue.Of(false));
    }

    [Fact]
    public async Task Reports_what_the_converter_recorded()
    {
        RecordValue("""{"region":"AU","regionHolidays":[{"id":"x","daysAfter":1}]}""");
        RecordValue("""{"holidays":[{"name":"a","regionHoliday":{"region":"AU","id":"y"}},{"name":"b","rule":"easter"},{"name":"c","rule":"12-25"}]}""");

        var features = await Features();

        features.Where(f => f.Key is "holidays.regions" or "holidays.overrides" or "holidays.regionReferences" or "holidays.extraDays")
            .Should().OnlyContain(f => f.Value.Equals(TelemetryValue.Of(true))).And.HaveCount(4);
        features.Single(f => f.Key == "holidays.ruleKinds").Value.Should().Be(TelemetryValue.Of(["date", "easter"]));
    }

    [Fact]
    public async Task Countries_are_the_country_part_only_and_detailed()
    {
        foreach (var region in new[] { "AU/VIC", "AU", "CN", "nz/auk" })
        {
            _regions.Record(region);
        }

        var countries = (await Features()).Single(f => f.Key == "holidays.countries");

        countries.Should().Be(new TelemetryFeature("holidays.countries", new[] { "AU", "CN", "NZ" }, TelemetryLevel.Detailed));
        string.Join("|", countries.Value.AsList()).Should().NotContain("VIC").And.NotContain("AUK");
    }

    [Fact]
    public async Task Countries_are_capped_at_100()
    {
        for (var n = 0; n < 150; n++)
        {
            _regions.Record($"{TwoLetters(n)}/X");
        }

        (await Feature("holidays.countries")).AsList().Should().HaveCount(100).And.BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task Countries_are_only_two_letter_codes()
    {
        _regions.Record("AU/VIC");
        _regions.Record("ACMEFOODS/HQ");
        _regions.Record(new string('Z', 120) + "/X");
        _regions.Record("A1/X");

        (await Feature("holidays.countries")).AsList().Should().Equal("AU");
    }

    private static string TwoLetters(int n) => $"{(char)('A' + n / 26)}{(char)('A' + n % 26)}";

    [Fact]
    public async Task Every_feature_passes_the_contract()
    {
        AddDataType(HolidaysPropertyEditor.EditorAlias, new() { ["defaultRegion"] = "AU", ["timeZone"] = "Australia/Sydney" });
        _settings.CurrentValue = new HolidaysSettings { Source = HolidayDataSource.Dates, RegistryUrl = "https://example.org/" };
        RecordValue("""{"region":"AU","regionHolidays":[{"id":"x","daysAfter":1}],"holidays":[{"name":"a","regionHoliday":{"region":"AU","id":"y"}},{"name":"b","rule":"easter P2D"}]}""");
        for (var n = 0; n < 150; n++)
        {
            _regions.Record(TwoLetters(n));
        }

        var features = await Features();

        features.Should().HaveCountLessThanOrEqualTo(ContractLimits.MaxFeaturesPerPackage);
        features.Select(f => f.Key).Should().OnlyHaveUniqueItems();
        foreach (var feature in features)
        {
            ContractValidation.ValidateKey(feature.Key).Should().BeNull(feature.Key);
            ContractValidation.ValidateValue(feature.Value).Should().BeNull(feature.Key);
        }
    }

    [Fact]
    public void The_composer_is_discoverable_and_the_provider_resolves()
    {
        typeof(TelemetryComposer).IsPublic.Should().BeTrue();
        typeof(IComposer).IsAssignableFrom(typeof(TelemetryComposer)).Should().BeTrue();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(_temp.Cache);
        services.AddSingleton<HolidayRegionTracker>();
        services.AddSingleton(provider => new HolidayUsage(provider.GetRequiredService<HolidayCacheDirectory>(), provider.GetRequiredService<ILogger<HolidayUsage>>()));
        services.AddSingleton<Microsoft.Extensions.Options.IOptionsMonitor<HolidaysSettings>>(_settings);
        services.AddSingleton(_dataTypeService);
        using var provider = services.BuildServiceProvider();

        ActivatorUtilities.CreateInstance<OpenOrClosedTelemetryProvider>(provider).PackageId.Should().Be("OpenOrClosed");
    }
}
