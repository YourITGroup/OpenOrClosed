namespace OpenOrClosed.Core.Models;

/// <summary>Where a resolved holiday came from.</summary>
public enum HolidaySource
{
    /// <summary>One of the editor's own holidays: fixed dates, a rule, or one picked from a region's list.</summary>
    Own,

    /// <summary>A holiday of the value's region.</summary>
    Region,
}
