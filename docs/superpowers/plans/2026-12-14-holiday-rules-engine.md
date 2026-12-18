# HolidayRules engine and registry Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the `YourITGroup/HolidayRules` repository: a C# port of date-holidays' rule engine
(NuGet `HolidayRules`), the country rule files imported from date-holidays (NuGet
`HolidayRules.Data`), a conformance suite against date-holidays, and CI that publishes `index.json`,
rule files and dates files to GitHub Pages.

**Architecture:** One repository, cloned to `/Users/gandalf/Source/GitHub/HolidayRules` (sibling of
OpenOrClosed). The engine parses date-holidays rule strings into the same shape date-holidays'
`Parser.js` produces, evaluates them per year with ported calendars, and resolves a region's
holidays through country → state → region inheritance. Node scripts under `tools/` exist only to
import data and to produce reference output from the pinned JavaScript packages. The C# engine is
the only engine any site runs.

**Tech Stack:** .NET 10 (`net10.0`), C#, System.Text.Json, xUnit; Node 24 for `tools/` only;
GitHub Actions, GitHub Pages, NuGet trusted publishing (`NuGet/login@v1`).

**Spec:** `docs/superpowers/specs/2026-12-14-holiday-rules-design.md` in OpenOrClosed (Part 1,
Part 2, Testing, Delivery order step 1).

## Global Constraints

- Work in `/Users/gandalf/Source/GitHub/HolidayRules`, cloned from
  `https://github.com/YourITGroup/HolidayRules.git` (public, empty). Default branch `main`. Commit
  locally; **never push, tag or publish**. Pushing, the Pages setting and the nuget.org policy are
  the maintainer's.
- Reference versions, pinned exactly in `tools/package.json`: `date-holidays` 4.0.1,
  `date-holidays-parser` 4.0.1, `date-chinese` 2.2.2, `astronomia` 4.3.1, `jalaali-js` 2.0.1,
  `date-easter` 1.1.0, `caldate` 3.0.0, `ajv` (latest 8.x).
- Engine: `net10.0`, no package references outside the BCL, no Umbraco, no network or file access
  (callers pass streams or strings). JSON via `System.Text.Json` only.
- Dates are `DateOnly`. Time zones are not the engine's concern.
- Licences: engine code MIT (© YourITGroup, with date-holidays' ISC notice in `NOTICE` for ported
  code); rule data CC BY-SA 4.0 with date-holidays' attribution list. Before porting each JS
  library, record its name, version and licence in `NOTICE` (all are ISC or MIT; see Task 1).
- Region paths: codes joined with `/`: `AU`, `AU/VIC`, `DE/BY/A`. Lookup is case-insensitive;
  output is upper-case as in the data.
- Holiday `id`: stable, lower-case ASCII slug (`christmas-day`, `good-friday`). A substitute
  occurrence's id is the holiday id plus `-substitute`.
- Holiday types: `public` (default), `bank`, `school`, `optional`, `observance`.
- Supported in 1.0: Gregorian, nth weekdays, weekday shifts, substitutes, year conditions,
  `since`/`prior to`, durations, times, Easter, Orthodox Easter, Julian, Chinese/Korean/Vietnamese
  (dates and solar terms), Hijri, Hebrew, Jalaali, plus `every N weeks since YYYY-MM-DD` and
  `<nth> <weekday> in every month`. **Unsupported in 1.0:** `bengali-revised`, `tibetan`,
  equinox/solstice (`march equinox` etc.). An unsupported or unparsable rule skips that one
  holiday and is reported; it never fails the file.
- Hijri table covers 1969–2077, Hebrew 1968–2100. Outside the table: no occurrence, no exception.
- Hebrew and Islamic holidays are reported on their **main day**, not the eve. Part-day holidays are
  reported on their calendar date with optional start/end `TimeOnly`.
- `schemaVersion` is an integer; this engine reads schema `1`. Rule files in the repository carry no
  `version`; the publisher and the data package stamp it.
- Registry version: `YYYY.M.D.RUN` (UTC date of the publish run, GitHub `run_number`), with
  `-preview` appended while the repository variable `DATA_PRERELEASE` is `true`.
- Engine package version: `1.0.0-preview.1` until the maintainer says otherwise.
- Dates files window: 1 January last year to 31 December five years ahead, relative to the publish
  date. Conformance years: 2000–2050.
- Pages base URL: `https://youritgroup.github.io/HolidayRules/`.

## Review Focus

1. **A holiday that overlaps the query window but starts before it** (Chinese New Year spanning
   days, a `P4D` holiday starting 30 Dec): `Holidays(region, from, to)` must return occurrences
   that overlap `[from, to]`, including ones that began in the previous year. Pinned in Task 7.
2. **Years outside a table calendar's range** (Hijri 2078, Hebrew 1967): no occurrence and no
   exception, in both rule evaluation and region resolution. Pinned in Task 4.
3. **One bad rule in a good file** (a typo, or `tibetan …`): the file loads, every other holiday
   resolves, and `Problems` names the file, region path, rule and reason. Pinned in Task 7.
4. **Language variants** (`de-CH` asked, file has `de-ch` and `de`): case-insensitive match, then
   the base language, then the country's own language, then any name. Pinned in Task 7.
5. **Months with no such weekday** (`5th friday in every month`, `02-29` in a non-leap year): the
   month or year is skipped silently. Pinned in Task 6 (and by conformance for `02-29`).

---

## File structure

