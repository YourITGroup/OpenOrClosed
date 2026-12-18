# Open or Closed for Umbraco

![Open or Closed Logo](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Logo/OpenOrClosed_logo.png)

Yet another Business Hours package for Umbraco

[![OpenOrClosed - CI](https://github.com/umbraco-community/OpenOrClosed/actions/workflows/build.yml/badge.svg)](https://github.com/umbraco-community/OpenOrClosed/actions/workflows/build.yml)
[![OpenOrClosed - Release](https://github.com/umbraco-community/OpenOrClosed/actions/workflows/release.yml/badge.svg)](https://github.com/umbraco-community/OpenOrClosed/actions/workflows/release.yml)

Nuget Packages:

| Package | Version | Downloads |
| -- | -- | -- |
| OpenOrClosed | [![NuGet release](https://img.shields.io/nuget/v/OpenOrClosed.svg)](https://www.nuget.org/packages/OpenOrClosed/) | [![NuGet release](https://img.shields.io/nuget/dt/OpenOrClosed.svg)](https://www.nuget.org/packages/OpenOrClosed/) |

Umbraco Package: [![Our Umbraco project page](https://img.shields.io/badge/umbraco-marketplace-green.svg)](https://marketplace.umbraco.com/package/openorclosed)

Adds Property Editors to manage standard and special (read holiday) opening/closing times

The OpenOrClosed nuget package can be used in Core projects to add support for ModelsBuilder generated Content Models.

## Umbraco versions

| Umbraco | Package version |
| -- | -- |
| 17, 18 | `17.x` |
| 19 | `19.x` |

One codebase builds both flavours; see [Supporting Umbraco 17, 18 and 19](docs/multi-version-support.md).

## Property Editors

### Standard Business Hours

Monday through to Sunday and optionally Bank Holidays, set each day Open or Closed with multiple ranges of times.  Each time range can be flagged with "By Appointment".

![Standard Business Hours: Monday closed, Tuesday with a by-appointment evening, Wednesday with a dinner shift](GithubFiles/Screenshots/standard-hours.png)

### Special Business Hours

Adds the ability to specify specific dates, with the same set of features for Standard Business Hours.

![Special Business Hours: Christmas Eve, New Year's Eve with a by-appointment dinner, and Australia Day closed](GithubFiles/Screenshots/special-hours.png)

### Weekly Hours

A recurring Monday-to-Sunday schedule drawn on seven timelines. Drag a block's edges to resize it or
its middle to move it; click one to set exact times, add an optional label, or mark it by
appointment only. Ranges snap to 15 minutes, never cross midnight, and cannot be dragged into
overlapping. `24:00` is a valid end, meaning open until midnight.

![Weekly Hours: a café's week on seven timelines, with the pointer over Sunday showing the Preset Hours on offer](GithubFiles/Screenshots/weekly-hours.png)

Set **Preset Hours** on the data type and hovering a day — or tabbing into it — offers those blocks
as faint outlines. Click one and that set alone lands; the others stay on offer, so you can take
one, two or all of them, in any order. Blocks that would clash with hours already on the day are
never offered, and clicking anywhere the preset is not offering something adds an ad-hoc set exactly
as it always has. Labels and the by-appointment flag travel with a preset block, so "Lunch" only has
to be typed once.

![Weekly Hours data type settings: default times, by appointment, Preset Hours of breakfast, lunch and dinner, and the time zone](GithubFiles/Screenshots/weekly-hours-settings.png)

### Holidays

Named date ranges that override the weekly schedule, with a shared **Default holiday hours**
timeline at the top and a per-holiday override of `Default`, `Closed` or `Custom`. A holiday can
repeat yearly, in which case it never expires.

**Preset Hours** works here too, on the **Default holiday hours** track and on a holiday's
**Custom** track. Mind the difference between the two names: *Preset Hours* is configuration, a
pattern held on the data type, while *Default holiday hours* is content — the hours this node's
holidays fall back to.

![Holidays: default holiday hours of 09:00 to 13:00, Christmas Day closed every year, Boxing Day on the default hours, a summer break, and custom Easter hours](GithubFiles/Screenshots/holidays.png)

#### Public holidays

Pick a region (country, then state or region where there is one) in the **Public holidays**
section above the list, and its public holidays apply without being typed in. Each one can be
switched off, which leaves that day on normal hours, or given its own hours and extra days before
or after with ✎. **Show other observances** lists the region's school holidays, bank holidays and
other observances, which are off until switched on.

Only the changes are stored: a new year's holidays appear by themselves, and a holiday the region
drops is simply no longer listed.

The data type's **Default Region** setting gives every value without a region of its own a
starting region, so editors on a single-country site needn't choose one. Choosing **No region** in
the editor opts a value out.

#### Holidays that repeat by a rule

In the holiday dialog, **Dates** offers *Fixed dates*, *A rule* or *A public holiday*. A rule
repeats as one of:

- **Same date each year**, such as 26 December;
- **Days around Easter**, such as 2 days before Easter for Good Friday;
- **Weekday of a month**: the 1st to 4th or last weekday of a month, or the 1st to 5th or last of
  every month;
- **Every N weeks** from a start date.

*A public holiday* picks one holiday from any region's list, such as Chinese New Year from China's,
and keeps it as a reference, so its date follows the region every year. Rules and picked holidays
can have **Extra days before** and **Extra days after**, and the dialog previews their next dates.

#### Holiday data and settings

Holiday rules come from [HolidayRules](https://github.com/youritgroup/HolidayRules) (data
CC BY-SA 4.0, from [date-holidays](https://github.com/commenthol/date-holidays)). The rules bundled
with the package work offline; a background job also checks the registry for newer files and caches
them in `umbraco/Data/OpenOrClosed/Holidays`. The settings, with their defaults:

```json
{
  "OpenOrClosed": {
    "Holidays": {
      "Source": "Rules",
      "RegistryUrl": "https://youritgroup.github.io/HolidayRules/",
      "RefreshInterval": "1.00:00:00",
      "Offline": false
    }
  }
}
```

- **Source**: `Rules` works dates out with the HolidayRules engine; `Dates` uses the registry's
  published dates files where they cover a date, and rules otherwise.
- **RegistryUrl**: the registry to fetch from, such as your own fork.
- **RefreshInterval**: how often to check for newer files, from a minute to 30 days.
- **Offline**: never fetch; use the bundled rules only.

The converted value and the Delivery API carry `region`, the stored overrides as `regionHolidays`,
and `upcoming`: every holiday that applies from today to a year ahead, with its `name`, `start`,
`end`, `hoursMode`, `hours`, `source` (`own` or `region`) and, for a region's holiday, its `id`.

## Copying hours within a property

Every day on **Weekly Hours**, and every row on **Holidays**, has a `…` action menu.

* **Copy hours to…** opens a list of the other days (or holidays) with **Weekdays**, **Weekend** and
  **All** shortcuts. Tick the targets and the source's hours replace theirs — targets that already
  have hours are marked as such before you commit.
* **Clear hours** empties the day, or returns a holiday to `Default`.
* **Duplicate**, on Holidays only, copies a whole holiday under a new name and opens it ready for its
  dates to be changed.

This is not the same thing as the property clipboard below. This copies **within one property on one
node**; the clipboard copies **a whole property value between nodes**.

## Copying hours between nodes

All four editors support Umbraco's property clipboard. Use the property's action menu to **Copy**
its value, then **Replace** on the same property on another node — useful for rolling a set of bank
holiday closures out across branch locations.

Two things worth knowing before you rely on it:

* **The clipboard is per browser.** Umbraco stores entries in the browser's local storage, so what
  you copy is not visible to your colleagues or on your other devices.
* **Pasting is one node at a time.** Umbraco has no bulk "apply this property to the nodes I have
  selected" action, so a hundred branches means a hundred pastes. Copied entries are named
  `<Node name> - <Property label>`, so the one you want stays easy to find in the picker.

Copying between *different* editors is deliberately not possible — a Weekly Hours value cannot be
pasted into Special Business Hours, even though both describe opening times.

## Choosing between them

The package ships two pairs of hours editors. They do not interact, so pick one pair per site:

| Use | When |
| -- | -- |
| **Weekly Hours** + **Holidays** | New sites. Direct manipulation, no overlaps possible, Delivery API support, and helpers that combine the two. |
| **Standard Business Hours** + **Special Business Hours** | You need per-day comments, `reversed` mode, or a Bank Holidays row - none of which the timeline editors support. |

There is no migration between the pairs. The stored `day` convention is kept compatible so one
could be added later.

## Combining Weekly Hours and Holidays

**Weekly Hours and Holidays are two separate properties, and reading the weekly one alone means
your site says it is open on Christmas Day.** The package ships extension methods that apply the
correct precedence - a matching holiday replaces that day's weekly hours entirely:

```csharp
@using OpenOrClosed.Core.Extensions
@using OpenOrClosed.Core.Models

@{
    var weekly = Model.Value<IEnumerable<WeeklyHoursDay>>("weeklyHours") ?? [];
    var holidays = Model.Value<HolidaySchedule>("holidays");

    var today = weekly.OpeningHoursOn(DateOnly.FromDateTime(DateTime.Now), holidays);
    var openNow = weekly.IsOpenAt(DateTime.Now, holidays);
}

@functions {
    // A TimeSpan of exactly 24:00 carries Days == 1 and Hours == 0, so "hh\:mm" renders it as
    // "00:00" - open until midnight would read as closing at the start of the day.
    static string Clock(TimeSpan time) => $"{(int)time.TotalHours:00}:{time.Minutes:00}";
}

<p>We are @(openNow ? "open" : "closed") right now.</p>

@if (today.Holiday is not null)
{
    <p>@today.Holiday.Name</p>
}

@if (today.IsOpen)
{
    <ul>
        @foreach (var range in today.Ranges)
        {
            <li>
                @Clock(range.Start) - @Clock(range.End)
                @if (range.Label is not null)
                {
                    <text>(@range.Label)</text>
                }
                @if (range.ByAppointmentOnly)
                {
                    <text>- by appointment only</text>
                }
            </li>
        }
    </ul>
}
else
{
    <p>Closed today.</p>
}
```

To answer "when are you open" for more than one date, call `OpeningHoursOn` per date rather than
reading the weekly property directly — a holiday only applies to the dates it covers:

```csharp
@foreach (var offset in Enumerable.Range(0, 7))
{
    var date = DateOnly.FromDateTime(DateTime.Now).AddDays(offset);
    var day = weekly.OpeningHoursOn(date, holidays);

    <tr>
        <td>@date.ToString("ddd d MMM")</td>
        <td>@(day.Holiday?.Name ?? "-")</td>
        <td>@(day.IsOpen ? string.Join(", ", day.Ranges.Select(r => $"{Clock(r.Start)} - {Clock(r.End)}")) : "Closed")</td>
    </tr>
}
```

`OpeningHoursOn` returns the resolved `Ranges` for a date plus the `Holiday` that applied, if any.
`IsOpenAt` treats a range as start-inclusive and end-exclusive, so a shop closing at 17:00 is shut
at exactly 17:00.

A few behaviours worth knowing:

* **The weekly converter always returns seven days**, Monday first, whether or not the stored value
  holds an entry for each. A day with no hours has an empty `Ranges` and `IsOpen == false`, so
  `@foreach` renders a full week without the view reconstructing missing days.
* **A `Default` holiday with no default hours set is closed.** That is the intended reading of an
  empty default track.
* **A yearly holiday spanning New Year still matches in January** - a 27 December to 2 January range
  applies on 1 January of the following year.
* **A range ending at midnight is stored as `24:00`, which is a `TimeSpan` of 24 hours.** Its
  `Hours` component is 0 and its `Days` component is 1, so `ToString(@"hh\:mm")` renders it as
  `00:00`. Format from `TotalHours`, as the sample above does.
* **`Remove Expired Holidays` affects the read path only.** With it on, finished holidays are absent
  from the converted value and the Delivery API, but the editor still shows them dimmed and marked
  *Expired*, so a mistyped date can be found and corrected. Use the **Remove expired** button to
  delete them for real.

## Time zones

Hours are stored as wall-clock times: 09:00 means 09:00 wherever the location is. Out of the box
nothing says *where* that is, so a site hosted in one zone can't tell a visitor in another when a
shop in a third zone opens, and "today" is taken from the server's clock. Configure a time zone and
the package labels the hours with it, works out "today" in it, and gives you the instants.

**Off by default.** A data type with no zone configured behaves exactly as before.

### Two ways to set the zone

Every hours data type (Standard, Special, Weekly Hours and Holidays) has two settings:

| Setting | What it does |
| -- | -- |
| **Time zone** (`timeZone`) | A fixed zone: every property on this data type is in it. |
| **Time zone property** (`timeZoneProperty`) | The alias of a property on the same page (or block) whose value is the zone, so each location page carries its own. |

The zone is resolved in this order:

1. The property named by **Time zone property**, if it holds a zone id the server recognises.
2. Otherwise the data type's **Time zone**.
3. Otherwise no zone, and nothing changes.

Set both and you get a per-page zone with a site-wide default for pages that haven't chosen one.

An unrecognised id is ignored (and logged once) rather than throwing. Ids are IANA ids such as
`Australia/Sydney`.

**The server needs time-zone data.** Zones are looked up in the operating system's time-zone
database. Chiseled and distroless .NET container images leave it out: use the `-extra` image variant,
or install `tzdata`. On Windows, `InvariantGlobalization` or NLS mode stops IANA ids from resolving.
In those setups every zone is ignored (and logged once), while the editor, which uses the browser's
data, still shows it.

### The Time Zone property editor

The package ships a **Time Zone** property editor (`OpenOrClosed.TimeZone`, UI
`OpenOrClosed.PropertyEditorUi.TimeZone`) to use for the zone property. It is a searchable list of
zones showing each one's current offset, and it stores a plain string such as `"Australia/Sydney"`,
so it reads as a `string` in Razor and in the Delivery API. Its **Time zones** setting limits what
editors can choose from: all zones, the browser's own, or a custom list. Any property that converts
to an IANA id string (a Textstring, a single-choice Dropdown) works as well.

![The Time Zone property editor, searched for "Australia/", listing each zone with its current offset](GithubFiles/Screenshots/time-zone.png)

Above each hours editor with a zone configured, a line shows what applies: *Times are in {zone}
({offset}) · from "{property label}"* when the zone comes from the zone property, or *Times are in
{zone} ({offset}) · from data type* when it comes from the data type. It follows the zone property as
it is changed, before saving.

### Rules for the zone property

* **It must be on the same element as the hours.** Property groups and tabs don't matter: every
  property on a page is reachable, whichever group or tab it is in. A **block** is the boundary,
  because a block's properties belong to the block's own element type. Hours and zone property in
  the same block works, and each block can have its own zone. Hours in a block with the zone picker
  on the page does **not**: the block can't see the page. The data type's **Time zone** still
  applies there as the fallback, and the editor says so.
* **It must not vary by culture.** A location's zone doesn't depend on the reader's language, so the
  property is read invariant. A zone property that varies by culture counts as empty, the data
  type's zone is used, and the editor shows a warning.

### What changes in the output

All additions are `null`, and left out of the Delivery API JSON, when no zone applies. Existing
members keep their types and names.

| Editor | New members | With a zone |
| -- | -- | -- |
| **Standard Business Hours** | `timeZone` on each day; `opensAtOffset` / `closesAtOffset` on each set of hours | "Today" and the week are the zone's. `opensAt` / `closesAt` are wall-clock times with **no offset**; the instant is in the `…Offset` members. |
| **Special Business Hours** | The same | "Today" is the zone's, so **Remove Old Dates** follows the location. `opensAt` / `closesAt` have no offset; the instant is in the `…Offset` members. |
| **Weekly Hours** | `timeZone` on each day | No dates, so no offsets (an offset depends on the date). The zone is used by the extension methods below. |
| **Holidays** | `timeZone` on the schedule | **Remove Expired Holidays** uses the zone's today. No offsets: holidays span whole days. |

In Razor the new members are `TimeZone`, `OpensAtOffset` and `ClosesAtOffset` (`string?` and
`DateTimeOffset?`). In JSON they are `timeZone`, `opensAtOffset` and `closesAtOffset`. `timeZone` is
the IANA id: a Windows id the server resolves, such as `AUS Eastern Standard Time`, comes out as
`Australia/Sydney`.

**Turning a zone on changes the format of Standard Hours' `opensAt` and `closesAt`.** Without a
zone, Standard Hours carries the *server's* offset (`"2026-12-14T09:00:00+00:00"` on a UTC server),
which labels a Sydney 09:00 as 09:00 UTC. With a zone it is the location's wall-clock time, as
Special Hours has always been, and the right instant is in `opensAtOffset`. If you currently
correct Standard Hours' times with a fixed offset in your own code, remove that correction when you
configure a zone. Without a zone, nothing changes, server offset included.

Each offset is worked out for that row's own date, so daylight saving is right day by day.

### Daylight saving

The stored times never change: a shop that opens at 09:00 opens at 09:00 all year. A wall-clock time
that doesn't exist (02:30 on the night the clocks go forward) moves forward by the length of the
gap: `opensAt` keeps the stored 02:30, while `opensAtOffset` is the instant at 03:30 local time. A
time that happens twice (the night they go back) takes the earlier, daylight-time, offset.

### Is it open right now?

`OpeningHoursExtensions` has overloads that take an instant and read it in the zone, so the server's
own zone no longer matters:

```csharp
@using OpenOrClosed.Core.Extensions
@using OpenOrClosed.Core.Models

@{
    var weekly = Model.Value<IEnumerable<WeeklyHoursDay>>("weeklyHours") ?? [];
    var holidays = Model.Value<HolidaySchedule>("holidays");

    var openNow = weekly.IsOpenAt(DateTimeOffset.UtcNow, holidays);
    var today = weekly.OpeningHoursToday(holidays);   // "today" in the zone
}

<p>We are @(openNow ? "open" : "closed") right now (@(today.TimeZone ?? "server time")).</p>

@foreach (var range in today.Ranges)
{
    // StartOf / EndOf are instants on that date; null without a zone. An End of 24:00 is
    // midnight at the start of the next day.
    <p>@today.StartOf(range)?.ToString("HH:mm zzz") - @today.EndOf(range)?.ToString("HH:mm zzz")</p>
}
```

* The zone is the weekly property's; the holidays' zone is used only if the weekly one has none. On a
  page where both read the same zone property they always agree.
* With no zone, the `DateTimeOffset` overloads fall back to the server's local time, as the
  `DateTime` versions do. `OpeningHoursOn(DateOnly)` and `IsOpenAt(DateTime)` are unchanged and take
  the location's local date and time.

### Delivery API

A response carries the zone and the instants, so a client needs no hardcoded offset:

```json
{
  "timeZone": "Australia/Sydney",
  "opensAt": "2026-12-14T09:00:00",
  "closesAt": "2026-12-14T17:00:00",
  "opensAtOffset": "2026-12-14T09:00:00+11:00",
  "closesAtOffset": "2026-12-14T17:00:00+11:00"
}
```

Open now, in JavaScript:

```js
const now = Date.now();
const open = hours.some(h =>
    now >= Date.parse(h.opensAtOffset) && now < Date.parse(h.closesAtOffset));
```

`opensAtOffset` parses to the same instant in every visitor's browser; `opensAt` is the time on the
location's clock, for display.

## Telemetry

OpenOrClosed tells us, once a day and anonymously, which of its editors and holiday features a site
uses, so we know where to spend our time. It never sends content, names, URLs, domains or IP addresses.
The sending is done by the shared [YourITGroup.PackageTelemetry](https://github.com/YourITGroup/PackageTelemetry#readme)
package, whose README shows the exact payload, the levels and how long reports are kept.

- It follows Umbraco's **Settings › Telemetry data** level. At **Minimal** nothing is sent.
- `PackageTelemetry:Packages:OpenOrClosed:Disabled` set to `true` in appsettings leaves OpenOrClosed
  out; `PackageTelemetry:Disabled` switches it off for every package.
- Nothing is sent from a site running in the `Development` environment.
- **Settings › Package telemetry** in the backoffice shows the exact JSON the next report will send.

OpenOrClosed sends these keys:

| Key | What it says | Level |
|---|---|---|
| `editors.standardHours`, `editors.specialHours`, `editors.weeklyHours`, `editors.holidays`, `editors.timeZone` | How many data types use each editor. | Basic |
| `timezones.configured` | Whether any of those data types has a time zone or a zone property set. | Basic |
| `holidays.source` | `Rules` or `Dates` (`OpenOrClosed:Holidays:Source`). | Basic |
| `holidays.customRegistry` | Whether `OpenOrClosed:Holidays:RegistryUrl` points somewhere other than the default. Never the address itself. | Basic |
| `holidays.defaultRegion` | How many Holidays data types have a **Default region**. | Basic |
| `holidays.regions`, `holidays.overrides`, `holidays.regionReferences`, `holidays.extraDays` | Whether any Holidays value uses a region, changes one of its public holidays, picks a holiday from a region's list, or adds extra days. | Basic |
| `holidays.ruleKinds` | Which kinds of rule holidays use: `date`, `easter`, `weekday`, `everyWeeks`, `custom`. | Basic |
| `holidays.countries` | The countries whose holidays are in use, as two-letter codes such as `AU`. Never a state or region. | Detailed |

The keys from `holidays.regions` to `holidays.ruleKinds` cover every published Holidays value the site has
displayed; a draft seen only in preview doesn't count. `holidays.countries` lists the countries the site has
looked up holidays for. Nothing scans your content to find them: the site notes each one the first time it
sees it, in `usage.json` and `regions.json` under `umbraco/Data/OpenOrClosed/Holidays/`, so they are kept
across restarts.

## Change Log

### Version 19.1.0-preview.1 and 17.6.0-preview.1

Preview releases: install them with `--prerelease`. Both versions carry the same changes; 19.1.0-preview.1
is for Umbraco 19 and 17.6.0-preview.1 for Umbraco 17 and 18.

* Added **public holidays and rule-based holidays** to the Holidays editor ([#91](https://github.com/umbraco-community/OpenOrClosed/issues/91)).
  * Pick a country, state or region, and its public holidays are listed. You can switch each one off,
    or give it its own hours and extra days. See [Public holidays](#public-holidays).
  * A holiday of your own can repeat by a rule, such as "2 days before Easter" or "first Monday in
    June". It can also be any holiday from another region's list, such as Spring Festival from
    China's. See [Holidays that repeat by a rule](#holidays-that-repeat-by-a-rule).
  * Any holiday can add extra days before or after it.
  * The dates come from the [HolidayRules](https://github.com/YourITGroup/HolidayRules) engine and its
    data. They are refreshed from the registry in the background. See
    [Holiday data and settings](#holiday-data-and-settings).
  * A new **Default region** setting on the Holidays data type picks the region for values that
    don't name one.
  * The Holidays model and the Delivery API gain `region`, `regionHolidays` and `upcoming`.
* Existing Holidays values read and save unchanged.
* Depends on the prerelease `HolidayRules` and `HolidayRules.Data` packages.
* Added anonymous, daily **telemetry** of which editors and holiday features a site uses, through the
  prerelease `YourITGroup.PackageTelemetry` package. It follows Umbraco's telemetry level and can be
  switched off in appsettings. See [Telemetry](#telemetry).

### Version 19.0.0

* Supports **Umbraco 19** on `net11.0`. Umbraco 19 sites install `19.x`; Umbraco 17 and 18 sites stay
  on `17.x`. See [Umbraco versions](#umbraco-versions).
* Includes everything in the 17.5.0 entry below, which is released for Umbraco 17 and 18 at the same time.

### Version 17.5.0

* Added **time zones** to all four hours editors ([#93](https://github.com/umbraco-community/OpenOrClosed/issues/93)).
  Set a fixed zone on the data type, or point it at a property holding the zone; a new **Time Zone**
  property editor is included. "Today" (week anchoring, Remove Old Dates, Remove Expired Holidays)
  follows the zone, the models and Delivery API gain `timeZone`, `opensAtOffset` and
  `closesAtOffset`, and `OpeningHoursExtensions` gains `IsOpenAt(DateTimeOffset)`,
  `OpeningHoursToday` and `StartOf` / `EndOf`. See [Time zones](#time-zones). Off unless configured.
  **Turning a zone on changes Standard Hours' `opensAt` / `closesAt`: they lose the server's offset
  and become the location's wall-clock time, with the instant in `opensAtOffset` / `closesAtOffset`.**
* Includes the 17.4.1 fixes below, which were not released on their own.

### Version 17.4.1

* **Special Business Hours are kept in date order** ([#96](https://github.com/umbraco-community/OpenOrClosed/issues/96)).
  The editor sorts its entries when it loads and again once a date is picked (not while it is
  being typed, so rows don't jump). The converted value and the Delivery API come out in date order
  too, so existing content is ordered without being re-saved. Entries on the same date keep their
  stored order.
* **Fixed: comment fields showed "undefined" on values saved by OpenOrClosed 3.x**
  ([#97](https://github.com/umbraco-community/OpenOrClosed/issues/97)). Those values leave out empty
  comment keys; they are now filled in when the editor loads, without marking the document as
  changed.
* **Fixed: a cleared time was read as midnight.** With *Closed Hours Optional* on, clearing a close
  time stores an empty string, which was read as 00:00, so the site said the business closed at
  midnight. It now reads as no time. **This changes the Delivery API output:** a cleared close time
  saved before this release now comes out as `closesAt: null` rather than a midnight time, and
  `ClosesAt` in Razor is `null` rather than a `DateTime` at midnight.
* **Fixed: one Special Business Hours entry with no date emptied the whole property.** An entry
  added without picking a date failed to read, and took every other special date on the node with
  it. Entries with no date are now left out of the output and the rest are kept.
* **Fixed: a Standard Business Hours value stored as an empty list** showed no days and no way to
  add any. It now starts from the default week.
* The *By appointment only* toggle now has an accessible label, and a typo in the *Exclude Times*
  description is fixed ([#95](https://github.com/umbraco-community/OpenOrClosed/issues/95)).

### Version 17.4.0

* Added **Preset Hours** to the Weekly Hours and Holidays data types: configure blocks of hours
  once, then hover a day — or tab into it — to be offered them as faint outlines, and click the ones
  you want. Blocks that clash with hours already on the day are not offered. Clicking bare timeline
  still adds a single ad-hoc set, and leaving the setting empty changes nothing.
* Every weekday row and holiday row now has an action menu: **Copy hours to…** replicates a row's
  hours onto any number of others, **Clear hours** empties it, and **Duplicate** copies a whole
  holiday. See [Copying hours within a property](#copying-hours-within-a-property).

### Version 17.3.1

* **Fixed: a Weekly Hours value upgraded from the Standard Business Hours editor read as closed all
  week.** That editor writes a *Holidays* row carrying no day at all (`"day": null`), and the stored
  shape declared `day` as a non-nullable `int` - so the row failed to deserialize, and because a
  stored value is read leniently (null rather than an exception), the whole week went with it. Rows
  without a usable day are now skipped, leaving the real days intact. Rows from the older editor
  carry `hoursOfBusiness` rather than `ranges` and continue to be ignored, as before.

### Version 17.3.0

* All four property editors now support Umbraco's property clipboard: **Copy** an editor's value
  from one node and **Replace** it on another. Note that the clipboard is per browser, and that
  pasting is one node at a time — Umbraco has no bulk apply. See
  [Copying hours between nodes](#copying-hours-between-nodes).

### Version 17.2.0

* Added **Weekly Hours** — a recurring Monday-to-Sunday schedule drawn on seven timelines, with
  drag to move and resize, 15-minute snapping, per-range labels and by-appointment-only flags.
  Overlaps are impossible: drags clamp at a neighbour's edge, and the pickers in the range sidebar
  will not offer a time that would collide.
* Added **Holidays** — named date ranges that override the weekly schedule, with a shared default
  hours timeline and a per-holiday `Default` / `Closed` / `Custom` override. Holidays can repeat
  yearly, in which case they never expire.
* Both editors have value converters with Delivery API support. The weekly converter always
  returns seven days so a view can loop over a full week; the holidays converter drops finished
  holidays when **Remove Expired Holidays** is on, while the editor still shows them dimmed and
  marked *Expired* so a mistyped date can be corrected.
* Added `OpeningHoursOn` and `IsOpenAt` extension methods in `OpenOrClosed.Core.Extensions`, which
  apply the correct precedence across the two properties. **Reading the weekly property on its own
  means your site says it is open on Christmas Day** — see
  [Combining Weekly Hours and Holidays](#combining-weekly-hours-and-holidays).
* The existing Standard and Special Business Hours editors are untouched. See
  [Choosing between them](#choosing-between-them) for which pair to use; there is no migration
  between the pairs.
* Added Delivery API support to the Standard and Special Business Hours value converters.
* The backoffice UI is now localisable. The package ships an `en` dictionary under the
  `openOrClosed` area; a translation is a single file plus a `localization` manifest entry.
* Backoffice day names and the timeline axis now follow the current culture and the
  **Time Format** setting rather than being hardcoded English.
* Accessibility: holiday rows are reachable and operable by keyboard, focus is kept when a
  range is added or deleted, and block tooltips appear on keyboard focus as well as hover.
* All four property editors now dispatch `UmbChangeEvent` rather than the deprecated
  `property-value-change`, which Umbraco removes in 20.0.0.

### Version 17.1.2

* **Breaking Change:** Moved business logic back into main OpenOrClosed website - remove references to `OpenOrClosed.Core` and replace with `OpenOrClosed` nuget package where necessary.  Make sure you clean out obj/bin directories and rebuild.
* Fixed issues with static assets not available on Windows dev environments

### Version 17.1.0

**Breaking Change:** Models are now back in the `OpenOrClosed.Core` namespace (and nuget package), leaving the OpenOrClosed nuget package to mainly deliver the UI.

### Version 17

Updated for Umbraco 17

### Version 16

Completely re-built for Umbraco 16

* Improved validation
* Improved layout, including native time and date controls

### Version 2.0.6

UI Improvements and the ability to reverse open/closed status.

### Version 2.0.5

Special thanks to [Lasse Dollis Spilling](https://github.com/lassespilling) for his Comments contribution and cleanup

* Adds comments for each entry in Standard and Special Hours
* Added option to have all hours optional optional, not just closing hours.
* Fixed bug on updating Time pickers
* Cleaned up layout

### Version 2.0.1

* Standard Hours now reflect the current week for the OpensAt and ClosesAt lists

### Version 2.0.0

* Supports Umbraco 10+ only - for Umbraco 8 or 9 install version 1.1.0
* Hours are now optional, allowing for a Days Open/Closed facility without the need to specify times.
* Special Days can now be default to closed when added.
* System.DayOfWeek is now included in the StandardHours View Model, assisting with the ability to render a localised Day.

### Version 1.1.0

* Closed Times can now be made optional by configuration (breaking change)

### Version 1.0.0

* Supports Umbraco 8+

### Version 0.2.2 ***Potential BREAKING Change***

* Changes the Hours from string to DateTime in the View Model to enable better localisation support.

### Version 0.2.1

* Removes the Id property from the View Models since it's no longer populated anyway.

### Version 0.2.0

* Removes the Id property from the editor as it's redundant

## Logo

The package logo uses the "open hours" (by Gregor Cesnar) icon from the Noun Project, licensed under CC BY 3.0 US.
