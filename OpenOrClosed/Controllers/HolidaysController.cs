using Asp.Versioning;
using HolidayRules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using OpenOrClosed.Core.Holidays;
using OpenOrClosed.Core.Models;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Api.Management.Routing;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Web.Common.Authorization;

namespace OpenOrClosed.Core.Controllers;

/// <summary>
/// The holiday editor's backoffice endpoints: the region tree, a region's holidays to pick from, and
/// a preview of a rule's or a picked holiday's dates. Names follow the current user's language.
/// </summary>
[ApiVersion("1.0")]
[VersionedApiBackOfficeRoute("open-or-closed/holidays")]
[ApiExplorerSettings(GroupName = "Open or Closed")]
[Authorize(Policy = AuthorizationPolicies.BackOfficeAccess)]
public sealed class HolidaysController(IHolidayCalendar calendar, IBackOfficeSecurityAccessor security, TimeProvider time)
    : ManagementApiControllerBase
{
    /// <summary>The longest window <see cref="RegionHolidays"/> lists: ten years.</summary>
    internal const int MaxWindowDays = 3660;

    internal const int MaxPreviewYears = 10;

    // A picked holiday counts as missing only if it has no date in this many years, so a holiday that
    // skips a year (or one that falls every few years) is not reported gone.
    private const int MissingLookAheadYears = 5;

    [HttpGet("regions")]
    [ProducesResponseType<IReadOnlyList<HolidayRegion>>(StatusCodes.Status200OK)]
    public IActionResult Regions() => Ok(calendar.Regions(Languages()));

    [HttpGet("regions/{**path}")]
    [ProducesResponseType<IReadOnlyList<RegionHolidayOccurrence>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public IActionResult RegionHolidays(string path, DateOnly? from = null, DateOnly? to = null)
    {
        var regionPath = Uri.UnescapeDataString(path ?? string.Empty);
        var today = Today();
        var first = from ?? new DateOnly(today.Year, 1, 1);
        var last = to ?? new DateOnly(Math.Min(9999, today.Year + 1), 12, 31);

        if (last < first || last.DayNumber - first.DayNumber > MaxWindowDays)
        {
            return Problem400("Invalid date window", $"'to' must be on or after 'from', and at most {MaxWindowDays} days later.");
        }

        if (!calendar.HasRegion(regionPath))
        {
            return NotFound(new ProblemDetails
            {
                Title = "Unknown region",
                Detail = $"The holiday registry has no region '{regionPath}'.",
                Status = StatusCodes.Status404NotFound,
            });
        }

        return Ok(calendar.RegionHolidays(regionPath, first, last, Languages()));
    }

    [HttpPost("preview")]
    [ProducesResponseType<HolidayPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public IActionResult Preview([FromBody] HolidayPreviewRequest request)
    {
        var hasRule = !string.IsNullOrWhiteSpace(request?.Rule);
        var hasReference = request?.RegionHoliday is not null;

        if (request is null || hasRule == hasReference)
        {
            return Problem400("Rule or region holiday", "Give exactly one of 'rule' and 'regionHoliday'.");
        }

        var from = request.From ?? Today();
        if (request.Years is < 1 or > MaxPreviewYears || from.Year + Math.Max(request.Years, MissingLookAheadYears) > 9999)
        {
            return Problem400("Invalid years", $"'years' must be 1 to {MaxPreviewYears}.");
        }

        var to = from.AddYears(request.Years).AddDays(-1);
        var languages = Languages();

        if (hasRule)
        {
            var check = RuleEvaluator.Evaluate(request.Rule!, from, to);
            if (check.Status != RuleStatus.Ok)
            {
                return Ok(new HolidayPreviewResponse { Status = check.Status.ToString().ToLowerInvariant(), Reason = check.Reason });
            }
        }
        else
        {
            var reference = request.RegionHoliday!;
            var lookAheadTo = from.AddYears(Math.Max(request.Years, MissingLookAheadYears)).AddDays(-1);
            if (string.IsNullOrWhiteSpace(reference.Region)
                || string.IsNullOrWhiteSpace(reference.Id)
                || !calendar.HasRegion(reference.Region)
                || !calendar.RegionHolidays(reference.Region, from, lookAheadTo, languages).Any(h => h.Id == reference.Id))
            {
                return Ok(new HolidayPreviewResponse { Status = "missing" });
            }
        }

        var schedule = new HolidaySchedule
        {
            Holidays =
            [
                new Holiday
                {
                    Name = "Preview",
                    Rule = hasRule ? request.Rule : null,
                    RegionHoliday = request.RegionHoliday,
                    DaysBefore = request.DaysBefore,
                    DaysAfter = request.DaysAfter,
                },
            ],
        };

        return Ok(new HolidayPreviewResponse
        {
            Status = "ok",
            Occurrences = [.. calendar.Resolve(schedule, from, to, languages).Select(r => new HolidayPreviewOccurrence(r.Start, r.End))],
        });
    }

    private BadRequestObjectResult Problem400(string title, string detail) => BadRequest(new ProblemDetails
    {
        Title = title,
        Detail = detail,
        Status = StatusCodes.Status400BadRequest,
    });

    private DateOnly Today() => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    private IReadOnlyList<string> Languages() => HolidayNames.Languages(security.BackOfficeSecurity?.CurrentUser?.Language);
}