```
HolidayRules/
  HolidayRules.sln
  Directory.Build.props            versions, net10.0, nullable, warnings as errors, packaging metadata
  LICENSE                          MIT (engine and tools)
  LICENSE-DATA.md                  CC BY-SA 4.0 notice + date-holidays attribution list
  NOTICE                           ported code and its licences
  README.md, CONTRIBUTING.md
  rules/<CC>.json                  imported rule files
  schema/rule-file.schema.json     JSON Schema for rules/*.json
  conformance/exceptions.json      documented, accepted differences
  src/HolidayRules/
    HolidayCatalog.cs              public entry point (load, regions, holidays, problems)
    RuleEvaluator.cs               public: evaluate one rule string
    Model/*.cs                     public records and enums (below)
    Parsing/RuleParser.cs, Parsing/Nodes.cs       port of Parser.js
    Evaluation/*.cs                port of Rule.js, CalEvent.js, PostRule.js, DateFn.js
    Calendars/*.cs                 one file per calendar; Calendars/Data/*.json embedded tables
    Files/RuleFile.cs, Files/RuleFileReader.cs    JSON model of a rule file
  src/HolidayRules.Data/           packs rules/*.json; exposes RuleFiles.Open()
  tools/package.json               pinned reference packages (Node)
  tools/reference/dh.mjs           reference output from date-holidays (fixtures)
  tools/import/import.mjs          date-holidays holidays.json → rules/*.json
  tools/validate.mjs               schema validation of rules/*.json
  tools/conformance/generate.mjs   golden files for conformance
  tools/HolidayRules.Publish/      console: rules → site/ (index.json, rules, dates)
  tests/HolidayRules.Tests/        xUnit; Fixtures/*.json generated by tools/reference
  .github/workflows/ci.yml, publish.yml, release-engine.yml
```

Public API (namespace `HolidayRules`), fixed here so every task uses the same names:

```csharp
public sealed class HolidayCatalog
{
    public static HolidayCatalog Load(IEnumerable<Stream> ruleFiles);
    public static HolidayCatalog LoadJson(IEnumerable<string> ruleFilesJson);
    public IReadOnlyList<CatalogProblem> Problems { get; }
    public IReadOnlyList<RegionInfo> Regions(string? parentPath, IReadOnlyList<string> languages);
    public bool HasRegion(string path);
    public IReadOnlyList<HolidayOccurrence> Holidays(string regionPath, DateOnly from, DateOnly to,
        IReadOnlyList<string> languages);
}
public static class RuleEvaluator
{
    public static RuleResult Evaluate(string rule, DateOnly from, DateOnly to);
}
public static class EngineInfo { public const int SupportedSchemaVersion = 1; }

public sealed record RegionInfo(string Path, string Code, string Name, bool HasChildren);
public sealed record HolidayOccurrence(string Id, string Name, IReadOnlyDictionary<string, string> Names,
    DateOnly Start, DateOnly End, HolidayType Type, bool Substitute, TimeOnly? StartTime, TimeOnly? EndTime);
public enum HolidayType { Public, Bank, School, Optional, Observance }
public sealed record RuleResult(RuleStatus Status, string? Reason, IReadOnlyList<DateRange> Occurrences);
public enum RuleStatus { Ok, Unsupported, Invalid }
public readonly record struct DateRange(DateOnly Start, DateOnly End);
public sealed record CatalogProblem(string File, string? RegionPath, string? Rule, CatalogProblemKind Kind, string Reason);
public enum CatalogProblemKind { NewerSchema, InvalidFile, InvalidRule, UnsupportedRule }
```

`Holidays` throws `ArgumentException` for a region path the catalog doesn't have. `End` is
inclusive.

---

### Task 1: Repository scaffold and reference tooling

**Files:**
- Create: everything at the top level of the tree above except `rules/`, `schema/`, `conformance/`;
  `src/HolidayRules/HolidayRules.csproj`, `src/HolidayRules/EngineInfo.cs`,
  `tests/HolidayRules.Tests/HolidayRules.Tests.csproj`, `tests/HolidayRules.Tests/EngineInfoTests.cs`,
  `tools/package.json`, `tools/package-lock.json`, `tools/reference/dh.mjs`
- Test: `tests/HolidayRules.Tests/EngineInfoTests.cs`

**Interfaces:**
- Produces: the solution, `EngineInfo.SupportedSchemaVersion = 1`, and these `dh.mjs` commands,
  which later tasks call to generate fixtures into `tests/HolidayRules.Tests/Fixtures/`:
  - `node tools/reference/dh.mjs parse <out.json>`: every distinct rule key in date-holidays' data
    (the `#n` suffix stripped), as `[{ "rule": string, "ast": <Parser.js output> | null }]`.
  - `node tools/reference/dh.mjs rules <out.json> --from <year> --to <year>`: for each distinct rule
    that doesn't contain `if is holiday`/`bridge`, the occurrences found by a one-holiday country
    built from that rule, as `[{ "rule", "occurrences": [{ "start": "YYYY-MM-DD", "end": "YYYY-MM-DD" }] }]`,
    normalised as below.
  - **Normalisation, used by every reference tool:** `start` is the date part of date-holidays'
    `date` field, except for rules on the `islamic`/Hijri or Hebrew calendars that start at a time of
    day (an eve), where it is the next day. `end` is the date part of `end` minus one millisecond,
    in the holiday's zone, with the same eve rule.

