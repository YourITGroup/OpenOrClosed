namespace OpenOrClosed.Core.Holidays;

/// <summary>Where the holiday calendar takes region holidays' dates from.</summary>
public enum HolidayDataSource
{
    /// <summary>Work the dates out locally with the HolidayRules engine from the rule files.</summary>
    Rules,

    /// <summary>
    /// Use the registry's published dates files. A date outside a file's window, or a region with no
    /// file, falls back to <see cref="Rules"/>.
    /// </summary>
    Dates,
}

/// <summary>Site-wide holiday settings, bound from <c>appsettings.json</c> → <c>OpenOrClosed:Holidays</c>.</summary>
public sealed class HolidaysSettings
{
    /// <summary>The configuration section these settings are bound from.</summary>
    public const string SectionName = "OpenOrClosed:Holidays";

    /// <summary>Where region holidays' dates come from. Defaults to <see cref="HolidayDataSource.Rules"/>.</summary>
    public HolidayDataSource Source { get; set; } = HolidayDataSource.Rules;

    /// <summary>The registry to fetch from. A site can point at its own fork.</summary>
    public string RegistryUrl { get; set; } = "https://youritgroup.github.io/HolidayRules/";

    /// <summary>How often the background job checks the registry for a newer <c>index.json</c>.</summary>
    public TimeSpan RefreshInterval { get; set; } = TimeSpan.FromDays(1);

    /// <summary>Never fetch: use the rules bundled with the installed HolidayRules.Data package only.</summary>
    public bool Offline { get; set; }

    /// <summary>
    /// <see cref="RegistryUrl"/> with a trailing slash, so relative paths such as <c>rules/AU.json</c>
    /// resolve under it rather than replacing its last segment.
    /// </summary>
    public Uri RegistryBase => new(RegistryUrl.EndsWith('/') ? RegistryUrl : RegistryUrl + "/");
}
