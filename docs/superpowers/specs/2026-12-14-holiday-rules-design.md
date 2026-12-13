# Rule-based holidays and a holiday registry — design

> **Approved 14 December 2026; amended the same day after the UI review** (holidays from another
> country's list; region pickers for Default region). Issue:
> [#91](https://github.com/umbraco-community/OpenOrClosed/issues/91).
>
> The maintainer has decided:
>
> - Rule-based dates belong in the **Holidays** editor.
> - Editors **pick a country, and optionally a state or region**, and get all of its holidays. Any
>   country, not just Australia, including holidays on other calendars, such as Chinese New Year.
> - Holidays are defined as **rules in JSON files** in a **separate, open-source GitHub repository**,
>   so anyone can contribute without a release of this package.
> - **Approach B:** the registry publishes rules and the package works the dates out. The
>   **C# rule engine is its own NuGet package**, released independently.
> - The site can **choose** to take dates from the registry ready-made, or to work them out
>   locally from the rules.
> - Editors can widen a holiday by days before and after it (for example, a Christmas closure).
> - Editors can add a single holiday from **any** country's list, not only their own region's: for
>   example Chinese New Year on a Victorian café's page.
>
> Everything else here is a proposal. The calls the author made are marked **(call)** and listed
> under *Decisions* at the end.

## Context

#91 asks for dates set by a rule rather than by a fixed date: "First Monday in January", "Every
other Thursday", "Last Sunday of the Month" and Easter. The conversation widened it. What the
maintainer actually needs is a library of standard holidays, such as Easter, Christmas and Chinese
New Year, that editors can pick by region instead of typing dates. Some of these holidays move
every year: Easter follows the moon, and Chinese New Year follows the Chinese lunisolar calendar.

### What the code does today

- A [`Holiday`](../../../OpenOrClosed/Models/Holiday.cs) has a name, an inclusive `start`/`end`
  date pair, `repeatYearly`, and an hours mode (`default`, `closed` or `custom`) with its hours.
  [`HolidaySchedule`](../../../OpenOrClosed/Models/HolidaySchedule.cs) holds a list of holidays,
  `defaultHours` and the resolved `timeZone`.
- [`OpeningHoursExtensions.Covers`](../../../OpenOrClosed/Extensions/OpeningHoursExtensions.cs) is
  the only code that decides whether a holiday applies to a date. A repeating holiday is tested
  against this year's and the previous year's occurrence. `MatchingHoliday` picks the earliest
  occurrence start, and ties go to list order.
- [`HolidaysConverter`](../../../OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs)
  projects the stored value for Razor and the Delivery API. It drops expired holidays when the
  **Remove expired holidays** setting is on, works out "today" in the location's zone (#93), and
  uses `PropertyCacheLevel.None` because the result depends on the date.
- The client mirrors the date rules in
  [`holiday.ts`](../../../OpenOrClosed/Client/src/holidays/holiday.ts): `isExpired` and
  `isValidDate`. The dialog is
  [`ooc-holiday-modal.element.ts`](../../../OpenOrClosed/Client/src/holidays/ooc-holiday-modal.element.ts).
- The package has **no Management API endpoints yet**. Everything the editors need is in the
  browser today.

### Prior art: date-holidays

[date-holidays](https://github.com/commenthol/date-holidays) (JavaScript) is close to the registry
described above. It has:

- over 200 countries, broken down into states and regions with ISO 3166-2 codes (`AU` → `VIC`);
- a rule language, set out in its
  [specification](https://raw.githubusercontent.com/commenthol/date-holidays/master/docs/specification.md),
  covering:
  - fixed dates;
  - Easter and Orthodox Easter offsets (`easter -2`);
  - nth weekdays (`4th thursday in November`);
  - weekday shifts and substitute days (`substitutes 03-02 if sunday then next monday`);
  - the Chinese (`chinese 01-0-01`), Korean, Vietnamese, Hijri, Hebrew, Persian (Jalaali), Julian,
    Bengali Revised and Tibetan calendars;
  - equinoxes and solstices;
  - year conditions (`in even years`, `every 4 years since 2000`), plus `active` ranges and
    `disable` lists.

Its code is ISC-licensed. Its **data is CC BY-SA 4.0** (its `LICENSE` and `holidays.json` say 4.0
from release 4.0.1; older releases said 3.0), much of it from Wikipedia. Anything built from that
data must credit it and use the same licence. Its rule engine is JavaScript only. The package
already ships the data as one compiled `data/holidays.json`, so the import reads JSON, not YAML.
The Hijri and Hebrew calendars are lookup tables, not formulas: Hijri covers 1969 to 2077 and
Hebrew 1968 to 2100.

## Goals

1. Editors pick a **region**: a country, or a country plus a state or region. The region's holidays
   then apply automatically, every year, with no dates typed in.
2. Editors can **switch off** any region holiday they don't close for, and give any region holiday
   its own hours mode (usual, closed or custom).
3. Editors can still add **their own holidays**:
   - fixed dates, as today;
   - or a **rule**: a date each year, days around Easter, the nth or last weekday of a month (in one
     month or in every month), or every N weeks from a start date;
   - or **one holiday from any region's list**, such as Chinese New Year from China's, whatever
     region the value itself has.
   - Any kind can be **widened** by days before and after.
4. The holiday definitions live in a **separate open-source registry repository**. Adding a holiday,
   a region or a correction there reaches sites without a release of OpenOrClosed.
5. The date engine is a **separate NuGet package** with no Umbraco dependency, released on its own
   schedule.
6. A site can choose its **holiday source**: work dates out locally from the registry's rules, or
   use the registry's published dates.
7. Razor helpers (`IsOpenAt`, `OpeningHoursOn`, …) and the Delivery API both reflect region and
   rule holidays, in the location's time zone.

## Non-goals

- Editing the registry from the backoffice. Contributions go through GitHub.
- Rule-based dates in the Special Business Hours, Standard Hours or Weekly Hours editors.
- Holidays that no rule can predict, such as AFL Grand Final Day or a one-off day of mourning. The
  registry can list them as dated entries once announced, but nothing calculates them in advance.

## Anti-goals

These would make it a failure even if it technically worked:

- **A page render or an `IsOpenAt` call that waits on the network.** Nothing on the request path may
  make an HTTP call. Registry files are fetched in the background and kept on disk.
- **A site with no internet access that has no holidays.** The package must work offline with a
  bundled copy of the rules.
- **A registry change that breaks sites running an older engine.** Files the installed engine can't
  read must be skipped, not half-applied.
- **Two engines that disagree.** There is exactly one engine: the C# one. The browser never works
  out dates itself; it asks the server.

## Architecture

There are three deliverables, each in its own place and on its own release schedule:

```
┌──────────────────────── YourITGroup/HolidayRules (new, open source) ─────────────────────────────┐
│  rules/<CC>.json  ── rule files, one per country, regions inside  (CC BY-SA 4.0)                 │
│  src/HolidayRules/ ── the C# engine (NuGet, MIT)                                                  │
│  CI: validate every rule file with the engine; check against date-holidays; publish site/        │
│  site/ (GitHub Pages): index.json, rules/<CC>.json, dates/<CC>[/<STATE>[/<REGION>]].json          │
└──────────────────────────────────────────────────────────────────────────────────────────────────┘
                     │ NuGet: the engine                        │ HTTPS: published files
                     ▼                                          ▼
┌──────────────────────────────────────── OpenOrClosed ──────────────────────────────────────────┐
│  Holidays value: region, region overrides, own holidays (fixed or rule)                        │
│  Registry client: background fetch → disk cache → bundled snapshot fallback                    │
│  Holiday calendar: one service that answers "which holidays fall in this date range?"          │
│  Management API endpoints for the editor (regions, a region's holidays, rule preview)          │
│  Covers / MatchingHoliday / HolidaysConverter / Delivery API read the calendar                 │
└────────────────────────────────────────────────────────────────────────────────────────────────┘
```

**The engine lives in the registry repository (call).** A rule-language change and the data that
uses it then land and are tested together. The registry's CI can refuse any rule file the engine
can't read. OpenOrClosed references the engine as a normal NuGet dependency with a version range,
so a site can update the engine without updating OpenOrClosed.

**Names.** The maintainer created the registry repository:
[`YourITGroup/HolidayRules`](https://github.com/YourITGroup/HolidayRules) (public, empty).
Published files are served from GitHub Pages at `https://youritgroup.github.io/HolidayRules/`.

**Packages and licences (call).** The repository publishes two NuGet packages:

- **`HolidayRules`:** the engine, under MIT.
- **`HolidayRules.Data`:** the rule files, under CC BY-SA 4.0, with the date-holidays attribution.

OpenOrClosed depends on both and stays purely MIT. Its bundled offline copy of the rules comes from
`HolidayRules.Data`, so that copy can also update without an OpenOrClosed release. Both package IDs
were free on nuget.org on 14 December 2026.

## Part 1 — the rule engine (NuGet)

### Rule language

**The rule language is date-holidays' specification (call)**, so its 200-plus countries can be imported
rather than rewritten. It has two extensions for editors' own holidays, which date-holidays has no
syntax for:

- **Every N weeks:** `every 2 weeks since 2027-01-07`. This matches date-holidays' own
  `every N years since YYYY`.
- **Every month:** `last sunday in every month`, `1st monday in every month`.

The engine accepts the whole specification except the parts listed under *Non-goals*. A rule the
engine doesn't understand is an error for that one holiday, not for the whole file.

**Calendar calculations are ported from date-holidays' own code, in stages (maintainer's
decision).** That's date-holidays itself plus the libraries it uses for each calendar. .NET's
built-in calendars are not used, because they can differ from date-holidays by a day. Porting the
same calculations makes the conformance tests strict by construction. Before porting each library,
the builder checks its licence and records it in the repository's `NOTICE`.

| Engine release | Calendars and rule kinds |
|---|---|
| First (1.0) | Gregorian dates, nth weekdays and weekday shifts, substitute days, year conditions, Easter and Orthodox Easter, Julian, Chinese, Korean and Vietnamese lunisolar dates and solar terms, Hijri, Hebrew, Persian, and the two editor extensions |
| Later (1.x) | Bengali Revised, Tibetan, equinoxes and solstices |

Until a later release adds a calendar, a holiday whose rule needs it is skipped, as an unsupported
rule. The conformance suite lists those holidays as "unsupported in this engine version", not as
failures. A rule file never has to wait for the engine: it can use a calendar the engine doesn't
support yet.

### Rule file format

There is one JSON file per country. It has the same structure as a country in date-holidays'
`holidays.json`, made self-contained by the import **(call)**: shared names (`_name`) are written
out in full, and a country that borrows another's days (`_days`, such as `AS` from `US`) gets a
copy of them. It has:

- the country's names;
- `days`: a map from rule string to holiday;
- `states`: a map of states, each with its own `days`;
- `regions`: a map of regions. Regions can sit inside a state (Augsburg inside Bavaria) or directly
  under a country.

**All three levels are supported (call):** country, state and region. Dropping the third level
would lose holidays that exist only there. A region is identified by its codes joined with `/`:
`AU`, `AU/VIC`, `DE/BY/A`. A slash is used because date-holidays' codes are not all ISO and may
contain hyphens.

**Holiday names stay in every language the data has (call)**, as date-holidays stores them: a map
from language to name, with the country's own language marked. The engine is given a list of
languages to try in order, and returns the first name it finds. If none matches, it returns the
country's own name.

**Holidays that start at a time of day (call):**
- **Part-day holidays:** some rules start at a time (`12-24 14:00`) or last some hours. The engine
  reports the calendar date plus the optional start and end times.
- **Hebrew and Islamic holidays:** these begin the evening before. The engine reports them on their
  main day, not the eve.
- **In OpenOrClosed v1, a part-day holiday counts as a whole day.** The editor can give it custom
  hours to model "open until 14:00". Mapping start times onto hours automatically is left for later.
- **Comparing with date-holidays:** its output is cut down to the same calendar dates before the
  two engines' results are compared.

**Each holiday also needs a stable `id`**, for example `"christmas"` or `"good-friday"`. This is
added during the conversion **(call)**. date-holidays keys holidays by their rule string, and a
rule string changes when a rule is corrected. An editor's "switch Boxing Day off" has to survive
that change.

Each file also carries:
- `"schemaVersion"`: the oldest engine version that can read it.
- `"version"`: the registry release that produced it.

### API

The engine is plain .NET with no Umbraco dependency. A builder working from this design needs
these operations:

- Load a rule file, or many, from JSON. The result is a catalogue of countries and regions.
- **List regions:** code, name in a requested language if the file has it, and whether it has
  sub-regions.
- **Holidays for a region between two dates.** Each result has:
  - `id` and `name`;
  - `start` and `end`. A holiday can span days; date-holidays rules can carry a length.
  - `type`. date-holidays distinguishes `public`, `bank`, `school`, `optional` and `observance`.
  - whether it is a substitute day.

  A region includes its country's holidays unless it disables them, as date-holidays defines.
- **Evaluate one rule string between two dates.** This serves editors' own rule holidays and the
  dialog's preview.

Dates are calendar dates (`DateOnly`). Time zones stay OpenOrClosed's concern.

### Correctness

- **Conformance tests:** the registry's CI runs date-holidays' own JavaScript engine over the
  imported rules, for every country and region, for the years 2000 to 2050. It saves the results
  as golden files, and the C# engine must produce the same dates. A difference fails the build,
  unless it's listed as a known, documented exception (for example, a correction we made to the
  data).
- **Calendar limits:** a ported calendar may have a range limit, such as a table that ends in a
  given year. Outside that range it returns no date for the holiday. It must not throw.
- **Moon-sighting holidays:** a calculated Islamic holiday can be a day out in practice. The
  registry corrects a particular year with a dated entry plus `disable`, as date-holidays does.
- **Substitute days get their own id (call):** a rule such as
  `12-26 and if saturday then next monday` gives Boxing Day and, some years, a substitute Monday.
  The substitute occurrence's id is the holiday's id plus `-substitute` (`boxing-day-substitute`),
  so an editor can switch the substitute off on its own, as the UI design shows.

## Part 2 — the registry repository

- **Content:**
  - `rules/*.json`, imported from date-holidays with attribution;
  - a `NOTICE`/`README` stating CC BY-SA 4.0 for the data;
  - a contribution guide;
  - a JSON Schema for rule files.
- **CI on every pull request:**
  - validate each file against the schema;
  - load each file with the engine;
  - run the conformance tests.
- **CI on merge to the default branch:**
  - publish to GitHub Pages:
    - `index.json`: registry version, `schemaVersion`, and each country with its regions and
      names;
    - the rule files;
    - one **dates** file per country and per region, at `dates/AU.json`, `dates/AU/VIC.json`,
      `dates/DE/BY/A.json` **(call: folders, because codes can contain hyphens)**, with resolved
      holidays (`id`, `name`,
      `start`, `end`, `type`, substitute flag) for a **window from 1 January last year to
      31 December five years ahead (call)**;
  - tag a release.
- **Releases:**
  - Engine releases are tagged separately (for example `engine-v1.2.0`) and push `HolidayRules`
    to NuGet.
  - Registry releases push `HolidayRules.Data`.
- **Publishing (maintainer's decision):** both packages use **NuGet trusted publishing**. The
  GitHub Actions workflow signs in to nuget.org with its own OIDC identity, so the repository holds
  no API key. Before the first publish, someone sets up a trusted publishing policy on nuget.org
  for `YourITGroup/HolidayRules` and the release workflow file.
- **Keeping date-holidays changes:** pulling in later date-holidays changes is a documented manual
  step: a script that converts their YAML and reports changed ids. It doesn't run automatically.

## Part 3 — OpenOrClosed

### Settings

Under `appsettings.json` → `OpenOrClosed:Holidays` **(call: site-wide, not per data type)**:

| Key | Default | Meaning |
|---|---|---|
| `Source` | `Rules` | `Rules`: work dates out locally with the engine from the rule files. `Dates`: use the registry's published dates files. |
| `RegistryUrl` | `https://youritgroup.github.io/HolidayRules/` | Where to fetch from. A site can point at its own fork. |
| `RefreshInterval` | `1.00:00:00` | How often the background job checks for a newer `index.json`. |
| `Offline` | `false` | Never fetch. Use the bundled snapshot only. |

### Getting the files

- **Bundled snapshot:** the rule files in whichever `HolidayRules.Data` version the site has
  installed. OpenOrClosed embeds none itself. **No dates files are bundled (call)**, because they
  would expire. With
  `Source: Dates`, the package works out dates from the bundled rules until its first successful
  fetch.
- **Background refresh:** a hosted background job fetches `index.json`. If the registry version has
  changed, it fetches the files for **regions that some Holidays value uses** (call), counting both
  a value's `region` and the regions its `regionHoliday` holidays point at, and writes
  them to `umbraco/Data/OpenOrClosed/Holidays/`. Writes are atomic: write to a temporary file, then
  rename. It ignores any file whose `schemaVersion` is newer than the installed engine supports,
  logs one warning per registry version, and keeps the previous copy.
- **Which copy is used:** the cached copy if there is one, otherwise the bundled snapshot. With
  `Source: Dates`:
  - a date outside the dates file's window falls back to working it out from the rules;
  - a region with no dates file falls back the same way.
- **Load balancing:** each server instance keeps its own cache. That's acceptable because the files
  are identical everywhere.

### The stored value

`HolidaySchedule` gains two optional fields, so existing values load unchanged:

```json
{
  "region": "AU/VIC",
  "regionHolidays": [
    { "id": "boxing-day", "enabled": false },
    { "id": "christmas", "enabled": true, "daysBefore": 1, "daysAfter": 2,
      "hoursMode": "closed", "hours": [] }
  ],
  "holidays": [ ... ],
  "defaultHours": [ ... ]
}
```

- **`region`:** a region path as described under *Rule file format*: `AU`, `AU/VIC` or `DE/BY/A`.
  Leaving it out means no region holidays. (The JSON example above writes it as `"AU/VIC"`.)
- **`regionHolidays`:** overrides only. A region holiday not listed here is **enabled**. It has
  `hoursMode: "default"` and no widening.
  - **What `default` means:** the schedule's existing **Default holiday hours** track. When that
    track is empty, the business is closed, which is today's behaviour. So, out of the box,
    choosing a region closes the business on its public holidays. That's what most businesses do.
  - **Switching a holiday off** (`enabled: false`) means the ordinary weekly hours apply that day.
    That covers "we open as normal". No fourth hours mode is needed **(call)**.
  - **Renaming:** an override can carry a `name`, to rename a region holiday on this value.
  - **Default holiday types:** `public` holidays are on by default. Other types (`bank`,
    `optional`, `observance`, `school`) are **off unless an override enables them (call)**.
  - **Removed holidays:** an override whose `id` the region no longer has is kept and ignored, so
    the editor's choice isn't lost if the registry restores the holiday.

`Holiday`, the editor's own holidays, gains optional fields:

- **`rule`:** an engine rule string. When it's present, `start`, `end` and `repeatYearly` are
  ignored. The dialog writes rule strings from its controls; editors never type them.
- **`regionHoliday`:** a reference to one holiday in a region's list, for example
  `{ "region": "CN", "id": "chinese-new-year" }`. When it's present, `start`, `end`,
  `repeatYearly` and `rule` are ignored, and the dates come from the registry like any region
  holiday's. **It is stored as a reference, not copied into a rule string (call)**, so registry
  corrections (a fixed rule, a moon-sighting date for an Islamic holiday) reach the page.
  - **Name:** the holiday's own `name`, as today. The dialog fills it in with the registry's name in
    the editor's language, and the editor can change it.
  - **Holiday types:** any type can be picked. The "public holidays on by default" filter applies
    only to the value's own region.
  - **Missing id:** if the region no longer has the id, the holiday produces no dates and is kept.
    The editor shows it with a warning that it's no longer in that list.
  - It counts as one of the editor's **own** holidays for precedence and in `source`.
- **`daysBefore`** and **`daysAfter`:** non-negative integers, default 0. They widen every
  occurrence, for fixed holidays, rule holidays and `regionHoliday` holidays alike.

**Holidays on the same date:** an editor's own holiday beats a region holiday. Among the editor's
own holidays, the existing rule applies (earliest occurrence start, then list order). Among region
holidays, the same rule applies in the order the region lists them.

**Expiry:** rule holidays and region holidays never expire. **Remove expired holidays** still
applies only to fixed, non-repeating holidays.

### Working out dates on the server

Add a single **holiday calendar** service. It takes a `HolidaySchedule` and a date range, and
returns the resolved holidays, each with:
- `start` and `end`, already widened;
- `name`;
- hours mode and hours;
- `source`: `own` or `region`;
- the region holiday `id`, when there is one.

It uses the engine or the dates files according to `Source`, and it caches by region and year.

- **`Covers`/`MatchingHoliday`** use the calendar. The existing fixed and yearly logic moves into
  it, so there is still exactly one place that decides.
- **Calling it from extension methods:** `OpeningHoursExtensions` methods are static extension
  methods on the model. To reach the calendar, the converter resolves the region and rule holidays
  into the projected `HolidaySchedule` for a range around today (call). The extension methods keep
  working on a plain model with no service lookup.
  - **Range:** from 1 January last year to 31 December next year. `OpeningHoursOn` for a date
    outside that range sees only fixed holidays.
  - **Fallback:** a builder may choose a static accessor if this proves awkward.

**Public API changes are additive only (call).** These ship as 17.x and 19.x minor releases, and
consumers' code and headless front ends must keep working.

- **Where resolved occurrences live:** in an `internal`, non-serialised field on `HolidaySchedule`
  that `MatchingHoliday` reads. They are never expanded into `holidays`.
- **What consumers see:** the public `upcoming` list (below).
- **`OpeningHoursForDate.Holiday` when a region or rule holiday matches:** a new `Holiday`
  instance for that occurrence. `Start` and `End` are the widened occurrence dates; `RepeatYearly`
  is false. It has the resolved name, hours mode and hours.
- **New optional properties on `OpeningHoursForDate`:**
  - `HolidaySource` (`Own` or `Region`, null when no holiday matched);
  - `RegionHolidayId`.
- **Existing members:** none are removed or retyped.

**Holiday names in Razor and the Delivery API (call):**
- **Language order:** the request's content culture, then the backoffice default language, then
  the country's own language.
- **Overrides:** an override's `name` beats all of these.
- **In the backoffice:** the endpoints take the current backoffice user's language first.
- **Dates files:** they carry the full name map, so `Source: Dates` can choose a language the same
  way.

### Delivery API and Razor

The converted `HolidaySchedule` keeps everything it has today. It adds:

- `region`, as stored;
- **`upcoming`:** the resolved holidays (own and region, enabled ones only, widened) whose `end` is
  on or after today in the location's zone, up to 365 days ahead **(call)**. Each has `name`,
  `start`, `end`, `hoursMode`, `hours`, `source` and `id`.

  A headless front end can show "Closed Good Friday, 2 April" without a rule engine.

`regionHolidays` and the editor's own `rule` fields pass through unchanged.

### Management API endpoints (new)

Under the backoffice's Management API, authorised for backoffice users:

- `GET …/open-or-closed/holidays/regions`: the region tree from the current index.
- `GET …/open-or-closed/holidays/regions/{code}?from=&to=`: a region's holidays in that range, with
  `id`, `name`, dates and `type`.
- `POST …/open-or-closed/holidays/preview`: takes either a rule string or a `regionHoliday`
  reference, plus `daysBefore`, `daysAfter` and a year count. Returns the next occurrences.

The dialog's holiday list for another region comes from the same
`GET …/holidays/regions/{code}` endpoint.

The backoffice client is generated or written the same way as other Umbraco packages' clients
**(builder's call)**.

### Editor UI

The Holidays editor gains a **Public holidays** section above the existing list:

```
Public holidays
  Region   [ Australia            ▾ ] [ Victoria          ▾ ] [ (region, if any) ▾ ]
  ┌────────────────────────────┬─────────────────────┬───────────┬──────────────┐
  │ Holiday                    │ Next                │ Observe   │ Hours        │
  ├────────────────────────────┼─────────────────────┼───────────┼──────────────┤
  │ Christmas Day              │ Fri 25 Dec 2026     │ [✓]       │ Closed  ✎    │
  │ Boxing Day                 │ Sat 26 Dec 2026     │ [ ]       │ Normal hours │
  │ Boxing Day (substitute)    │ Mon 28 Dec 2026     │ [ ]       │ Normal hours │
  │ New Year's Day             │ Fri 1 Jan 2027      │ [✓]       │ Default holiday hours ✎ │
  └────────────────────────────┴─────────────────────┴───────────┴──────────────┘
  [ Show other observances ]
```

- **Editing a row** (✎) opens the existing holiday dialog in region mode. The name and dates are
  read-only. Days before/after and the hours mode are editable.
- **The holiday dialog** gains a **Dates** choice between *Fixed dates* (today's controls),
  *A rule* and *A public holiday*. *A rule* has a rule kind choice:
  - *Same date each year*;
  - *Days around Easter*;
  - *Weekday of a month* (nth or last; one month or every month);
  - *Every N weeks*.

  Each kind shows its own controls. *A public holiday* has Country, State or region, and Holiday
  pickers, and offers every country. Both *A rule* and *A public holiday* get *Extra days before*
  and *Extra days after*, plus a preview of the next three occurrences from the preview endpoint.
- **The holiday list's "Repeats" column** shows rule holidays in words, for example "Last Sunday of
  every month", and a `regionHoliday` as "From China's public holidays".
- **No connection:** if the endpoints fail, the section shows the stored region and overrides
  read-only, with an error. The editor's own fixed holidays still work.
- **New text:** all new strings go into the localisation files, matching the existing
  `openOrClosed_*` keys.

### Data type setting

There is one new data type setting: **Default region** (optional). It sets the region of a new
value, so a single-country site doesn't make every editor choose. Editors can change it per value.
It uses the same Country and State pickers as the editor, not a text box **(call)**: picking can't
produce a code the registry doesn't have.

The existing **Time zone** setting keeps its picker (`OpenOrClosed.PropertyEditorUi.TimeZone`).

## Testing

- **Engine:**
  - unit tests per rule kind;
  - the conformance suite against date-holidays;
  - the two new extensions (`every N weeks since`, `in every month`), including the date the rule
    starts from, months without a fifth weekday, and leap years.
- **OpenOrClosed server:**
  - the calendar with both sources;
  - falling back from dates to rules;
  - a cache file with a newer `schemaVersion`;
  - override precedence, widening, expiry, and an override for a removed id;
  - a `regionHoliday` from a region other than the value's, including one whose id was removed,
    and the background refresh fetching that region;
  - `IsOpenAt` across a substitute day;
  - all of it in a non-UTC zone, the same as the #93 tests.
- **Client:**
  - component tests for the Public holidays section with a mocked endpoint;
  - the dialog's rule controls producing the right rule strings, and reading them back;
  - the dialog's *A public holiday* choice storing a `regionHoliday` reference, and reading it back;
  - the error state when there's no connection.
- **Manual:** a backoffice click-through on the 17 and 19 test sites. Pick AU-VIC, switch Boxing
  Day off, add "Easter long weekend" (Easter −2 for 4 days), add Chinese New Year from China's
  list, and check the Delivery API's `upcoming`.

## Delivery order

1. **Engine and registry repository:** rule files imported, CI, conformance, Pages publishing, and
   `HolidayRules` and `HolidayRules.Data` published to NuGet as prereleases.
2. **OpenOrClosed server:** settings, fetch and cache, the calendar, the stored-value fields,
   `Covers`, converter and Delivery API, and the endpoints.
3. **OpenOrClosed editor:** the Public holidays section, dialog rule mode, localisation, and docs.

Each step gets its own implementation plan. Steps 2 and 3 release together as one OpenOrClosed
version.

## Open questions

None.

## Decisions

Decided by the maintainer:
- Rules go in the Holidays editor.
- Editors pick a region, from any country.
- JSON rule files go in a separate open-source repository.
- Approach B: rules, with a C# engine as its own NuGet package.
- Sites choose between registry dates and local rules.
- Editors can add days before and after a holiday.
- Editors can add a holiday from any country's list, not only their own region's.
- The registry repository is `YourITGroup/HolidayRules`.
- Calendar code is ported from date-holidays in stages: Bengali, Tibetan, equinoxes and solstices
  come after 1.0.
- Packages are published with NuGet trusted publishing, so no API key is stored.

Calls made by the author, open to change:
- The engine lives in the registry repository.
- The rule language is date-holidays' specification, plus `every N weeks since` and
  `in every month`.
- Stable holiday `id`s are added during the import.
- A holiday from another region's list is stored as a reference, not copied into a rule string.
- Default region uses Country and State pickers.
- The dates files cover 1 January last year to five years ahead.
- Rule files are made self-contained at import: shared names and borrowed days are copied in.
- Dates files sit in folders by region path.
- A substitute day's id is its holiday's id plus `-substitute`.
- Settings are site-wide in `appsettings.json`, defaulting to `Rules`.
- Two packages from HolidayRules: the `HolidayRules` engine (MIT) and `HolidayRules.Data` rules
  (CC BY-SA 4.0). OpenOrClosed stays MIT, and its offline copy of the rules comes from the data
  package. Dates files are not bundled.
- Only regions that are in use are fetched.
- `public` holidays are on by default; other types are off.
- Overrides for removed ids are kept.
- All three region levels are supported, with region paths such as `DE/BY/A`.
- Holiday names keep every language in the data. Razor and the Delivery API use the content
  culture, then the default language, then the country's own language. An override can rename a
  holiday.
- Part-day holidays count as whole days in v1. Eve-starting holidays are reported on their main
  day.
- `default` mode for region holidays means Default holiday hours; switching a holiday off means
  normal hours. There's no fourth mode.
- Public API changes are additive only. Resolved occurrences live in an internal field.
  `OpeningHoursForDate` gains `HolidaySource` and `RegionHolidayId`.
- An editor's own holiday beats a region holiday.
- The converter resolves holidays into the projected model, from 1 January last year to
  31 December next year.
- Delivery API `upcoming` covers 365 days.
- A **Default region** data type setting.
