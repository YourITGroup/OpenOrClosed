# Time zones for Standard and Special Business Hours — design

> **Draft, 13 December 2026.** Not yet approved. The approach under *Approaches* is a
> recommendation and has not been chosen. *Open questions* lists the decisions only the maintainer
> can make. Issue: [#93](https://github.com/umbraco-community/OpenOrClosed/issues/93).

## Context

#93 asks for a time zone on the Standard and Special Business Hours editors. The reporter runs
several branches, consumes the hours through the Delivery API, and currently shifts the times in
their own rendering code by a fixed offset. That breaks once branches span more than one zone,
because nothing in the data says which zone a time belongs to.

### What the code actually does today

The issue describes the times as "effectively in the timezone of the machine running the site". That
is only half right, and the difference shapes the design.

**Times are stored and returned as wall-clock times, with no zone and no conversion.** The editor
writes a bare time such as `"09:00:00"`.
[`BareTimeDateTimeJsonConverter`](../../../OpenOrClosed/Serialization/BareTimeDateTimeJsonConverter.cs)
reads it as a time of day. [`HoursDate.OnDate`](../../../OpenOrClosed/PropertyValueConverters/HoursDate.cs)
places it on a date. The result is a `DateTime` with `Kind = Unspecified`, which the Delivery API
writes as `"2026-12-14T09:00:00"`, without an offset. Nothing converts it to or from UTC. "09:00"
means 09:00 wherever the branch is. What's missing is any statement of *where* that is.

**The server clock does matter in one place: deciding what "today" is.** All three converters take
today from `DateTime.Now`:

- [`StandardHoursConverter`](../../../OpenOrClosed/PropertyValueConverters/StandardHoursConverter.cs)
  uses it to choose which Monday-to-Sunday week the days are dated into.
- [`SpecialHoursConverter`](../../../OpenOrClosed/PropertyValueConverters/SpecialHoursConverter.cs)
  uses it to decide which dates are old when **Remove Old Dates** is on.
- [`HolidaysConverter`](../../../OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs) uses it
  to decide which holidays have expired.

On a server running in UTC (Azure App Service, as in the issue), a Sydney branch at 08:00 on
Monday local time gets dates from the previous week, because it is still Sunday in UTC. Its special
dates also expire ten or eleven hours late. This is a real bug, separate from the display problem,
and it is the part a time zone fixes on the server.

So a time zone has two jobs:

1. **Label the data**, so consumers can turn a wall-clock time into an instant (for countdowns,
   "open now", or showing the hours in a visitor's own zone) without hardcoding an offset.
2. **Fix "today"**, so week anchoring and old-date removal follow the branch's calendar, not the
   server's.

## Goals

- One time zone per property value, chosen by the editor, shown once above the rows.
- An allowed list of zones on the data type, configured the way Umbraco's *Date Time (with time
  zone)* data type does it, plus a default zone for new values.
- The zone appears in the Razor models and the Delivery API, along with times that carry their UTC
  offset.
- When a zone is set, "today" is evaluated in that zone.
- Off by default. A data type with time zones off behaves exactly as it does today.

## Non-goals

- **Converting stored times.** The stored times stay wall-clock times. A branch that opens at 09:00
  opens at 09:00 local time all year, including across a daylight-saving change, and the stored
  value does not change when the zone does.
- **A zone per day or per range.** The issue asks for one per value, and nobody has asked for more.
- **Weekly Hours and Holidays in the first release.** See *Open questions*, question 1. The design
  keeps them possible.

## Anti-goals

These would make this a failure even if it technically worked:

- **Existing output changing for anyone who doesn't turn the feature on.** That includes
  `opensAt` and `closesAt` gaining an offset or changing type. Consumers like the reporter already
  correct these values themselves, and a silent change would make them apply the correction twice.
- **Existing stored values being rewritten**, or a migration being needed to keep them readable.
- **Switching a data type from Standard Business Hours to Weekly Hours breaking again.** That path
  was fixed in 17.3.1. A new stored shape must not reintroduce the "closed all week" failure.

## Approaches

### A. Time zone on the data type only

The data type gets one fixed zone. Editors choose nothing.

- **For:** no change to the stored value, no editor UI, tiny server change.
- **Against:** branches in different zones need one data type per zone, and a content editor can't
  fix a branch's zone without a developer. That is the multi-branch case the issue is about.
  **Rejected.**

### B. Store the zone in the value: `{ "timeZone": …, "days": [...] }` *(recommended)*

When the data type has time zones on, the editor writes an object wrapping the existing array.
With them off, it keeps writing the bare array it writes today.

- **For:**
  - The value is self-contained. Clipboard copy, uSync, Deploy and the 3.x upgrade all carry the
    zone with no extra wiring.
  - It follows Umbraco's own precedent: the *Date Time (with time zone)* editor stores
    `{ date, timeZone }`.
  - Data types with the feature off are untouched, byte for byte.
- **Against:**
  - Every reader of the stored value must accept both shapes: `StoredValueJson`, the Weekly Hours
    converter for a switched data type, the two editors and the two paste translators.
  - A branch with both Standard and Special Hours chooses its zone twice, and the two can disagree.

### C. A separate Time Zone property that the hours properties point at

The package ships a small Time Zone property editor. The hours data types get a setting naming the
sibling property to read the zone from, and the converters look it up on the same node.

- **For:** one zone per branch, shared by Standard, Special, Weekly and Holidays, so they can't
  disagree. Stored hours values don't change.
- **Against:**
  - It couples converters to a property alias that a developer must type correctly. A missing or
    renamed property fails silently.
  - Varying by culture complicates it (the zone property and the hours property may vary
    differently).
  - Copy and paste between nodes no longer carries the zone.
  - Delivery API consumers fetching a single property don't get the zone unless the converter adds
    it.
  - It isn't what the issue asks for.

**Recommendation: B.** It is what the reporter described, it matches Umbraco's precedent, and it
keeps the feature opt-in per data type with no effect on anyone else. C's real advantage, a single
zone per branch, is better met later by the default zone on the data type. If the two properties
disagreeing turns out to bite in practice, C can be added on top: a "read zone from property"
setting that overrides the stored one.

## Design (assuming B)

### Data type settings (Standard and Special Business Hours)

| Alias | UI | Meaning |
|---|---|---|
| `enableTimeZone` | `Umb.PropertyEditorUi.Toggle` | Off by default. With it off, nothing below applies. |
| `timeZones` | `Umb.PropertyEditorUi.TimeZonePicker` | Allowed zones. Same value shape as Umbraco's own: `{ mode: 'all' \| 'local' \| 'custom', timeZones: string[] }`. |
| `defaultTimeZone` | single zone picker (builder's call: a `uui-select` over `getTimeZoneList()`) | Pre-selected for new values. Empty means "the editor's browser zone, if allowed; otherwise the first allowed". |

`Umb.PropertyEditorUi.TimeZonePicker` and `getTimeZoneList` / `getClientTimeZone` are public in
`@umbraco-cms/backoffice` 17, so no list of zones ships with the package.

### Stored value

- **Time zones off** (and every value saved before this release): the bare array, as today.
- **Time zones on:** `{ "timeZone": "Australia/Sydney", "days": [ …the same rows as today… ] }`.
  `timeZone` is an IANA id. The rows keep their current shape and their bare `"09:00:00"` times.

Read rules, the same on server and client:

- An array is `{ timeZone: null, days: array }`.
- An object with a `days` array is itself.
- Anything else is treated as empty, as malformed JSON is today.

Turning the feature **off** on a data type doesn't rewrite values. The wrapped values stay readable,
and the next save writes a bare array. Turning it **on** wraps each value the next time it is saved.
Until then, it reads with the default zone (see below).

### Editor

- With the feature on, a single zone selector sits above the rows. Its options are filtered by
  `timeZones`, and it shows each zone's current offset the way Umbraco's picker does.
- Changing the zone changes only `timeZone`. Times are not shifted: 09:00 stays 09:00.
- A stored zone that is no longer in the allowed list is still shown and selected, marked as not
  allowed, so opening a document never silently changes its value.
- Loading must not mark the document dirty. This repeats the rule followed for the comment fix in
  #97: normalise on load before the first value is reported.
- The paste translators accept both shapes. Pasting a value carries its zone if the target has the
  feature on, and drops it if not.

### Server

- `StoredValueJson` gains a reader for the two shapes, producing a small intermediate
  `{ TimeZone, Days }`. `ConvertSourceToIntermediate` stays pure deserialisation, per the caching
  rule recorded on the converters.
- **Effective zone** = the stored `timeZone`, or else the data type's `defaultTimeZone`, or else
  none.
- **Today**: with an effective zone, today is `TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone)`;
  with none, it stays `DateTime.Now` exactly as now. An id the server can't resolve
  (`FindSystemTimeZoneById` throws) is treated as no zone and logged once. It never throws from a
  converter. .NET on Linux and on Windows with ICU both accept IANA ids.
- **Weekly Hours converter**: reads the wrapped shape too (it unwraps `days`), so the 17.3.1 path of
  switching a data type from Standard to Weekly keeps working.
- The `today` and `zone` parameters stay injectable on the `internal static` helpers, so tests run
  against fixed dates and zones.

### Output: additive only

The existing members keep their types, values and JSON. New members appear only when an effective
zone exists, and are `null` otherwise.

| Model | New member | JSON | Example |
|---|---|---|---|
| `DaysViewModel`, `SpecialDaysViewModel` | `string? TimeZone` | `timeZone` | `"Australia/Sydney"` |
| `HoursViewModel` | `DateTimeOffset? OpensAtOffset` | `opensAtOffset` | `"2026-12-14T09:00:00+11:00"` |
| `HoursViewModel` | `DateTimeOffset? ClosesAtOffset` | `closesAtOffset` | `"2026-12-14T17:00:00+11:00"` |

Each offset is computed for that date, so daylight saving is right for each day of the week
separately.

`GetPropertyValueType` stays `IEnumerable<…>`, so no Razor view or Models Builder model changes.
Putting the zone on each day repeats it, but it keeps the value's type stable. The alternative, a
wrapper type when the feature is on, would make the C# type of a property depend on a data type
setting.

## Left to the builder

- **Wall-clock times that don't exist or happen twice** on a daylight-saving changeover (02:30 on
  the spring-forward night). Proposed: a time in the gap moves forward by the gap, and an ambiguous
  time takes the earlier (daylight) offset. Document whichever is chosen in the README.
- The exact selector element (`uui-select` versus a combobox with search). The full list has about
  400 zones, so search is worth having in `all` mode.
- Localisation keys for the new labels, following the localisation spec.
- README: a section on time zones, including a worked "open now" example using `OpensAtOffset`.

## Testing

- **Server:**
  - Both stored shapes deserialise.
  - The week anchor and Remove Old Dates use the zone's today. Include the Sydney-on-Monday-morning
    case against a UTC server.
  - The offsets are right either side of a daylight-saving change.
  - An unknown id falls back without throwing.
  - With the feature off, output is identical to before the change (a golden JSON test against the
    current Delivery API output).
  - The Weekly converter reads a wrapped Standard value.
- **Client (component tests):**
  - The selector appears only when the feature is on, and is filtered by the allowed zones.
  - Changing the zone does not touch the times.
  - Loading does not fire a change event.
  - A disallowed stored zone is kept.
  - The paste translators accept both shapes.
- **Manual:** a Delivery API response for a node in a zone at least ten hours from the server's,
  checked just after local midnight.

## Open questions

1. **Should Weekly Hours and Holidays get the same treatment?** The README steers new builds towards
   them. They share the "today" bug, and `IsOpenAt` already takes an instant that callers must
   convert themselves. Leaving them out keeps this release small. Including them means the zone
   question has to be settled once for both editor families, which points back towards a single
   zone per branch (approach C).
2. **Confirm what the reporter is seeing.** The output carries no offset. Find out whether their
   shift corrects the server's "today", or whether something in their pipeline reads the times as
   UTC. The answer decides whether the `…Offset` members are what they need, or whether the "today"
   fix alone would have done it.
3. **Default zone when the feature is on but none is set:** the data type's `defaultTimeZone`, as
   proposed, or require the editor to pick one before saving?
