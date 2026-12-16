using System.Text.Json.Nodes;
using HolidayRules.Data;

namespace OpenOrClosed.Tests.Holidays;

/// <summary>Reads a country's rule file from the installed HolidayRules.Data package, for tests to alter.</summary>
internal static class BundledRules
{
    public static JsonObject Country(string code)
    {
        using var stream = typeof(RuleFiles).Assembly.GetManifestResourceStream($"HolidayRules.Data.rules.{code}.json")
            ?? throw new InvalidOperationException($"No bundled rule file for {code}.");
        return JsonNode.Parse(stream)!.AsObject();
    }

    /// <summary>Renames the holiday with <paramref name="id"/> in the country's own days, in every language.</summary>
    public static JsonObject WithName(this JsonObject country, string id, string name)
    {
        foreach (var (_, day) in country["days"]!.AsObject())
        {
            if (day is JsonObject holiday && (string?)holiday["id"] == id)
            {
                holiday["name"] = new JsonObject { ["en"] = name };
            }
        }

        return country;
    }
}
