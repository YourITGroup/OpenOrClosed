using System.Text.RegularExpressions;

namespace OpenOrClosed.Core.Holidays;

/// <summary>
/// Sorts a HolidayRules rule into the kinds the holiday dialog offers, for telemetry. It reads a rule
/// the way the dialog's <c>parseRule</c> (Client/src/holidays/rule.ts) does: a rule the dialog can show
/// gets its kind, anything else is <see cref="Custom"/>. Unlike the dialog it doesn't rebuild the rule
/// to check it round-trips, so a few odd spellings count under their kind rather than as custom.
/// </summary>
internal static partial class RuleKinds
{
    public const string Date = "date";
    public const string Easter = "easter";
    public const string Weekday = "weekday";
    public const string EveryWeeks = "everyWeeks";
    public const string Custom = "custom";

    /// <summary>Every kind, in the dialog's order.</summary>
    public static IReadOnlyList<string> All { get; } = [Date, Easter, Weekday, EveryWeeks, Custom];

    private static readonly string[] Weekdays = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];

    // The engine reads month names only in English and only capitalised: `june` is a custom rule.
    private static readonly string[] Months =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    public static string Of(string? rule)
    {
        var text = rule?.Trim() ?? string.Empty;

        if (DateRule().IsMatch(text))
        {
            return Date;
        }

        if (EasterRule().IsMatch(text))
        {
            return Easter;
        }

        if (WeekdayInRule().Match(text) is { Success: true } inRule)
        {
            if (!IsWeekday(inRule.Groups[2].Value))
            {
                return Custom;
            }

            if (inRule.Groups[3].Value.Equals("every month", StringComparison.OrdinalIgnoreCase))
            {
                return Weekday;
            }

            var isLast = inRule.Groups[1].Value.Equals("last", StringComparison.OrdinalIgnoreCase);
            return !isLast && Months.Contains(inRule.Groups[3].Value, StringComparer.Ordinal) ? Weekday : Custom;
        }

        if (WeekdayBeforeRule().Match(text) is { Success: true } beforeRule)
        {
            var month = int.Parse(beforeRule.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            return IsWeekday(beforeRule.Groups[1].Value) && month is >= 1 and <= 12 ? Weekday : Custom;
        }

        return EveryWeeksRule().IsMatch(text) ? EveryWeeks : Custom;
    }

    private static bool IsWeekday(string text) => Weekdays.Contains(text.ToLowerInvariant(), StringComparer.Ordinal);

    // \z rather than $, which also matches before a final newline; [0-9] rather than \d, which matches any Unicode digit.
    [GeneratedRegex(@"^[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex DateRule();

    [GeneratedRegex(@"^easter(?: [+-]?[0-9]{1,2})?\z", RegexOptions.CultureInvariant)]
    private static partial Regex EasterRule();

    [GeneratedRegex(@"^(1st|2nd|3rd|4th|5th|last) ([a-z]+) in (every month|[A-Za-z]+)\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex WeekdayInRule();

    [GeneratedRegex(@"^([a-z]+) before ([0-9]{2})-01\z", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex WeekdayBeforeRule();

    [GeneratedRegex(@"^every [0-9]{1,2} weeks? since [0-9]{4}-[0-9]{2}-[0-9]{2}\z", RegexOptions.CultureInvariant)]
    private static partial Regex EveryWeeksRule();
}
