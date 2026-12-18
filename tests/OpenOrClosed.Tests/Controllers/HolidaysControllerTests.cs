using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using NSubstitute;
using OpenOrClosed.Core.Controllers;
using OpenOrClosed.Core.Models;
using OpenOrClosed.Tests.Holidays;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Security;

namespace OpenOrClosed.Tests.Controllers;

/// <summary>The backoffice holiday endpoints, called directly (#91).</summary>
public class HolidaysControllerTests(CalendarFixture fixture) : IClassFixture<CalendarFixture>
{
    private static DateOnly D(string value) => DateOnly.Parse(value);

    private HolidaysController Controller()
    {
        var user = Substitute.For<IUser>();
        user.Language.Returns("en-US");
        var security = Substitute.For<IBackOfficeSecurityAccessor>();
        security.BackOfficeSecurity!.CurrentUser.Returns(user);
        return new HolidaysController(fixture.Calendar.Calendar, security, new FixedTime(new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero)));
    }

    private static T Ok<T>(IActionResult result) =>
        result.Should().BeOfType<OkObjectResult>().Subject.Value.Should().BeAssignableTo<T>().Subject;

    private static void Status(IActionResult result, int status) =>
        result.Should().BeAssignableTo<IStatusCodeActionResult>().Which.StatusCode.Should().Be(status);

    [Fact]
    public void Regions_ReturnsTheTree()
    {
        var regions = Ok<IReadOnlyList<HolidayRegion>>(Controller().Regions());

        regions.Single(r => r.Path == "AU").Children.Should().Contain(r => r.Path == "AU/VIC" && r.Name == "Victoria");
    }

    [Fact]
    public void RegionHolidays_DefaultWindow()
    {
        var holidays = Ok<IReadOnlyList<RegionHolidayOccurrence>>(Controller().RegionHolidays("AU/VIC"));

        holidays.Should().Contain(h => h.Id == "christmas-day" && h.Start == D("2026-12-25"));
        holidays.Should().Contain(h => h.Id == "term-4-holidays" && h.Type == "school");
        holidays.Should().Contain(h => h.Id == "christmas-day" && h.Start == D("2027-12-25"));
        holidays.Should().NotContain(h => h.Start.Year < 2026 || h.Start.Year > 2027);
    }

    [Fact]
    public void RegionHolidays_EncodedPath_Works()
    {
        var plain = Ok<IReadOnlyList<RegionHolidayOccurrence>>(Controller().RegionHolidays("AU/VIC"));
        var encoded = Ok<IReadOnlyList<RegionHolidayOccurrence>>(Controller().RegionHolidays("AU%2FVIC"));

        encoded.Should().Equal(plain);
    }

    [Fact]
    public void RegionHolidays_Unknown_404() => Status(Controller().RegionHolidays("XX/YY"), 404);

    [Fact]
    public void RegionHolidays_BadWindow_400()
    {
        Status(Controller().RegionHolidays("AU/VIC", D("2027-01-02"), D("2027-01-01")), 400);
        Status(Controller().RegionHolidays("AU/VIC", D("2027-01-01"), D("2076-12-31")), 400);
    }

    [Fact]
    public void Preview_Rule_WidenedOccurrences()
    {
        var response = Ok<HolidayPreviewResponse>(Controller().Preview(new HolidayPreviewRequest
        {
            Rule = "easter -2 P4D", DaysAfter = 1, From = D("2027-01-01"), Years = 1,
        }));

        response.Status.Should().Be("ok");
        response.Occurrences.Should().Equal(new HolidayPreviewOccurrence(D("2027-03-26"), D("2027-03-30")));
    }

    [Fact]
    public void Preview_InvalidRule_ReportsReason()
    {
        var response = Ok<HolidayPreviewResponse>(Controller().Preview(new HolidayPreviewRequest { Rule = "nonsense rule" }));

        response.Status.Should().Be("invalid");
        response.Reason.Should().Be("Cannot parse 'nonsense rule'");
        response.Occurrences.Should().BeEmpty();
    }

    [Fact]
    public void Preview_RegionHoliday()
    {
        var response = Ok<HolidayPreviewResponse>(Controller().Preview(new HolidayPreviewRequest
        {
            RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" }, From = D("2027-01-01"),
        }));

        response.Status.Should().Be("ok");
        response.Occurrences.Select(o => o.Start).Should().Equal(D("2027-02-06"), D("2027-02-07"), D("2027-02-08"));
    }

    [Fact]
    public void Preview_RegionHoliday_Missing()
    {
        foreach (var reference in new[]
                 {
                     new RegionHolidayReference { Region = "CN", Id = "gone" },
                     new RegionHolidayReference { Region = "XX", Id = "a" },
                 })
        {
            var response = Ok<HolidayPreviewResponse>(Controller().Preview(new HolidayPreviewRequest { RegionHoliday = reference }));
            response.Status.Should().Be("missing");
            response.Occurrences.Should().BeEmpty();
        }
    }

    [Fact]
    public void Preview_BothOrNeither_400()
    {
        Status(Controller().Preview(new HolidayPreviewRequest()), 400);
        Status(Controller().Preview(new HolidayPreviewRequest
        {
            Rule = "easter", RegionHoliday = new RegionHolidayReference { Region = "CN", Id = "spring-festival" },
        }), 400);
    }

    [Fact]
    public void Preview_Years_OutOfRange_400()
    {
        Status(Controller().Preview(new HolidayPreviewRequest { Rule = "easter", Years = 0 }), 400);
        Status(Controller().Preview(new HolidayPreviewRequest { Rule = "easter", Years = 11 }), 400);
    }

    [Fact]
    public void PreviewJson_IsCamelCase()
    {
        var json = JsonSerializer.Serialize(new HolidayPreviewResponse
        {
            Status = "ok", Occurrences = [new HolidayPreviewOccurrence(D("2027-03-26"), D("2027-03-29"))],
        });

        json.Should().Be("""{"status":"ok","reason":null,"occurrences":[{"start":"2027-03-26","end":"2027-03-29"}]}""");
        JsonSerializer.Deserialize<HolidayPreviewRequest>("""{"rule":"easter","daysBefore":1,"daysAfter":2,"years":3,"from":"2027-01-01"}""")
            .Should().BeEquivalentTo(new HolidayPreviewRequest { Rule = "easter", DaysBefore = 1, DaysAfter = 2, Years = 3, From = D("2027-01-01") });
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
