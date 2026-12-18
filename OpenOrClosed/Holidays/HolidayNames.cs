namespace OpenOrClosed.Core.Holidays;

/// <summary>Chooses a holiday's name from the registry's per-language names.</summary>
internal static class HolidayNames
{
    /// <summary>
    /// The languages to try, in order: each culture lower-cased, followed by its neutral language
    /// (<c>en-AU</c>, <c>en-US</c> → <c>en-au</c>, <c>en</c>, <c>en-us</c>). Blank cultures are skipped and
    /// duplicates dropped.
    /// </summary>
    public static IReadOnlyList<string> Languages(params string?[] cultures)
    {
        var languages = new List<string>();

        foreach (var culture in cultures)
        {
            if (string.IsNullOrWhiteSpace(culture))
            {
                continue;
            }

            var full = culture.Trim().ToLowerInvariant();
            Add(full);
            Add(full.Split('-')[0]);
        }

        return languages;

        void Add(string language)
        {
            if (!languages.Contains(language))
            {
                languages.Add(language);
            }
        }
    }

    /// <summary>The name in the first of <paramref name="languages"/> the map has (ignoring case), otherwise <paramref name="fallback"/>.</summary>
    public static string Choose(IReadOnlyDictionary<string, string> names, IReadOnlyList<string> languages, string fallback)
    {
        foreach (var language in languages)
        {
            foreach (var (key, name) in names)
            {
                if (string.Equals(key, language, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(name))
                {
                    return name;
                }
            }
        }

        return fallback;
    }
}