- [ ] **Step 1: Clone and scaffold.** `git clone https://github.com/YourITGroup/HolidayRules.git`
  into `/Users/gandalf/Source/GitHub/HolidayRules`; `git switch -c main` if the clone has no branch.
  Create the solution, the two projects, `Directory.Build.props` (`net10.0`, `Nullable` enable,
  `TreatWarningsAsErrors` true, `VersionPrefix` 1.0.0, `VersionSuffix` preview.1, `Authors`
  YourITGroup, repository URL), `.gitignore` (dotnet + `node_modules/` + `site/` + `artifacts/`),
  `LICENSE` (MIT), `NOTICE` listing date-holidays-parser 4.0.1 (ISC), caldate 3.0.0 (ISC),
  date-easter 1.1.0 (MIT), date-chinese 2.2.2 (MIT), astronomia 4.3.1 (MIT), jalaali-js 2.0.1 (MIT)
  with their copyright lines from each package's `LICENSE`, and `tools/package.json` with the exact
  versions in Global Constraints. Run `npm ci` (after `npm install` writes the lock file) in `tools/`.

- [ ] **Step 2: Write the failing test**

```csharp
public class EngineInfoTests
{
    [Fact]
    public void Reads_schema_one() => Assert.Equal(1, EngineInfo.SupportedSchemaVersion);
}
```

