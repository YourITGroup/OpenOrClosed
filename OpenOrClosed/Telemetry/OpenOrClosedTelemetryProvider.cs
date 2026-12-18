using System.Reflection;
using Microsoft.Extensions.Options;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.PropertyEditors;
using OpenOrClosed.Core.PropertyValueConverters;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Services;
using YourITGroup.PackageTelemetry;
using YourITGroup.PackageTelemetry.Contract;
using PreValues = OpenOrClosed.Core.Constants.PropertyEditors.PreValues;
using TelemetryLevel = YourITGroup.PackageTelemetry.Contract.TelemetryLevel;

namespace OpenOrClosed.Core.Telemetry;

/// <summary>
/// OpenOrClosed's part of the daily package telemetry report: which of its editors and holiday features a
/// site uses. It reads data types, settings and what the Holidays converter has recorded; it never reads
/// content, and never sends a URL, a name or a region below the country. The keys are listed in the
/// README's Telemetry section; a key keeps its meaning and its type for good.
/// </summary>
internal sealed class OpenOrClosedTelemetryProvider(
    IDataTypeService dataTypes,
    IOptionsMonitor<HolidaysSettings> holidays,
    HolidayUsage usage,
    HolidayRegionTracker regions) : IPackageTelemetryProvider
{
    // The contract's longest list.
    private const int MaxCountries = 100;

    private static readonly (string Key, string EditorAlias)[] Editors =
    [
        ("editors.standardHours", StandardHoursPropertyEditor.EditorAlias),
        ("editors.specialHours", SpecialHoursPropertyEditor.EditorAlias),
        ("editors.weeklyHours", WeeklyHoursPropertyEditor.EditorAlias),
        ("editors.holidays", HolidaysPropertyEditor.EditorAlias),
        ("editors.timeZone", TimeZonePropertyEditor.EditorAlias),
    ];

    private static readonly Uri DefaultRegistry = new HolidaysSettings().RegistryBase;

    public string PackageId => "OpenOrClosed";

    // SourceLink appends the commit to the informational version (17.6.0+3f2a…); the report wants the version.
    public string PackageVersion { get; } = Version();

    public async Task<IReadOnlyList<TelemetryFeature>> GetFeaturesAsync(CancellationToken cancellationToken)
    {
        var found = (await dataTypes.GetByEditorAliasAsync([.. Editors.Select(e => e.EditorAlias)])).ToList();
        var settings = holidays.CurrentValue;
        var recorded = usage.Snapshot();

        var features = new List<TelemetryFeature>();
        foreach (var (key, editorAlias) in Editors)
        {
            features.Add(Basic(key, found.Count(d => d.EditorAlias == editorAlias)));
        }

        features.Add(Basic("timezones.configured", found.Any(d =>
            Setting(d, PreValues.TimeZone) is not null || Setting(d, PreValues.TimeZoneProperty) is not null)));
        features.Add(Basic("holidays.source", settings.Source.ToString()));
        features.Add(Basic("holidays.customRegistry", !SameRegistry(settings)));
        features.Add(Basic("holidays.defaultRegion", found.Count(d =>
            d.EditorAlias == HolidaysPropertyEditor.EditorAlias && Setting(d, PreValues.DefaultRegion) is not null)));
        features.Add(Basic("holidays.regions", recorded.Regions));
        features.Add(Basic("holidays.overrides", recorded.Overrides));
        features.Add(Basic("holidays.regionReferences", recorded.RegionReferences));
        features.Add(Basic("holidays.extraDays", recorded.ExtraDays));
        features.Add(Basic("holidays.ruleKinds", TelemetryValue.Of(recorded.RuleKinds)));
        features.Add(new TelemetryFeature("holidays.countries", TelemetryValue.Of(Countries()), TelemetryLevel.Detailed));
        return features;
    }

    private static TelemetryFeature Basic(string key, TelemetryValue value) => new(key, value, TelemetryLevel.Basic);

    private static string? Setting(IDataType dataType, string alias) => DataTypeConfig.Text(dataType.ConfigurationData, alias);

    private static bool SameRegistry(HolidaysSettings settings)
    {
        try
        {
            return settings.RegistryBase == DefaultRegistry;
        }
        catch (UriFormatException)
        {
            // An address the calendar can't use is still not ours.
            return false;
        }
    }

    /// <summary>
    /// The country part of each region in use (<c>AU</c> from <c>AU/VIC</c>), never the state or region.
    /// Only two-letter codes go: a value can hold any text, and anything else could name someone.
    /// </summary>
    private List<string> Countries() =>
    [
        .. regions.Regions
            .Select(path => path.Split('/')[0].Trim())
            .Where(IsCountryCode)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Take(MaxCountries),
    ];

    private static bool IsCountryCode(string text) => text.Length == 2 && text.All(char.IsAsciiLetterUpper);

    private static string Version()
    {
        var assembly = typeof(OpenOrClosedTelemetryProvider).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}
