using OpenOrClosed.Core.Holidays;

namespace OpenOrClosed.Tests.Holidays;

public class HolidayNamesTests
{
    [Fact]
    public void Languages_AddsTheNeutralCultureAfterEach_AndDropsDuplicatesAndBlanks()
    {
        HolidayNames.Languages("en-AU", null, " ", "en-US", "EN", "de")
            .Should().Equal("en-au", "en", "en-us", "de");
    }

    [Fact]
    public void Languages_NoCultures_IsEmpty()
    {
        HolidayNames.Languages().Should().BeEmpty();
        HolidayNames.Languages(null, "").Should().BeEmpty();
    }

    [Fact]
    public void Choose_TakesTheFirstLanguageWithAName_IgnoringCase()
    {
        var names = new Dictionary<string, string> { ["de"] = "Stephanstag", ["de-ch"] = "Stephanstag (CH)", ["en"] = "Boxing Day" };

        HolidayNames.Choose(names, HolidayNames.Languages("de-CH"), "fallback").Should().Be("Stephanstag (CH)");
        HolidayNames.Choose(names, ["fr", "EN"], "fallback").Should().Be("Boxing Day");
    }

    [Fact]
    public void Choose_FallsBack_WhenNoLanguageMatches()
    {
        HolidayNames.Choose(new Dictionary<string, string> { ["zh"] = "春节" }, ["en"], "春节 (own)").Should().Be("春节 (own)");
        HolidayNames.Choose(new Dictionary<string, string>(), [], "own").Should().Be("own");
    }
}