- [ ] **Step 3: Run it.** `dotnet test` → FAIL (`EngineInfo` doesn't exist).
- [ ] **Step 4: Add `EngineInfo`.** `dotnet test` → PASS.
- [ ] **Step 5: Write `tools/reference/dh.mjs`** with the two commands above, reading
  `date-holidays/data/holidays.json` and using `date-holidays-parser`'s `Parser` and `Holidays`.
  Check the normalisation by hand: `node tools/reference/dh.mjs rules /tmp/r.json --from 2025 --to 2025`
  must give `10 Tishrei` → `2025-10-02`/`2025-10-02` and `chinese 01-0-01` → `2025-01-29`. If
  date-holidays disagrees, stop and report: the normalisation is wrong, not the calendar.
- [ ] **Step 6: Commit** `chore: scaffold the HolidayRules solution and reference tools`.

### Task 2: Rule parser (port of Parser.js)

**Files:**
- Create: `src/HolidayRules/Parsing/Nodes.cs`, `src/HolidayRules/Parsing/RuleParser.cs`,
  `tests/HolidayRules.Tests/Parsing/RuleParserTests.cs`,
  `tests/HolidayRules.Tests/Fixtures/parse.json` (generated)
- Test: `tests/HolidayRules.Tests/Parsing/RuleParserTests.cs`

**Interfaces:**
- Consumes: `dh.mjs parse`.
- Produces: `internal static class RuleParser { public static ParseResult Parse(string rule); }`,
  `internal sealed record ParseResult(IReadOnlyList<RuleNode>? Nodes, string? Error)`. `RuleNode` is
  an abstract record with one subtype per `rule` value Parser.js emits (`date`, `weekday`,
  `dateDir`, `dateIfThen`, `year`, `time`, `duration`, `sameDay`, `modifier`, `ifHoliday`, `bridge`,
  `activeFrom`, `activeTo`, and each calendar plugin's node), with the same field names in PascalCase.
  `RuleNodeJson.ToJson(IReadOnlyList<RuleNode>)` writes them back in Parser.js' JSON shape, field
  for field, so the two can be compared.

- [ ] **Step 1: Generate the fixture.** `node tools/reference/dh.mjs parse tests/HolidayRules.Tests/Fixtures/parse.json`.
  Expect a few thousand entries.
- [ ] **Step 2: Write the failing tests**

```csharp
public static TheoryData<string, string?> Cases() => Fixture.Load("parse.json"); // rule, ast JSON or null

[Theory, MemberData(nameof(Cases))]
public void Parses_like_date_holidays(string rule, string? expectedAst)
{
    var result = RuleParser.Parse(rule);
    if (expectedAst is null) Assert.NotNull(result.Error);
    else JsonAssert.Equal(expectedAst, RuleNodeJson.ToJson(result.Nodes!));
}

[Theory]
[InlineData("every 2 weeks since 2027-01-07")]
[InlineData("last sunday in every month")]
public void Parses_the_editor_extensions(string rule) => Assert.Null(RuleParser.Parse(rule).Error);

[Fact]
public void Reports_rubbish_without_throwing() => Assert.NotNull(RuleParser.Parse("whenever we feel like it").Error);
```

  `JsonAssert.Equal` compares parsed JSON trees, ignoring property order. The extension cases only
  need to parse here; their node shapes are defined in Task 6. Leave those two `InlineData` rows
  failing until Task 6, with `Skip = "Task 6"`.
- [ ] **Step 3: Run.** `dotnet test --filter RuleParserTests` → FAIL.
- [ ] **Step 4: Port `Parser.js` 4.0.1 and the plugins' `parse` functions** to `RuleParser`. Keep the
  grammar regexes verbatim (C# `Regex` with `RegexOptions.CultureInvariant`); keep the tokenising
  and reordering steps in the same order. Calendar plugins whose calendars are unsupported
  (`bengali-revised`, `tibetan`, equinox) still **parse**; they're rejected at evaluation.
- [ ] **Step 5: Run.** → PASS, except the two skipped.
- [ ] **Step 6: Commit** `feat: parse date-holidays rule strings`.

### Task 3: Gregorian evaluation

**Files:**
- Create: `src/HolidayRules/Evaluation/CalDate.cs`, `Evaluation/CalEvent.cs`, `Evaluation/RuleApplier.cs`
  (port of `Rule.js`), `Evaluation/PostRule.cs`, `Evaluation/DateFn.cs`, `RuleEvaluator.cs`,
  `Model/RuleResult.cs`, `Model/DateRange.cs`,
  `tests/HolidayRules.Tests/Evaluation/GregorianTests.cs`, `tests/HolidayRules.Tests/Evaluation/ReferenceRuleTests.cs`,
  `tests/HolidayRules.Tests/Fixtures/rules-2000-2050.json` (generated)
- Test: both test files

**Interfaces:**
- Consumes: `RuleParser.Parse`.
- Produces: `RuleEvaluator.Evaluate(string rule, DateOnly from, DateOnly to) → RuleResult` (public,
  signature in the API block); internally
  `internal interface ICalendar { string[] FnNames { get; } IReadOnlyList<CalendarDate> Calculate(RuleNode node, int year); }`
  and `internal sealed record CalendarDate(int Year, int Month, int Day)`, registered in
  `internal static class CalendarRegistry` that Tasks 4–6 add to. A node whose calendar isn't
  registered gives `RuleStatus.Unsupported` with `Reason` naming the calendar.

- [ ] **Step 1: Generate the fixture.** `node tools/reference/dh.mjs rules tests/HolidayRules.Tests/Fixtures/rules-2000-2050.json --from 2000 --to 2050`.
- [ ] **Step 2: Write the failing tests**

```csharp
[Theory]
[InlineData("12-25", "2026-12-25", "2026-12-25")]
[InlineData("1st monday in October", "2026-10-05", "2026-10-05")]
[InlineData("2nd monday in March", "2027-03-08", "2027-03-08")]
[InlineData("1st tuesday in November", "2026-11-03", "2026-11-03")]
[InlineData("1st friday before October", "2026-09-25", "2026-09-25")]
[InlineData("12-26 and if saturday then next monday if sunday then next tuesday", "2026-12-26", "2026-12-26")]
[InlineData("2026-04-03 P17D", "2026-04-03", "2026-04-19")]
public void Gregorian_rules(string rule, string start, string end) { /* Evaluate over that calendar year; assert first occurrence */ }

[Fact]
public void Boxing_day_2026_has_a_monday_substitute()
    // 26 Dec 2026 is a Saturday: occurrences 2026-12-26 and 2026-12-28.

[Fact]
public void Year_conditions()
    // "1st sunday in October in even years": an occurrence in 2026, none in 2027.
    // "02-20 since 2024 and prior to 2025": 2024 only.

[Fact]
public void Times_are_kept() // "12-24 14:00": Start 2026-12-24, StartTime 14:00.
```

  `ReferenceRuleTests`: a theory over `rules-2000-2050.json` restricted to rules whose calendar is
  Gregorian (no `easter`, `orthodox`, `julian`, `chinese`, `korean`, `vietnamese`, month names of
  other calendars, `bengali-revised`, `tibetan`, `equinox`, `solstice`), asserting the occurrence
  lists are equal. Tasks 4 and 5 widen the filter as they add calendars.
- [ ] **Step 3: Run.** `dotnet test --filter "GregorianTests|ReferenceRuleTests"` → FAIL.
- [ ] **Step 4: Port** `caldate` 3.0.0 (as `CalDate`), `CalEvent.js`, `Rule.js`, `PostRule.js` and
  `DateFn.js` from date-holidays-parser 4.0.1, Gregorian paths first. `RuleEvaluator.Evaluate`
  evaluates every year from `from.Year - 1` to `to.Year` and keeps occurrences overlapping
  `[from, to]`. `RuleResult.Occurrences` carry no names or ids. A substitute occurrence is marked
  internally (`CalEvent.Substitute`) for Task 7.
- [ ] **Step 5: Run.** → PASS.
- [ ] **Step 6: Commit** `feat: evaluate Gregorian rules`.

### Task 4: Easter, Julian, Hijri, Hebrew and Jalaali calendars

**Files:**
- Create: `src/HolidayRules/Calendars/EasterCalendar.cs`, `JulianCalendar.cs`, `HijriCalendar.cs`,
  `HebrewCalendar.cs`, `JalaaliCalendar.cs`, `Calendars/Data/hijri.json`, `Calendars/Data/hebrew.json`
  (embedded resources), `tests/HolidayRules.Tests/Calendars/TableCalendarTests.cs`,
  `tests/HolidayRules.Tests/Calendars/EasterTests.cs`
- Modify: `CalendarRegistry`, the `ReferenceRuleTests` filter, `NOTICE`

**Interfaces:**
- Consumes: `ICalendar`, `CalendarRegistry`.
- Produces: calendars registered under the plugins' `fnNames` (`easter`, `orthodox`, `julian`,
  `islamic`, `hebrew`, `jalaali`, matching each plugin's `fnNames` in 4.0.1).

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData("easter", "2027-03-28")]
[InlineData("easter -2", "2027-03-26")]
[InlineData("orthodox", "2027-05-02")]
[InlineData("julian 12-25", "2027-01-07")]
public void Easter_and_julian(string rule, string date);

[Theory]
[InlineData("1 Tishrei", "2025-09-23")]
[InlineData("10 Tishrei", "2025-10-02")]
[InlineData("1 Farvardin", "2025-03-21")]
public void Table_and_jalaali_calendars(string rule, string date);

[Theory]
[InlineData("1 Shawwal", 2078)]
[InlineData("10 Tishrei", 1967)]
public void Outside_the_table_gives_nothing(string rule, int year)
    // Status Ok, Occurrences empty, no exception.
```

  Confirm every expected date above with `dh.mjs rules` before relying on it; if date-holidays
  disagrees, date-holidays wins and the test takes its value.
- [ ] **Step 2: Run.** → FAIL.
- [ ] **Step 3: Implement.** Port `date-easter` 1.1.0 (Gregorian and Julian computus), the
  `Easter`, `Julian`, `Hijri`, `Hebrew` and `Jalaali` plugins, `mapCalendarDates.js`, and
  `jalaali-js` 2.0.1. Convert the `calendar` objects in `internal/hijri-calendar.js` and
  `internal/hebrew-calendar.js` to JSON once (a throwaway `node -e` is fine; commit the JSON) and
  load them lazily from embedded resources. Report Hijri/Hebrew holidays on the main day: ignore the
  plugin's `offsetMinutes`, which only places the eve.
- [ ] **Step 4: Widen `ReferenceRuleTests`** to these calendars. Run `dotnet test` → PASS.
- [ ] **Step 5: Commit** `feat: Easter, Julian, Hijri, Hebrew and Jalaali calendars`.

### Task 5: Chinese, Korean and Vietnamese calendars

**Files:**
- Create: `src/HolidayRules/Calendars/Chinese/LunisolarCalendar.cs` (port of date-chinese's base
  class and its Chinese, Korean, Vietnamese subclasses), `Calendars/Chinese/Astronomy/*.cs` (only
  the astronomia 4.3.1 modules date-chinese and `vsop87Bearth.js` actually call: `base`,
  `julian`, `moonphase`, `solar`, `solstice`, `planetposition`, `nutation`, `deltat`),
  `Calendars/Data/vsop87Bearth.json`, `tests/HolidayRules.Tests/Calendars/ChineseTests.cs`
- Modify: `CalendarRegistry`, the `ReferenceRuleTests` filter, `NOTICE`

**Interfaces:**
- Consumes: `ICalendar`, `CalendarRegistry`.
- Produces: calendars for `chinese`, `korean`, `vietnamese`, including `solarterm` rules.

- [ ] **Step 1: Write the failing tests**

```csharp
[Theory]
[InlineData("chinese 01-0-01", 2027, "2027-02-06")]
[InlineData("chinese 01-0-01", 2028, "2028-01-26")]
[InlineData("chinese 01-0-01", 2029, "2029-02-13")]
[InlineData("chinese 08-0-15", 2026, "2026-09-25")]
[InlineData("vietnamese 01-0-01", 2027, "2027-02-06")]
public void Lunisolar_dates(string rule, int year, string date);

[Fact]
public void Korean_new_year_follows_seoul_time()
    // "korean 01-0-01" in 2027: assert equal to date-holidays' value from dh.mjs; record it here.

[Fact]
public void Qingming_is_a_solar_term() // "chinese 5-01 solarterm" in 2026 → 2026-04-05
```

  Confirm each value with `dh.mjs rules` first, as in Task 4.
- [ ] **Step 2: Run.** → FAIL.
- [ ] **Step 3: Implement** by porting date-chinese 2.2.2 and the astronomia functions it reaches,
  keeping floating-point operations in the same order (the conformance suite compares to the day,
  and new moons near midnight are where a reordering shows). Load VSOP87 Earth terms from the
  embedded JSON.
- [ ] **Step 4: Widen `ReferenceRuleTests`.** Run `dotnet test` → PASS.
- [ ] **Step 5: Commit** `feat: Chinese, Korean and Vietnamese calendars`.

### Task 6: Editor extensions and unsupported calendars

**Files:**
- Modify: `Parsing/RuleParser.cs`, `Parsing/Nodes.cs`, `Evaluation/RuleApplier.cs`
- Create: `tests/HolidayRules.Tests/Evaluation/ExtensionTests.cs`,
  `tests/HolidayRules.Tests/Evaluation/UnsupportedTests.cs`

**Interfaces:**
- Produces: nodes `EveryWeeksNode(int Weeks, DateOnly Since)` and
  `WeekdayInEveryMonthNode(int Count, DayOfWeek Weekday)` (`Count` −1 for `last`). These are
  extensions to date-holidays' language; `RuleNodeJson` writes them with `rule` values
  `everyWeeks` and `weekdayEveryMonth`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Every_two_weeks_from_a_thursday()
    // "every 2 weeks since 2027-01-07", 2027-01-01..2027-02-28 → 07 Jan, 21 Jan, 04 Feb, 18 Feb.
[Fact] public void Every_n_weeks_has_nothing_before_its_start()
    // same rule, 2026-01-01..2026-12-31 → empty.
[Fact] public void Last_sunday_of_every_month()
    // "last sunday in every month", 2026-12-01..2027-02-28 → 27 Dec, 31 Jan, 28 Feb.
[Fact] public void Fifth_friday_skips_months_without_one()
    // "5th friday in every month", 2027 → only months that have five Fridays (Jan, Apr, Jul, Oct, Dec 2027).
[Fact] public void Every_month_works_with_durations() // "1st monday in every month P2D": each has End = Start + 1.
[Theory]
[InlineData("bengali-revised 1-1", "bengali-revised")]
[InlineData("march equinox", "equinox")]
public void Unsupported_calendars_are_reported(string rule, string reasonContains)
    // Status Unsupported, Reason contains the text, no exception.
```

  Also remove the `Skip` from Task 2's two extension cases.
- [ ] **Step 2: Run.** → FAIL.
- [ ] **Step 3: Implement** the two grammar productions next to `_ruleYear` and `_ruleWeekday`
  (`every N weeks since YYYY-MM-DD`; `in every month` in place of a month name), and their
  evaluation. `every N weeks` occurrences fall on the `since` date's weekday.
- [ ] **Step 4: Run** `dotnet test` → PASS.
- [ ] **Step 5: Commit** `feat: every N weeks and every-month rules; report unsupported calendars`.

### Task 7: Rule files and the catalogue

**Files:**
- Create: `src/HolidayRules/Files/RuleFile.cs`, `Files/RuleFileReader.cs`, `HolidayCatalog.cs`,
  `Model/HolidayOccurrence.cs`, `Model/RegionInfo.cs`, `Model/CatalogProblem.cs`,
  `Model/HolidayType.cs`, `Evaluation/RegionResolver.cs`, `Evaluation/NameChooser.cs`,
  `tests/HolidayRules.Tests/Catalog/*.cs`, `tests/HolidayRules.Tests/Catalog/Files/XA.json` and
  `XB.json` (small hand-written test countries)
- Test: `tests/HolidayRules.Tests/Catalog/*.cs`

**Interfaces:**
- Consumes: `RuleParser`, `RuleApplier`, calendars.
- Produces: the public `HolidayCatalog` API (see the top of this plan) and the rule-file format
  Task 8 writes:

```json
{
  "$schema": "https://youritgroup.github.io/HolidayRules/schema/rule-file.schema.json",
  "schemaVersion": 1,
  "code": "AU",
  "names": { "en": "Australia" },
  "langs": ["en"],
  "zones": ["Australia/Sydney"],
  "dayoff": "sunday",
  "weekend": ["saturday", "sunday"],
  "days": {
    "12-25 and if saturday then next monday if sunday then next tuesday":
      { "id": "christmas-day", "name": { "en": "Christmas Day" }, "substitute": true },
    "2nd sunday in May": { "id": "mothers-day", "name": { "en": "Mother's Day" }, "type": "observance" }
  },
  "states": { "VIC": { "names": { "en": "Victoria" }, "zones": ["Australia/Melbourne"],
                       "days": { "1st monday in October": false }, "regions": {} } }
}
```

  Day entries keep date-holidays' keys (`type`, `substitute`, `active`, `disable`, `enable`,
  `note`) plus `id` and a resolved `name` map. `false` removes an inherited day with the same rule
  key. Keys may carry a `#n` suffix, stripped before parsing.

- [ ] **Step 1: Write the failing tests**, using `XA.json` (a country with a state and a region,
  one `false`, one `active` range, one `disable`/`enable` pair, a substitute rule, one `tibetan`
  rule, one rule with a typo, names in `en`, `de`, `de-ch`) and `XB.json` with `schemaVersion: 2`:

```csharp
[Fact] public void Region_inherits_state_and_country_days();
[Fact] public void False_removes_an_inherited_day();
[Fact] public void Active_ranges_enable_and_disable_apply();
[Fact] public void Substitute_occurrence_has_its_own_id()      // "<id>-substitute", Substitute true
[Fact] public void One_bad_rule_does_not_stop_the_file()       // other days resolve; Problems has InvalidRule and UnsupportedRule with File, RegionPath, Rule
[Fact] public void Newer_schema_file_is_skipped()              // XB absent from Regions(null); Problems has NewerSchema
[Fact] public void Occurrence_overlapping_the_window_start_is_included() // a "12-30 P4D" day, from = 2027-01-01 → included, Start 2026-12-30
[Fact] public void Names_fall_back_by_language()               // ["de-CH"] → de-ch name; ["de-AT"] → de; ["fr"] → country's own language; Names has every language
[Fact] public void Region_paths_are_case_insensitive()         // Holidays("xa/st", …) works; Regions return "XA/ST"
[Fact] public void Unknown_region_throws()                     // ArgumentException
[Fact] public void Type_defaults_to_public();
[Fact] public void If_is_holiday_rules_see_the_regions_other_holidays(); // port Holidays.js' handling, one case from date-holidays' own tests
[Fact] public void Regions_lists_children_with_has_children();
```

- [ ] **Step 2: Run.** → FAIL.
- [ ] **Step 3: Implement** by porting `Data.js` (inheritance, `false`, `#n`) and `Holidays.js`
  (`getHolidays` for a year, `if is holiday`, `bridge`, active/enable/disable) without its time-zone
  handling. Ids come from the file; the substitute suffix is added here. Name choice: for each
  requested language, an exact case-insensitive match, then its base language; then the country's
  first `langs` entry; then the first name in the map.
- [ ] **Step 4: Run** `dotnet test` → PASS.
- [ ] **Step 5: Commit** `feat: load rule files and resolve a region's holidays`.

### Task 8: Import date-holidays data

**Files:**
- Create: `tools/import/import.mjs`, `tools/validate.mjs`, `schema/rule-file.schema.json`,
  `rules/*.json` (generated), `LICENSE-DATA.md`, `tests/HolidayRules.Tests/RuleFilesTests.cs`
- Modify: `README.md` (data section)

**Interfaces:**
- Consumes: the rule-file format from Task 7.
- Produces: `rules/<CC>.json` for every country in date-holidays 4.0.1's `holidays.json`, and
  `node tools/import/import.mjs [--report]`, which prints added, removed and changed ids per file.

- [ ] **Step 1: Write the failing test**

```csharp
[Fact]
public void Every_rule_file_loads()
{
    var catalog = HolidayCatalog.Load(Directory.GetFiles(RepoPaths.Rules, "*.json").Select(File.OpenRead));
    Assert.DoesNotContain(catalog.Problems, p => p.Kind is CatalogProblemKind.InvalidFile or CatalogProblemKind.InvalidRule or CatalogProblemKind.NewerSchema);
    Assert.True(catalog.HasRegion("AU/VIC"));
    Assert.True(catalog.HasRegion("DE/BY/A"));
}

[Fact]
public void Ids_are_unique_slugs_per_resolved_region()
    // for every region path: ids match ^[a-z0-9]+(-[a-z0-9]+)*$, none ends in "-substitute",
    // and two days with different English names never share an id.

[Fact]
public void Victoria_2026_has_its_known_holidays()
    // AU/VIC, 2026: christmas-day 2026-12-25; boxing-day 2026-12-26; boxing-day-substitute 2026-12-28;
    // labour-day 2026-03-09; melbourne-cup 2026-11-03 (types as the data says).
```

  The exact ids in the last test are whatever the slug rule below produces; adjust the test to the
  generated file, not the other way round.
- [ ] **Step 2: Run.** → FAIL (no `rules/`).
- [ ] **Step 3: Write `import.mjs`.** For each country in `holidays.json`:
  - copy `names`, `langs`, `zones`, `dayoff`, `weekend`; turn a state or region's string `name`
    into `names: { <country's first lang>: name }`;
  - replace `_name` with the full `name` map from `holidays.json`'s `names`;
  - inline `_days` (copy the referenced country's days under this country's own);
  - give each day an `id`: the slug of its English name (or first name), lower-case ASCII with
    diacritics removed and anything else turned into `-`. Days with the same English name share an
    id (they are the same holiday under different rules over time). If the file already exists,
    keep the id it had for the same rule key at the same path;
  - write `schemaVersion: 1`, two-space indented, keys in source order, one file per country.
  Then write `schema/rule-file.schema.json` (draft 2020-12) for the format in Task 7, and
  `tools/validate.mjs` (ajv) that validates every `rules/*.json` and exits non-zero on failure.
  `LICENSE-DATA.md`: CC BY-SA 4.0, credit "date-holidays by commenthol", and the attribution list
  copied from date-holidays' `LICENSE`.
- [ ] **Step 4: Run** `node tools/import/import.mjs && node tools/validate.mjs && dotnet test` → PASS.
- [ ] **Step 5: Commit** `feat: import the date-holidays 4.0.1 rule data`.

### Task 9: Conformance suite

**Files:**
- Create: `tools/conformance/generate.mjs`, `conformance/exceptions.json`,
  `tests/HolidayRules.Tests/Conformance/ConformanceTests.cs`

**Interfaces:**
- Consumes: `rules/*.json`, `HolidayCatalog`, the normalisation from Task 1.
- Produces: `node tools/conformance/generate.mjs --out <dir> --from 2000 --to 2050`, writing one
  file per region path (`<dir>/AU.json`, `<dir>/AU/VIC.json`), each
  `[{ "rule": string, "start": "YYYY-MM-DD", "end": "YYYY-MM-DD", "substitute": bool, "type": string }]`.
  The test reads the directory named by the environment variable `HOLIDAYRULES_GOLDEN`.
  `exceptions.json`: `[{ "region": "XX/YY", "rule": "…", "years": [2031], "reason": "…" }]`.

- [ ] **Step 1: Write the test**

```csharp
[SkippableTheory, MemberData(nameof(RegionPaths))]   // every region path in the golden dir
public void Matches_date_holidays(string regionPath)
{
    // Skip when HOLIDAYRULES_GOLDEN is unset (local runs without Node).
    // Compare catalog.Holidays(regionPath, 2000-01-01, 2050-12-31, ["en"]) to the golden file by
    // (start, end, substitute, type), ignoring golden entries whose rule the catalog reports as
    // UnsupportedRule (listed in the test output as "unsupported in this engine version") and
    // entries in exceptions.json. Any other difference fails with the region, rule and dates.
}
```

  Use `Xunit.SkippableFact` (add the package to the test project only).
- [ ] **Step 2: Run** `node tools/conformance/generate.mjs --out artifacts/golden --from 2000 --to 2050`
  then `HOLIDAYRULES_GOLDEN=artifacts/golden dotnet test --filter ConformanceTests`. Expect failures.
- [ ] **Step 3: Fix the engine until it passes.** Fix ported code, not the golden data. An
  exception is allowed only for a documented, deliberate difference (a correction to the data);
  each needs a `reason`. Floating-point drift in the Chinese calendar is a bug, not an exception.
- [ ] **Step 4: Run** the same commands → PASS, plus `dotnet test` without the variable → PASS
  (conformance skipped).
- [ ] **Step 5: Commit** `test: conformance with date-holidays for 2000-2050`.

### Task 10: Publisher and the data package

**Files:**
- Create: `tools/HolidayRules.Publish/HolidayRules.Publish.csproj`, `tools/HolidayRules.Publish/Program.cs`,
  `tools/HolidayRules.Publish/SiteWriter.cs`, `src/HolidayRules.Data/HolidayRules.Data.csproj`,
  `src/HolidayRules.Data/RuleFiles.cs`, `tests/HolidayRules.Tests/Publish/SiteWriterTests.cs`,
  `tests/HolidayRules.Tests/Packaging/DataPackageTests.cs`
- Modify: `HolidayRules.sln`

**Interfaces:**
- Consumes: `HolidayCatalog`.
- Produces:
  - `dotnet run --project tools/HolidayRules.Publish -- --rules rules --out site --version <v> [--today YYYY-MM-DD]`
    (`--today` for tests; defaults to the UTC date). `SiteWriter.Write(string rulesDir, string outDir, string version, DateOnly today)`.
  - Site layout: `site/index.json`, `site/rules/<CC>.json` (stamped with `"version"`),
    `site/dates/<path>.json`, `site/schema/rule-file.schema.json`.
  - `index.json`: `{ "schemaVersion": 1, "version", "generated": ISO-8601 UTC, "countries": [ { "code", "names", "langs", "regions": [ { "code": "AU/VIC", "names", "regions": [] } ] } ] }`.
  - Dates file: `{ "schemaVersion": 1, "version", "region", "from", "to", "holidays": [ { "id", "name": { lang: name }, "start", "end", "type", "substitute" } ] }`.
  - `HolidayRules.Data`: `public static class RuleFiles { public static IEnumerable<Stream> Open(); public static string Version { get; } }`,
    the rule files embedded as resources, stamped with the package version at pack time;
    `PackageLicenseExpression` `CC-BY-SA-4.0`, `LICENSE-DATA.md` packed.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] public void Dates_window_runs_from_last_year_to_five_years_ahead()
    // today 2026-12-14 → dates/AU/VIC.json "from": "2025-01-01", "to": "2031-12-31".
[Fact] public void Writes_a_dates_file_per_region_path()   // dates/AU.json, dates/AU/VIC.json, dates/DE/BY/A.json exist
[Fact] public void Index_lists_every_country_with_nested_regions();
[Fact] public void Stamps_the_version_into_rule_files();
[Fact] public void Dates_files_carry_every_name_language();
[Fact] public void Data_package_files_load_cleanly()
    // HolidayCatalog.Load(RuleFiles.Open()) has no InvalidFile/InvalidRule/NewerSchema problems.
```

- [ ] **Step 2: Run.** → FAIL.
- [ ] **Step 3: Implement** `SiteWriter` and the data project (MSBuild: embed `../../rules/*.json`;
  a target stamps `"version": "$(PackageVersion)"` into copies under `obj/` before embedding).
- [ ] **Step 4: Run** `dotnet test`, then `dotnet run --project tools/HolidayRules.Publish -- --rules rules --out site --version 2026.12.14.1-preview`
  and `dotnet pack -c Release -o artifacts`. Expect `site/dates/AU/VIC.json`, and
  `HolidayRules.1.0.0-preview.1.nupkg` plus `HolidayRules.Data.*.nupkg` in `artifacts/`.
- [ ] **Step 5: Commit** `feat: publish the site and pack the data package`.

### Task 11: CI, Pages and release workflows; contributor docs

**Files:**
- Create: `.github/workflows/ci.yml`, `.github/workflows/publish.yml`,
  `.github/workflows/release-engine.yml`, `CONTRIBUTING.md`
- Modify: `README.md`

**Interfaces:**
- Consumes: every command above.
- Produces: the workflows below. None of them can be run from here; verification is `actionlint`
  plus a local dry run of each `run:` step.

- [ ] **Step 1: `ci.yml`** on `pull_request` and `push` to `main`: checkout; `actions/setup-dotnet`
  (10.0.x); `actions/setup-node` (24) with `npm ci` in `tools/`; `node tools/validate.mjs`;
  `node tools/conformance/generate.mjs --out artifacts/golden --from 2000 --to 2050`;
  `HOLIDAYRULES_GOLDEN=artifacts/golden dotnet test -c Release`. Use actions pinned to versions
  that run on Node 24.
- [ ] **Step 2: `publish.yml`** on `push` to `main` touching `rules/**`, `schema/**`, `src/**` or
  `tools/HolidayRules.Publish/**`, and `workflow_dispatch`: run the same tests; compute
  `VERSION=$(date -u +%Y.%-m.%-d).${{ github.run_number }}`, plus `-preview` when
  `vars.DATA_PRERELEASE == 'true'`; run the publisher into `site/`; `actions/upload-pages-artifact`
  and `actions/deploy-pages` (permissions `pages: write`, `id-token: write`); then
  `dotnet pack src/HolidayRules.Data -p:PackageVersion=$VERSION`, `NuGet/login@v1` with
  `user: ${{ vars.NUGET_USER }}`, and `dotnet nuget push` with the token it returns; then tag
  `data-v$VERSION`. Skip the NuGet steps when `vars.NUGET_USER` is empty, so Pages can go live
  before the nuget.org policy exists.
- [ ] **Step 3: `release-engine.yml`** on tags `engine-v*`: test, `dotnet pack src/HolidayRules`
  with `PackageVersion` from the tag (`engine-v1.0.0-preview.1` → `1.0.0-preview.1`),
  `NuGet/login@v1`, push.
- [ ] **Step 4: Verify.** `actionlint` (install with Homebrew if missing) → no errors. Run each
  `run:` step's command locally once, except NuGet login/push and Pages deploy.
- [ ] **Step 5: Docs.** `README.md`: what the repository is, the two packages and their licences,
  the Pages URLs, supported and unsupported calendars, and the maintainer's one-off setup: Pages
  source "GitHub Actions"; repository variables `NUGET_USER` and `DATA_PRERELEASE=true`; a nuget.org
  trusted publishing policy for `YourITGroup/HolidayRules` with workflows `publish.yml` and
  `release-engine.yml`. `CONTRIBUTING.md`: how to add or correct a holiday (edit `rules/<CC>.json`,
  keep ids stable, run `node tools/validate.mjs` and `dotnet test`), the rule language link, how to
  record a conformance exception, and the manual date-holidays update (`npm i` a new pinned version,
  `node tools/import/import.mjs --report`, review id changes).
- [ ] **Step 6: Commit** `ci: test, publish to Pages and NuGet, release the engine`.

---

## After the last task

Report to the maintainer, in this order: the one-off setup from the README; that nothing has been
pushed; the conformance summary (regions compared, holidays skipped as unsupported per calendar,
exceptions); and any `-substitute` or id collisions the import reported.
