# Time zones for the business hours editors — design

> **Draft, 13 December 2026.** Not yet approved. The maintainer has decided:
>
> - The developer chooses where the zone comes from: fixed on the data type, or read from another
>   property.
> - All four editors are in scope.
> - The zone property must be on the same element as the hours.
> - The package ships its own Time Zone property editor.
> - With a zone, `opensAt` / `closesAt` carry no offset; the instant is in the new `…Offset` fields.
>
> See *Decisions* at the end. Issue:
> [#93](https://github.com/umbraco-community/OpenOrClosed/issues/93).

## Context

#93 asks for a time zone on the Standard and Special Business Hours editors. This design extends it
to Weekly Hours and Holidays as well: they have the same gap, and a single zone property on a page
should serve every hours property on it. The reporter has
several locations (branches of the business), reads the hours through the Delivery API, and
currently shifts the times in their own rendering code by a fixed offset. That breaks once
locations span more than one zone, because nothing in the data says which zone a time belongs to.

### What the code does today

The issue describes the times as "effectively in the timezone of the machine running the site". That
is only half right, and the difference shapes the design.

**Times are stored as wall-clock times, with no zone.** The editor writes a bare time such as
`"09:00:00"`.
[`BareTimeDateTimeJsonConverter`](../../../OpenOrClosed/Serialization/BareTimeDateTimeJsonConverter.cs)
reads it as a time of day, and [`HoursDate.OnDate`](../../../OpenOrClosed/PropertyValueConverters/HoursDate.cs)
places it on a date. "09:00" means 09:00 wherever the location is. What's missing is any statement
of *where* that is.

**How that time is returned differs between the two older editors**, because `OnDate` keeps the
`Kind` of the date it is given:

- **Special Business Hours** dates come from the stored `"YYYY-MM-DD"` with `Kind = Unspecified`.
  The Delivery API writes `"2026-12-14T09:00:00"`, with no offset.
- **Standard Business Hours** dates come from `DateTime.Now.Date`, which has `Kind = Local`. The
  Delivery API writes **the server's offset**: `"2026-12-14T09:00:00+00:00"` on a UTC server, or
  `"+11:00"` on a Sydney one. (Verified by serialising the converter's output under both zones.)
  That labels a Sydney 09:00 as 09:00 UTC, which is the wrong instant. A client that parses it
  will shift it into the visitor's zone, and that is very likely what the reporter's fixed offset
  corrects.

**The server clock does matter in one place: deciding what "today" is.** The converters take today
from `DateTime.Now`:

- [`StandardHoursConverter`](../../../OpenOrClosed/PropertyValueConverters/StandardHoursConverter.cs)
  uses it to choose which Monday-to-Sunday week the days are dated into.
- [`SpecialHoursConverter`](../../../OpenOrClosed/PropertyValueConverters/SpecialHoursConverter.cs)
  uses it to decide which dates are old when **Remove Old Dates** is on.
- [`HolidaysConverter`](../../../OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs) uses it
  to decide which holidays have expired.

On a server running in UTC (Azure App Service, as in the issue), a Sydney location at 08:00 on
Monday local time gets dates from the previous week, because it is still Sunday in UTC. Its special
dates also expire ten or eleven hours late.

So a time zone has two jobs:

1. **Label the data**, so consumers can turn a wall-clock time into an instant (for countdowns,
   "open now", or showing the hours in a visitor's own zone) without hardcoding an offset.
2. **Fix "today"**, so week anchoring and expiry follow the location's calendar, not the server's.

## Goals

- All four editors take part: Standard Business Hours, Special Business Hours, Weekly Hours and
  Holidays.
- The developer decides, per data type, where the zone comes from:
  1. **Fixed on the data type.** Every property using that data type is in the configured zone.
  2. **Read from another property** on the same page (or the same block), named by alias. Each
     location page carries its own time zone picker, and every hours property on that page follows
     it.
- The zone appears in the Razor models and the Delivery API, along with times that carry their UTC
  offset.
- When a zone applies, "today" is evaluated in that zone.
- Off by default. A data type with neither setting behaves exactly as it does today.

## Non-goals

- **Converting stored times.** The stored times stay wall-clock times. A location that opens at
  09:00 opens at 09:00 local time all year, including across a daylight-saving change, and the
  stored value does not change when the zone does.
- **A zone per day or per range.**
- **Content editors choosing a zone inside the hours editor itself.** The zone lives on the data
  type or in its own property. This is what lets one zone serve every hours property on a page.

## Anti-goals

These would make this a failure even if it technically worked:

- **Existing output changing for anyone who doesn't configure a zone.** That includes `opensAt` and
  `closesAt` changing type or format. This holds even for Standard Hours' server offset, wrong as it
  is: consumers like the reporter already correct for it, and a silent change would make them apply
  the correction twice. Configuring a zone is the opt-in that fixes it (see *Per editor*).
- **Stored hours values changing shape, or needing a migration.** Nothing in this design writes the
  zone into an hours value.
- **Opening a document marking it dirty.**

## Approaches

### Where the zone is recorded

| | Approach | Outcome |
|---|---|---|
| A | **The developer chooses: fixed on the data type, or read from another property** | **Chosen** (maintainer's direction) |
| B | The content editor picks a zone inside each hours property, stored as `{ timeZone, days }` | Rejected |
| C | Fixed on the data type only | Rejected: locations in different zones would need one data type per zone |

B was the first draft's recommendation. It is rejected for two reasons:

- A page with Standard and Special Hours (or all four editors) would pick the zone two to four
  times, and nothing would stop them disagreeing.
- It changes the stored shape that every reader, the clipboard, and the switch from Standard to
  Weekly Hours depend on.

A keeps the stored values untouched and gives a location page one zone.

### How a property-sourced zone reaches the output

| | Approach | Outcome |
|---|---|---|
| A1 | **Resolve at read time:** the converter reads the zone property from the same element when it converts the hours | **Recommended** |
| A2 | Copy into the value, the way Our.Umbraco.GMaps' property mapping does: the editor watches the zone property through `UMB_PROPERTY_DATASET_CONTEXT` and writes the zone into the hours value | Rejected |

A2 rejected:

- It creates a second copy of the zone, which goes stale whenever the zone property changes
  outside the backoffice (imports, the Management API, code), or on content saved before the
  mapping was configured.
- It brings back the stored-shape change that B was rejected for.
- It needs GMaps' settle-on-load machinery to avoid marking documents dirty.

GMaps copies because a map pin *is* data owned by the map. A time zone is not owned by the hours,
so A1 keeps a single source of truth.

The **editor** still uses GMaps' technique to *show* the zone: it observes the zone property
through `UMB_PROPERTY_DATASET_CONTEXT`, read-only. The scoping is the same: the nearest dataset
wins, so inside a block it sees that block's properties.

## Design

The design covers all four editors. They share the same two settings, one resolver on the server
and one zone line in the editor. What differs is what the zone changes in each one's output,
covered under *Per editor* below.

### Data type settings (all four editors)

| Alias | UI | Meaning |
|---|---|---|
| `timeZone` | single zone picker (see *Time Zone property editor* below) | The fixed zone. When `timeZoneProperty` is also set, this is the fallback when that property is missing, empty or invalid. |
| `timeZoneProperty` | `Umb.PropertyEditorUi.TextBox` | Alias of a property on the same element whose value is the zone. |

Neither set means no zone: today's behaviour, unchanged.

**Resolution order:**

1. If `timeZoneProperty` is set, use that property's value, provided it is a zone id the server
   recognises.
2. Otherwise, or if step 1 gave nothing usable, use `timeZone`, if set.
3. Otherwise, no zone.

This gives the developer both of the requested choices, plus a sensible combination: per-page zones
with a site-wide default for pages that haven't set one.

### What the zone property may be

Any property whose value converts to a string holding an IANA zone id (`"Australia/Sydney"`). For
example, a Textstring or a Dropdown works. Umbraco 17 has no standalone time-zone property editor
for content, so the package ships one (next section). Using it is the recommended setup, but it
isn't required.

### Time Zone property editor (new)

A small editor, `OpenOrClosed.TimeZone`:

- **Value:** a plain string IANA id, so any converter or consumer reads it as a string.
- **Data type setting:** `timeZones`, using `Umb.PropertyEditorUi.TimeZonePicker`. The value shape
  matches Umbraco's own: `{ mode: 'all' | 'local' | 'custom', timeZones: string[] }`.
- **UI:** a searchable select over `getTimeZoneList()` from `@umbraco-cms/backoffice`, filtered by
  that setting, showing each zone's current offset. The full list is about 400 zones, so search
  matters in `all` mode.
- **Value converter:** returns `string?`. The Delivery API output is the same string.

The same single-zone UI is used for the hours data types' `timeZone` setting.

### Server

- A single resolver, `HoursTimeZone.Resolve(IPublishedElement owner, IPublishedPropertyType propertyType)`,
  returns a `TimeZoneInfo?`:
  - It reads the alias from config through `DataTypeConfig`, never with a hard cast.
  - It reads the property from `owner`, so inside a block it sees that block's element. This
    matches the editor's scoping.
  - It calls `FindSystemTimeZoneById`. An unknown id falls through to the data type zone and is
    logged once per id. It never throws from a converter. .NET on Linux, and on Windows with ICU,
    accepts IANA ids.
- **Where it runs:** only in `ConvertIntermediateToObject` and
  `ConvertIntermediateToDeliveryApiObject`. `ConvertSourceToIntermediate` stays pure
  deserialisation, as the existing converter notes require.
- **Cache levels don't change:**
  - Standard Business Hours, Special Business Hours and Holidays stay `None`, because they depend
    on today.
  - Weekly Hours can stay `Element`. Its output has no dates, and the zone comes from the same
    element or from the data type. Either of those changing republishes the element, which clears
    the cached value. A test pins this (see *Testing*).
- **Culture** *(builder-check call)*: the zone property is read **invariant** (culture `""`). A
  location's time zone doesn't depend on the reader's language. Reading it per culture would also
  break Weekly Hours' `Element` cache, which would keep whichever culture's zone was read first.
  - A zone property that varies by culture reads as empty and falls back to the data type zone.
  - The editor flags it: `"Time zone" varies by culture - make it invariant`.
  - The README states that the zone property must be invariant.
- **Today:** with a zone, today is `TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone).Date`.
  Without one, it stays `DateTime.Now.Date`, exactly as now. The `internal static` helpers take
  `today` and `zone` as parameters, so tests use fixed values.

### Output: additive only

The existing members keep their types, values and JSON. New members are present only when a zone
resolves, and are `null` otherwise. No `GetPropertyValueType` changes, so no Razor view or Models
Builder model changes. Delivery API consumers get the zone with each hours property, so they don't
need to fetch the zone property as well.

### Per editor

**Standard and Special Business Hours.** These output dated times, so they gain offsets as well as
the zone.

**Decided:** when a zone applies, `opensAt` and
`closesAt` become **wall-clock times with no offset** in both editors (`Kind = Unspecified`). That
matches Special Hours today, and it drops the misleading server offset from Standard Hours. The
correct instant is in the new `…Offset` members. The rule for both editors is then: `opensAt` is the
time on the location's clock, and `opensAtOffset` is the same moment as an instant. In Razor,
`OpensAt` keeps the same wall-clock value either way; only its `Kind` changes. With no zone
configured, nothing changes, server offset included.

| Model | New member | JSON | Example |
|---|---|---|---|
| `DaysViewModel`, `SpecialDaysViewModel` | `string? TimeZone` | `timeZone` | `"Australia/Sydney"` |
| `HoursViewModel` | `DateTimeOffset? OpensAtOffset` | `opensAtOffset` | `"2026-12-14T09:00:00+11:00"` |
| `HoursViewModel` | `DateTimeOffset? ClosesAtOffset` | `closesAtOffset` | `"2026-12-14T17:00:00+11:00"` |

- Each offset is computed for that row's date, so daylight saving is right for each day separately.
- The zone goes on each day rather than on a wrapper, so the value stays `IEnumerable<…>`.
- Today (week anchoring, Remove Old Dates) is evaluated in the zone.

**Weekly Hours.** The output is a recurring week of `TimeSpan` ranges with no dates, so there is
nothing to attach an offset to (an offset depends on the date, because of daylight saving).

| Model | New member | JSON |
|---|---|---|
| `WeeklyHoursDay` | `string? TimeZone` | `timeZone` |

The zone does its real work in the extension methods below.

**Holidays.** The output is a schedule of date ranges and `TimeSpan` hours.

| Model | New member | JSON |
|---|---|---|
| `HolidaySchedule` | `string? TimeZone` | `timeZone` |

- *Remove Expired Holidays* evaluates today in the zone. `HolidaysConverter.Today` currently uses
  `DateTime.Now`.
- No offsets are added. A holiday spans whole days, and its hours come from a `TimeSpan` track, as
  with Weekly Hours.

### Extension methods (`OpeningHoursExtensions`)

`OpeningHoursOn(DateOnly)` and `IsOpenAt(DateTime)` stay exactly as they are: they treat their input
as the location's local date and time, which is what callers pass today. Added alongside them:

| New member | Behaviour |
|---|---|
| `IsOpenAt(this IEnumerable<WeeklyHoursDay>, DateTimeOffset instant, HolidaySchedule? holidays = null)` | Converts `instant` into the zone, then answers as `IsOpenAt(DateTime)` does. This is the "is it open right now" call: `weekly.IsOpenAt(DateTimeOffset.UtcNow, holidays)`. |
| `OpeningHoursToday(this IEnumerable<WeeklyHoursDay>, HolidaySchedule? holidays = null)` | `OpeningHoursOn` for today in the zone. |
| `OpeningHoursForDate.TimeZone` (`string?`) | The zone the result was resolved in. |
| `OpeningHoursForDate.StartOf(HoursRange)` / `EndOf(HoursRange)` → `DateTimeOffset?` | A range as instants on that date. `null` without a zone. `24:00` becomes midnight at the start of the next day. |

- **Which zone:** the weekly property's zone. The holidays' zone is used only if the weekly property
  has none. On a page where both read the same zone property, the two always agree.
- **Without a zone:** the `DateTimeOffset` overloads fall back to server-local time, matching how
  the `DateTime` versions behave today, and say so in their XML docs.

### Editor (all four)

- **No zone configured:** no change.
- **Zone configured:** one read-only line above the rows, for example:

  ```
  🌐 Times are in Sydney time (UTC+11:00) · from "Time zone"
  ```

  The source reads "from data type" or `from "<property name>"`. When the property is empty and the
  data type zone applies, the line says so: `"Time zone" is empty, using Sydney time`.
- **A `timeZoneProperty` alias that doesn't exist** in the current dataset *(builder-check call)*:
  - **With a data type zone set:** this is a valid setup. One data type can be shared by a page and
    a block, and only the page has the zone property. The line shows the fallback, for example
    `Times are in Sydney time (UTC+11:00) · from data type ("Time zone" isn't on this element)`.
  - **Without a data type zone:** this is a developer mistake. It shows a warning in place of the
    line, the way GMaps shows misconfigured mapping aliases.
  - The server never logs a missing alias, because the setup can be valid. It logs an *unknown zone
    id* once per id.
- The line updates live as the zone property changes on the page, before saving. It's read-only:
  the editor never writes the zone anywhere, so loading can't mark the document dirty.
- It is one shared element (for example `ooc-time-zone-line`), placed above the rows in Standard and
  Special Business Hours, above the seven timelines in Weekly Hours, and above the default-hours
  track in Holidays.
- **The editors' own idea of "today"** comes from the browser's time zone. This covers `todayIso()`
  in [`holiday.ts`](../../../OpenOrClosed/Client/src/holidays/holiday.ts), Holidays' *Expired*
  marking and a new holiday's default dates, Special Hours' Remove Old Dates in the editor, and
  `todayKey()` in
  [`special-hours/clipboard/paste.translator.ts`](../../../OpenOrClosed/Client/src/special-hours/clipboard/paste.translator.ts),
  which rejects a pasted value whose dates have all passed.
  With a zone, all of these should use today in that zone, so the editor and the converter agree.
  An editor in London working on a Sydney page should see Sydney's today.

## Known limitation

The zone property must be on the **same element** as the hours. Property groups and tabs don't
matter: every property on a page, in any group on any tab, belongs to the same content item, so it
is reachable. The boundary is a **block** (Block List, Block Grid or rich text block), whose
properties belong to the block's own element type:

- Hours and zone property both inside the same block: works. Each location block can have its own
  zone.
- Hours inside a block, zone picker on the page: **not** reachable. Neither side can
reach it: the server's `owner` is the block element, and the editor's nearest dataset is the
block's. A data type zone still applies there as the fallback (see *Editor*). The README must say
this plainly.

## Left to the builder

- **Wall-clock times that don't exist or happen twice** on a daylight-saving changeover (02:30 on
  the spring-forward night). Proposed: a time in the gap moves forward by the gap, and an ambiguous
  time takes the earlier (daylight) offset. Document whichever is chosen in the README.
- Localisation keys for the new labels and warning, following the localisation spec.
- The setting labels and descriptions.
- README:
  - a section on time zones covering both setups and the block limitation
  - a worked "open now" example using `OpensAtOffset`

## Testing

- **Server:**
  - Resolution order: property wins; an empty or invalid property falls back to the data type; no
    configuration gives no zone.
  - The week anchor, Remove Old Dates and Remove Expired Holidays use the zone's today. Include the
    Sydney-on-Monday-morning case against a UTC server.
  - The new `IsOpenAt(DateTimeOffset)` and `OpeningHoursToday`:
    - an instant just after local midnight, when it is still the previous day in UTC
    - a range ending at `24:00`
    - a holiday overriding the weekly hours in the zone's today
  - The weekly zone takes precedence over the holidays' zone.
  - The Weekly Hours converter at cache level `Element` picks up a changed zone property once the
    element is republished.
  - The offsets are right either side of a daylight-saving change.
  - An unknown id falls back without throwing.
  - Changing the zone property changes the output without the hours property changing, which
    guards against caching.
  - With nothing configured, output is identical to before the change. Use a golden JSON test
    against the current Delivery API output, run with the process time zone pinned (for example
    `TZ=UTC`), because Standard Hours' output contains the server's offset.
  - With a zone, `opensAt` has no offset in both editors and `opensAtOffset` has the zone's offset.
  - A culture-variant zone property falls back to the data type zone.
- **Client (component tests):**
  - The zone line appears only when a zone is configured, in each of the four editors.
  - Holidays' *Expired* marking, a new holiday's default date, Special Hours' Remove Old Dates and
    its paste check use the zone's today.
  - A missing alias shows the fallback wording when a data type zone is set, and a warning when it
    isn't.
  - It follows the zone property live.
  - It shows the fallback wording and the missing-alias warning.
  - Loading does not fire a change event.
  - The Time Zone editor filters by its allowed list and writes a plain string.
- **Manual:** a Delivery API response for a page whose zone is at least ten hours from the server's,
  checked just after local midnight.

## Decisions

Made by the maintainer on 13 December 2026:

- **The developer chooses the zone's source per data type:** fixed on the data type, or read from
  another property, with the data type zone as the fallback.
- **All four editors are in scope.**
- **The zone property must be on the same element** (page or block) as the hours. Hours inside a
  block can't read a zone picker on the page, and that is accepted.
- **The package ships the Time Zone property editor.**
- **With a zone configured, `opensAt` / `closesAt` drop their offset** in Standard and Special
  Business Hours: they are the location's wall-clock time, and the instant is in `opensAtOffset` /
  `closesAtOffset`. Without a zone, nothing changes, including Standard Hours' server offset.
- **The README's coverage of the new offset fields is not driven by the reporter's setup.** Their
  fixed-offset workaround is out of scope for this design.
