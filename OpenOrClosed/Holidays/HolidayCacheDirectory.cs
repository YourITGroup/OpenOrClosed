namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// The on-disk cache of registry files, normally <c>umbraco/Data/OpenOrClosed/Holidays/</c>:
/// <c>index.json</c>, <c>rules/&lt;CC&gt;.json</c>, <c>dates/&lt;path&gt;.json</c>, <c>regions.json</c> and <c>usage.json</c>.
/// </summary>
/// <remarks>Each server instance keeps its own copy; the files are identical everywhere.</remarks>
internal sealed class HolidayCacheDirectory(string root)
{
    public string Root { get; } = root;

    public string IndexPath => Path.Combine(Root, "index.json");

    /// <summary>The regions in use, recorded by the holiday calendar.</summary>
    public string RegionsPath => Path.Combine(Root, "regions.json");

    /// <summary>The holiday features in use, recorded by the Holidays converter for telemetry.</summary>
    public string UsagePath => Path.Combine(Root, "usage.json");

    public string RulesPath(string countryCode) =>
        Path.Combine(Root, "rules", countryCode.ToUpperInvariant() + ".json");

    /// <summary>A region's dates file: <c>AU/VIC</c> → <c>dates/AU/VIC.json</c>.</summary>
    public string DatesPath(string regionPath)
    {
        var segments = regionPath.ToUpperInvariant().Split('/', StringSplitOptions.RemoveEmptyEntries);
        segments[^1] += ".json";
        return Path.Combine([Root, "dates", .. segments]);
    }

    /// <summary>The cached country rule files, or none when nothing has been fetched yet.</summary>
    public IEnumerable<string> CachedRuleFiles()
    {
        var folder = Path.Combine(Root, "rules");
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.json").Order(StringComparer.Ordinal)
            : [];
    }

    /// <summary>
    /// Writes <paramref name="content"/> to a temporary file beside <paramref name="path"/>, then renames
    /// it over the target, so readers never see a half-written file.
    /// </summary>
    public void WriteAtomic(string path, ReadOnlySpan<byte> content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";

        using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            stream.Write(content);
        }

        File.Move(temporary, path, overwrite: true);
    }
}
