# OpenOrClosed holiday rules: server side Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Make the Holidays property understand regions, rule holidays and holidays from any region's list on the server. Do it through one holiday calendar, fed by the HolidayRules engine and registry, with a background cache and Management API endpoints for the step 3 editor.

**Architecture:** The engine and the bundled rules come from NuGet (`HolidayRules`, `HolidayRules.Data`).
- **Catalogue provider:** builds the engine's catalogue from cached rule files, layered over the bundled ones.
- **Background refresher:** fetches newer files for the regions in use into `umbraco/Data/OpenOrClosed/Holidays/`.
- **`IHolidayCalendar`:** turns a `HolidaySchedule` plus a date range into resolved holidays, from rules or from dates files.
- **Converter:** resolves a window around today into an internal field. The static extension methods read that field next to the editor's fixed holidays, so `OpeningHoursOn`/`IsOpenAt` still need no services.
- **Management API controller:** serves the region tree, a region's holidays and a preview.

**Tech Stack:** C#, Umbraco 17 (`net10.0`) and 19 (`net11.0`) flavours of one package, System.Text.Json, ASP.NET Core Management API controllers, `IHttpClientFactory`, `BackgroundService`, xUnit + FluentAssertions + NSubstitute.

**Spec:** `docs/superpowers/specs/2026-12-14-holiday-rules-design.md`: Part 3 except *Editor UI* and *Data type setting*, plus *Testing → OpenOrClosed server*. *Delivery order* step 2.

## Global Constraints

- Branch `feature/91-holiday-rules-server`, cut from `docs/91-holiday-rules`, which is rebased on `origin/master`. Commit per task. **Don't push.** The maintainer releases steps 2 and 3 together.
- Every change goes into both flavours. Shared settings go in `OpenOrClosed/OpenOrClosed.props`, and Umbraco package references go in each project file. Tests live in `tests/OpenOrClosed.Tests`, which the V17 project compiles by link. Every task ends green on **both** `dotnet test tests/OpenOrClosed.Tests` and `dotnet test tests/OpenOrClosed.Tests.V17`.
- Run dotnet as `export PATH=/usr/local/share/dotnet:$PATH DOTNET_ROOT=/usr/local/share/dotnet; dotnet …`.
- Package references, verbatim:
  - `HolidayRules` `[1.0.0-preview.1,2.0.0)`
  - `HolidayRules.Data` `2026.12.14.1-preview` (a minimum)
  - `Umbraco.Cms.Api.Management` `$(UmbracoCmsVersion)`
- **System.Text.Json only.** Newtonsoft must not appear. Stored values are read with `StoredValueJson.Deserialize<T>`, and every public model property carries its `[JsonPropertyName]`. The Delivery API serialises with Umbraco's options, so wire names and converters travel on the properties.
- **Public API changes are additive only.** No existing member is removed, renamed or retyped, and no existing constructor signature changes; add overloads instead.
- Namespaces follow the existing `OpenOrClosed.Core.<Folder>` pattern. New service code lives in `OpenOrClosed/Holidays/` (`OpenOrClosed.Core.Holidays`).
- Settings section `OpenOrClosed:Holidays`:

  | Setting | Default |
  |---|---|
  | `Source` | `Rules` (or `Dates`) |
  | `RegistryUrl` | `https://youritgroup.github.io/HolidayRules/` |
  | `RefreshInterval` | `1.00:00:00` |
  | `Offline` | `false` |
- Cache folder: `umbraco/Data/OpenOrClosed/Holidays/` under the content root. Layout:
  - `index.json`
  - `rules/<CC>.json`
  - `dates/<path>.json` (`dates/AU/VIC.json`)
  - `regions.json` (the regions in use)
- **Nothing on a request path makes an HTTP call.** Only the background refresher uses the network. Reading the disk and loading the catalogue on first use are allowed.
- Engine facts to use, not rediscover:
  - `HolidayCatalog.Load(IEnumerable<Stream>)`: **the first file for a country wins**. Every later file for that country adds a `CatalogProblem` with `Kind == InvalidFile` whose `Reason` contains `"was already loaded"`. Filter those out.
  - `Holidays(path, from, to, languages)` throws `ArgumentException` for an unknown path, so check `HasRegion` first. With `languages = []`, `Name` is the country's own-language name, and `Names` holds every language.
  - `RuleEvaluator.Evaluate(rule, from, to)` → `RuleResult(Status Ok|Unsupported|Invalid, Reason, Occurrences)`.
  - `EngineInfo.SupportedSchemaVersion` is a **property**; read it at run time.
  - `RuleFiles.Open()` gives the bundled files, and `RuleFiles.Version` their registry version.
  - Loading every bundled file takes about 210 ms. China takes about 78 ms per 7 years uncached.
- Holiday types: `public` holidays are on by default. `bank`, `school`, `optional` and `observance` are off unless an override enables them. That default applies only to the value's own region.
- Converter window: 1 January last year to 31 December next year. `upcoming` covers today to today + 365 days, by `end >= today`.
- Real data the tests use, from `HolidayRules.Data 2026.12.14.1-preview`:
  - `AU/VIC`:
    - `christmas-day` 2026-12-25 and `boxing-day` 2026-12-26, both public;
    - `boxing-day-substitute` 2026-12-28, public, substitute, named "Boxing Day";
    - `term-4-holidays` 2026-12-19..2026-12-30, school;
    - `good-friday` 2027-03-26, `easter-monday` 2027-03-29, `anzac-day` 2027-04-25.
  - `AU`: `mother-s-day` and `father-s-day` are observances.
  - `CN`:
    - `spring-festival` on 2027-02-06, 07 and 08: three one-day occurrences with one id; English name "Spring Festival";
    - `national-day` on 2027-10-01, 02 and 03.
  - Rules:
    - `easter -2 P4D` → 2027-03-26..2027-03-29;
    - `every 2 weeks since 2027-01-07` → 01-07, 01-21, 02-04 …;
    - `last sunday in every month` → 2027-01-31, 02-28, 03-28, 04-25;
    - `nonsense rule` → Invalid.

## Review Focus

1. **A stored `region` the catalogue doesn't have** (a typo, a removed region, or `au/vic` in lower case): there are no region holidays and nothing throws. The page renders with the editor's own holidays, and `au/vic` resolves the same as `AU/VIC`. Pinned in Task 5.
2. **Widening across a year boundary** (Christmas with `daysAfter: 10`; New Year's Day with `daysBefore: 3`): the January dates still match, and the occurrence from last December is found when asking about January. Pinned in Task 3 (fixed) and Task 5 (region).
3. **A corrupt, truncated or hand-edited cached file**: it's skipped with one warning, and the bundled copy of that country is used. Pinned in Task 4.
4. **The cache folder can't be written** (read-only disk, or the file is locked by another process): the refresh logs a warning and returns. Nothing throws into the host, and the bundled data keeps working. Pinned in Task 7.
5. **Bad endpoint input** (`from` after `to`, a 50-year window, an unknown or URL-encoded region path, a preview with both or neither of `rule` and `regionHoliday`): returns 400 or 404 with problem details, never a 500 or a slow loop. Pinned in Task 9.

## Decisions this plan makes (calls), with their cost if wrong

- **No engine change in step 2.** The editor's holiday picker and its missing-id check use `GET regions/{path}` over a window. Step 3 asks for five years. Cost: a holiday that occurs less often than every five years looks missing in the picker.
- **Regions in use** are recorded by `IHolidayCalendar.Resolve`: the value's `region` and every `regionHoliday.region`. They're persisted to `regions.json`, so a restart remembers them. The spec's "regions some Holidays value uses" therefore means "used since installation"; nothing scans the database. Cost: a region is fetched only after a page using it is rendered or previewed, and until then it uses the bundled copy.
- **An override's `enabled` left out** means the type's default: on for `public`, off for the rest.
- **`IHolidayCalendar`, `ResolvedHoliday`, `RegionHolidayOccurrence` and `HolidayRegion` are public.** The converter's and the controller's public constructors need them. Cost: more public API to keep stable.
- **The converter keeps its existing constructor** and gains a second one, marked `[ActivatorUtilitiesConstructor]`.
- **`Source: Dates` falls back per calendar year.** A year inside the dates file's window uses the file; any other year uses the rules.
- **Endpoint windows** are at most 10 years. The preview's `years` is 1–10, and its `from` defaults to today (UTC).
- **Preview resolves through the calendar,** so it records the previewed region as in use. Cost: a previewed but unsaved region gets fetched.
- **Prerelease dependencies:** OpenOrClosed now depends on prerelease `HolidayRules` packages. Packing a stable OpenOrClosed then warns NU5104. Release (after step 3) needs either stable HolidayRules packages or the maintainer's decision to accept the warning. This plan doesn't release.

---

### Task 1: Branch, package references and settings

**Files:**
- Modify: `OpenOrClosed/OpenOrClosed.props` (HolidayRules package references)
- Modify: `OpenOrClosed/OpenOrClosed.csproj`, `OpenOrClosed/OpenOrClosed.V17.csproj` (Umbraco.Cms.Api.Management)
- Create: `OpenOrClosed/Holidays/HolidaysSettings.cs`
- Test: `tests/OpenOrClosed.Tests/Holidays/HolidaysSettingsTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class HolidaysSettings`:
    - `const string SectionName = "OpenOrClosed:Holidays"`;
    - `HolidayDataSource Source { get; set; } = Rules`;
    - `string RegistryUrl { get; set; } = "https://youritgroup.github.io/HolidayRules/"`;
    - `TimeSpan RefreshInterval { get; set; } = TimeSpan.FromDays(1)`;
    - `bool Offline { get; set; }`;
    - `Uri RegistryBase` (`RegistryUrl` with a trailing `/` ensured).
  - `public enum HolidayDataSource { Rules, Dates }`.

- [ ] **Step 1: Create the branch.** `git checkout -b feature/91-holiday-rules-server docs/91-holiday-rules`
- [ ] **Step 2: Write the failing tests.**

```csharp
[Fact] public void Defaults_MatchTheSpec()
{
    var s = new HolidaysSettings();
    s.Source.Should().Be(HolidayDataSource.Rules);
    s.RegistryUrl.Should().Be("https://youritgroup.github.io/HolidayRules/");
    s.RefreshInterval.Should().Be(TimeSpan.FromDays(1));
    s.Offline.Should().BeFalse();
}
[Fact] public void Binds_FromTheOpenOrClosedHolidaysSection()   // ConfigurationBuilder.AddInMemoryCollection:
    // "OpenOrClosed:Holidays:Source"="Dates", ":RefreshInterval"="06:00:00", ":Offline"="true",
    // ":RegistryUrl"="https://example.test/fork" → Source Dates, 6 h, Offline, RegistryBase "https://example.test/fork/"
```

- [ ] **Step 3: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter FullyQualifiedName~HolidaysSettingsTests`. Expected: compile failure, because `HolidaysSettings` doesn't exist yet.
- [ ] **Step 4: Add the package references and `HolidaysSettings`.**
  - Put the two HolidayRules references in an `ItemGroup` in `OpenOrClosed.props`, with a comment: the engine is MIT; the data is CC BY-SA 4.0 and only consumed, never redistributed by this package.
  - Put `Umbraco.Cms.Api.Management` next to `Umbraco.Cms.Web.Website` in both project files.
  - If the test project doesn't already have `Microsoft.Extensions.Configuration` through Umbraco, add it to `tests/OpenOrClosed.Tests/OpenOrClosed.Tests.props`.
- [ ] **Step 5: Run both test projects to see them pass.** `dotnet test tests/OpenOrClosed.Tests` and `dotnet test tests/OpenOrClosed.Tests.V17`. Expected: all pass, with existing counts unchanged plus the 2 new tests.
- [ ] **Step 6: Commit.** `feat: reference the HolidayRules engine and data; holiday settings (#91)`

### Task 2: Stored-value fields and wire format

**Files:**
- Modify: `OpenOrClosed/Models/Holiday.cs`, `OpenOrClosed/Models/HolidaySchedule.cs`, `OpenOrClosed/Models/OpeningHoursForDate.cs`
- Create:
  - `OpenOrClosed/Models/RegionHolidayOverride.cs`, `OpenOrClosed/Models/RegionHolidayReference.cs`
  - `OpenOrClosed/Models/HolidaySource.cs`, `OpenOrClosed/Models/ResolvedHoliday.cs`
  - `OpenOrClosed/Serialization/HolidaySourceJsonConverter.cs`
- Test: `tests/OpenOrClosed.Tests/Serialization/HolidayScheduleJsonTests.cs` (add tests)

**Interfaces:**
- Produces:
  - `Holiday` gains:
    - `string? Rule` (`"rule"`, written only when not null);
    - `RegionHolidayReference? RegionHoliday` (`"regionHoliday"`, written only when not null);
    - `int DaysBefore` and `int DaysAfter` (`"daysBefore"`, `"daysAfter"`, written only when not 0).
  - `public sealed class RegionHolidayReference { string Region ("region"); string Id ("id") }`.
  - `HolidaySchedule` gains:
    - `string? Region` (`"region"`, written only when not null);
    - `IReadOnlyList<RegionHolidayOverride> RegionHolidays` (`"regionHolidays"`, default `[]`);
    - `IReadOnlyList<ResolvedHoliday> Upcoming` (`"upcoming"`, default `[]`, always written);
    - `internal IReadOnlyList<ResolvedHoliday> Resolved { get; init; } = []`, marked `[JsonIgnore]`.
  - `public sealed class RegionHolidayOverride`:
    - `string Id` (`"id"`);
    - `bool? Enabled` (`"enabled"`);
    - `string? Name` (`"name"`);
    - `int DaysBefore`, `int DaysAfter`;
    - `HolidayHoursMode HoursMode` (`"hoursMode"`, with `HolidayHoursModeJsonConverter`, default `Default`);
    - `IReadOnlyList<HoursRange> Hours` (`"hours"`).
  - `public enum HolidaySource { Own, Region }`, written as `"own"`/`"region"` by `HolidaySourceJsonConverter`. That's `JsonStringEnumConverter<HolidaySource>` with `JsonNamingPolicy.CamelCase`, applied by attribute on each property.
  - `public sealed class ResolvedHoliday`:
    - `"name"`, `"start"`, `"end"` (`DateOnly`, already widened);
    - `"hoursMode"`, `"hours"`, `"source"`;
    - `"id"`: `string?`, the region holiday id or null, always written;
    - `internal int Rank` and `internal bool IsFixed`, both `[JsonIgnore]`.
  - `OpeningHoursForDate` gains `HolidaySource? HolidaySource` and `string? RegionHolidayId`.

- [ ] **Step 1: Write the failing tests.**

```csharp
[Fact] public void SpecExample_RoundTripsRegionOverridesAndOwnRuleHolidays()
// Deserialize (StoredValueJson) the spec's JSON:
//   "region":"AU/VIC";
//   regionHolidays: { id boxing-day, enabled false } and
//     { id christmas, enabled true, daysBefore 1, daysAfter 2, hoursMode closed };
//   one own holiday { name "Easter long weekend", rule "easter -2 P4D", daysAfter 0 }, and
//   one own holiday { name "Chinese New Year", regionHoliday { region "CN", id "spring-festival" } }.
// Assert:
//   Region "AU/VIC";
//   RegionHolidays[0].Enabled false; RegionHolidays[1].DaysBefore 1, DaysAfter 2, HoursMode Closed;
//   Holidays[0].Rule "easter -2 P4D";
//   Holidays[1].RegionHoliday.Region "CN" and Id "spring-festival".
[Fact] public void ExistingValue_LoadsWithEmptyNewFields()
// The existing StoredValue fixture → Region null, RegionHolidays empty, every holiday has Rule null,
// RegionHoliday null, DaysBefore 0 and DaysAfter 0.
[Fact] public void ExistingHoliday_SerialisesWithoutNewKeys()
// JsonSerializer.Serialize(new Holiday { Name = "x", Start = …, End = … }) contains none of
// "rule", "regionHoliday", "daysBefore", "daysAfter".
[Fact] public void Schedule_AlwaysWritesUpcoming_AndOmitsNullRegion()
// Serialize(new HolidaySchedule()) contains "\"upcoming\":[]" and not "\"region\"".
[Fact] public void ResolvedHoliday_WritesSourceInCamelCase_AndHidesInternals()
// Serialize a ResolvedHoliday { Source = Region, Id = "good-friday", Rank = 3 } contains
// "\"source\":\"region\"" and "\"id\":\"good-friday\"", and neither "rank" nor "isFixed".
```

- [ ] **Step 2: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter FullyQualifiedName~HolidayScheduleJsonTests`. Expected: compile failure.
- [ ] **Step 3: Add the fields and types listed above.** No logic yet. Use `JsonIgnoreCondition.WhenWritingNull` / `WhenWritingDefault` as listed. Document in XML comments:
  - `Rule` and `RegionHoliday`: when either is present, `Start`, `End` and `RepeatYearly` are ignored; `RegionHoliday` beats `Rule`.
  - `RegionHolidayOverride.Enabled`: when left out, the holiday's type decides.
- [ ] **Step 4: Run both test projects to see them pass.** Expected: all pass. The existing Delivery API tests must pass unchanged. If one asserts the exact JSON of a converted schedule, its expected text gains only `"upcoming":[]`. Add a `Ruling:` line saying so.
- [ ] **Step 5: Commit.** `feat: region, overrides and rule fields on the Holidays value (#91)`

### Task 3: One matching rule for fixed and resolved holidays

**Files:**
- Create: `OpenOrClosed/Extensions/HolidayMatching.cs` (internal static)
- Modify: `OpenOrClosed/Extensions/OpeningHoursExtensions.cs` (`MatchingHoliday`, `Covers` and `OpeningHoursOn` delegate to it)
- Test: `tests/OpenOrClosed.Tests/Extensions/HolidayMatchingTests.cs`

**Interfaces:**
- Consumes: Task 2's model fields, and `HolidaySchedule.Resolved`. Tests set `Resolved` directly through the `init` accessor.
- Produces:
  - `internal static IEnumerable<ResolvedHoliday> HolidayMatching.FixedOccurrences(HolidaySchedule schedule, DateOnly from, DateOnly to)`: the editor's holidays with no `Rule` and no `RegionHoliday`, widened, overlapping `[from, to]`, with `Source = Own`, `IsFixed = true`, `Rank` = list index and `Id` null. A repeating holiday yields one occurrence per year, via `Start.AddYears`.
  - `internal static HolidayMatch? HolidayMatching.Match(HolidaySchedule? schedule, DateOnly date)`.
  - `internal sealed record HolidayMatch(Holiday Holiday, HolidaySource Source, string? RegionHolidayId)`.

Matching rule, the only place it lives:
- Candidates are the fixed holidays (tested as `Covers` does today, widened by `DaysBefore`/`DaysAfter`) plus every `schedule.Resolved` entry covering the date that isn't `IsFixed`.
- If any candidate is `Own`, the earliest occurrence start wins, then the lowest `Rank`.
- Otherwise, among `Region` candidates, the earliest start wins, then the lowest `Rank`.
- A fixed holiday matches as itself, as today.
- A resolved one matches as a **new** `Holiday` with `Start`/`End` = the occurrence, `RepeatYearly = false`, and the resolved name, hours mode and hours.

- [ ] **Step 1: Write the failing tests.** Use a weekly schedule open Mon–Sun 09:00–17:00. Call `OpeningHoursOn` unless a test says otherwise.

```csharp
[Fact] public void OwnHoliday_BeatsRegionHoliday_OnTheSameDate()
// Resolved: a region "Christmas Day" 2026-12-25, Closed, Rank 0. Own fixed holiday "Open late" 2026-12-25 Custom 18:00–22:00.
// OpeningHoursOn(2026-12-25): Holiday.Name "Open late", HolidaySource Own, RegionHolidayId null.
[Fact] public void RegionHoliday_Matches_AsANewNonRepeatingHolidayWithItsId()
// Resolved: { Name "Boxing Day", Start=End=2026-12-28, Source Region, Id "boxing-day-substitute", HoursMode Default }, DefaultHours [].
// Result: IsOpen false, Holiday.RepeatYearly false, Holiday.Start 2026-12-28, HolidaySource Region, RegionHolidayId "boxing-day-substitute".
[Fact] public void RegionHolidays_TieOnStart_BreaksOnRank()
[Fact] public void OwnResolved_AndOwnFixed_CompareByStartThenListOrder()
[Fact] public void FixedHoliday_WidenedAcrossNewYear_MatchesInJanuary()
// Own repeating holiday 12-25..12-25, DaysAfter 10: 2027-01-04 matches (the 2026 occurrence), 2027-01-05 does not.
[Fact] public void FixedHoliday_WithRuleSet_IsIgnoredByTheFixedPath()
// Own holiday Start=End=2026-12-25 plus Rule "12-25", nothing in Resolved: 2026-12-25 has no holiday.
[Fact] public void ResolvedFixedEntries_AreNotCountedTwice()
// Resolved also holds an IsFixed copy of a fixed holiday: still one match, the fixed holiday itself.
[Fact] public void FixedOccurrences_RepeatsYearly_AndWidens()
// RepeatYearly 2020-04-25, DaysBefore 1, window 2026-01-01..2027-12-31 → [2026-04-24..2026-04-25, 2027-04-24..2027-04-25], Rank = list index, IsFixed true.
```

The existing `OpeningHoursExtensionsTests` stay untouched; their passing is the check that nothing changed when `Resolved` is empty.

- [ ] **Step 2: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter FullyQualifiedName~HolidayMatchingTests`. Expected: compile failure.
- [ ] **Step 3: Implement `HolidayMatching`.** Rewire `OpeningHoursOn` to set `HolidaySource` and `RegionHolidayId` from the match. Delete the old private `Covers`/`MatchingHoliday` bodies; the `AddYears` arithmetic and its comment move into `HolidayMatching`.
- [ ] **Step 4: Run both test projects to see them pass.** Expected: all pass, including the unchanged `OpeningHoursExtensionsTests`.
- [ ] **Step 5: Commit.** `feat: one matching rule for fixed and resolved holidays (#91)`

### Task 4: Cache folder and catalogue provider

**Files:**
- Create: `OpenOrClosed/Holidays/HolidayCacheDirectory.cs`, `OpenOrClosed/Holidays/HolidayCatalogProvider.cs`
- Test: `tests/OpenOrClosed.Tests/Holidays/HolidayCatalogProviderTests.cs`, plus a shared fixture `tests/OpenOrClosed.Tests/Holidays/TempCacheDirectory.cs` (a temp folder deleted on dispose)

**Interfaces:**
- Consumes: `HolidaysSettings` (Task 1).
- Produces:
  - `internal sealed class HolidayCacheDirectory(string root)`:
    - `string Root`, `string IndexPath`, `string RegionsPath`;
    - `string RulesPath(string countryCode)` (upper case, `rules/AU.json`);
    - `string DatesPath(string regionPath)` (`dates/AU/VIC.json`, upper case);
    - `IEnumerable<string> CachedRuleFiles()`;
    - `void WriteAtomic(string path, ReadOnlySpan<byte> content)`: creates the folders, writes `path + ".tmp"`, then `File.Move(tmp, path, overwrite: true)`.
  - `internal interface IHolidayCatalogProvider`:
    - `HolidayCatalogSnapshot Current { get; }`: loaded on first use, thread-safe;
    - `void Reload()`: builds a new snapshot, then swaps it in.
  - `internal sealed record HolidayCatalogSnapshot(HolidayCatalog Catalog, int Generation)`. `Generation` goes up on every reload, and the calendar's caches key on it.
  - `internal sealed class HolidayCatalogProvider(HolidayCacheDirectory cache, IOptionsMonitor<HolidaysSettings> settings, ILogger<HolidayCatalogProvider> logger) : IHolidayCatalogProvider`.

Loading:
- Pass `Load` the cached rule files first, unless `Offline`, then `RuleFiles.Open()`.
- Drop the "was already loaded" problems.
- Log a `NewerSchema` or cached-file `InvalidFile` problem once per snapshot, at Warning.
- Log `InvalidRule`/`UnsupportedRule` at Debug; the bundled data has 11, all expected.
- A cached file that can't be opened is skipped with a Warning.

- [ ] **Step 1: Write the failing tests.** Use the real bundled data. Write cached files to a temp folder.

```csharp
[Fact] public void NoCache_LoadsTheBundledRules()            // HasRegion("AU/VIC") and HasRegion("CN") true; no Warning logged
[Fact] public void CachedCountry_WinsOverBundled()
// Copy the bundled AU file (RuleFiles.Open by name) into rules/AU.json with "christmas-day"'s name changed to
// "Cached Christmas"; Holidays("AU/VIC", 2026-12-25, 2026-12-25, ["en"]) name "Cached Christmas"; no "already loaded" warning logged.
[Fact] public void Offline_IgnoresTheCache()                 // same cache, Offline=true → name "Christmas Day"
[Fact] public void CachedFileWithNewerSchema_IsSkipped_BundledUsed()
// rules/AU.json with "schemaVersion": EngineInfo.SupportedSchemaVersion + 1 → "Christmas Day", one Warning
[Fact] public void CorruptCachedFile_IsSkipped_BundledUsed()  // rules/AU.json = "{ not json" → "Christmas Day", one Warning
[Fact] public void Reload_SwapsTheSnapshot_AndBumpsGeneration()
[Fact] public void WriteAtomic_LeavesNoTempFile_AndReplaces()
```

- [ ] **Step 2: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter FullyQualifiedName~HolidayCatalogProviderTests`. Expected: compile failure.
- [ ] **Step 3: Implement both classes.** Tests get the bundled AU file from `typeof(RuleFiles).Assembly.GetManifestResourceStream("HolidayRules.Data.rules.AU.json")`.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: layer cached rule files over the bundled HolidayRules.Data (#91)`

### Task 5: The holiday calendar (rules source), names and regions in use

**Files:**
- Create:
  - `OpenOrClosed/Holidays/IHolidayCalendar.cs`, `OpenOrClosed/Holidays/HolidayCalendar.cs`
  - `OpenOrClosed/Holidays/RegionHolidaySource.cs` (internal: per region and year, cached)
  - `OpenOrClosed/Holidays/HolidayNames.cs`, `OpenOrClosed/Holidays/HolidayRegionTracker.cs`
  - `OpenOrClosed/Models/RegionHolidayOccurrence.cs`, `OpenOrClosed/Models/HolidayRegion.cs`
- Test:
  - `tests/OpenOrClosed.Tests/Holidays/HolidayCalendarTests.cs`, `HolidayNamesTests.cs`, `HolidayRegionTrackerTests.cs`
  - a shared `CalendarFixture.cs` that builds one bundled, offline calendar for the class

**Interfaces:**
- Consumes: Tasks 2–4.
- Produces:

```csharp
public interface IHolidayCalendar
{
    /// Every holiday of the schedule overlapping [from, to]: fixed own ones (IsFixed), rule and
    /// regionHoliday own ones, and enabled region ones, widened, ordered by Start, then Own before
    /// Region, then Rank. Records the schedule's regions as in use.
    IReadOnlyList<ResolvedHoliday> Resolve(HolidaySchedule schedule, DateOnly from, DateOnly to, IReadOnlyList<string> languages);
    /// A region's holidays of every type, unwidened; empty for an unknown region.
    IReadOnlyList<RegionHolidayOccurrence> RegionHolidays(string regionPath, DateOnly from, DateOnly to, IReadOnlyList<string> languages);
    IReadOnlyList<HolidayRegion> Regions(IReadOnlyList<string> languages);
    bool HasRegion(string regionPath);
}
public sealed record RegionHolidayOccurrence(string Id, string Name, DateOnly Start, DateOnly End, string Type, bool Substitute);
// JSON names id, name, start, end, type, substitute; Type is "public" | "bank" | "school" | "optional" | "observance"
public sealed record HolidayRegion(string Path, string Code, string Name, IReadOnlyList<HolidayRegion> Children);
// JSON names path, code, name, children
internal static class HolidayNames
{
    /// Each culture lower-cased, then its neutral part: ["en-AU", "en-US"] → ["en-au", "en", "en-us"]; nulls/blanks skipped, duplicates dropped.
    public static IReadOnlyList<string> Languages(params string?[] cultures);
    /// The first language with a name (key match ignoring case), otherwise fallback.
    public static string Choose(IReadOnlyDictionary<string, string> names, IReadOnlyList<string> languages, string fallback);
}
internal sealed class HolidayRegionTracker(HolidayCacheDirectory cache, ILogger<HolidayRegionTracker> logger)
{
    public IReadOnlyCollection<string> Regions { get; }   // upper-case paths, loaded from regions.json on first use
    public bool Record(string? regionPath);                // true when new; persists regions.json (WriteAtomic); raises RegionAdded
    public event Action? RegionAdded;
}
```

How to resolve:
- **Region source:**
  - Cache the engine's `Holidays(path, 1 Jan year, 31 Dec year, [])` per `(Generation, path, year)` in a `ConcurrentDictionary`.
  - Merge years and de-duplicate by `(Id, Start)`.
  - Choose each name from `Names` with `HolidayNames.Choose(names, languages, occurrence.Name)`.
  - Normalise the path to upper case.
  - Ask for the years from `(from − 366 days).Year` to `(to + 366 days).Year`, to cover widening. Clamp `DaysBefore`/`DaysAfter` to 0–366.
- **Region holidays:**
  - Take the region's occurrences.
  - The override is the last entry in `RegionHolidays` with the same `Id` (ordinal).
  - `enabled = override?.Enabled ?? type == public`.
  - Widen by the override's days.
  - Name = override `Name` if it isn't blank, otherwise the chosen name.
  - Hours mode and hours come from the override, otherwise `Default` and `[]`.
  - `Rank` = index in the engine's order.
- **Own `rule` holidays:**
  - Cache `RuleEvaluator.Evaluate(rule, 1 Jan y, 31 Dec y)` per `(rule, year)` and de-duplicate by `Start`.
  - `Invalid`/`Unsupported` give no dates (Debug log).
  - Name, hours and days come from the holiday; `Rank` = list index.
- **Own `regionHoliday` holidays:**
  - The referenced region's occurrences with that `Id`, of any type, ignoring the value's overrides.
  - Name = the holiday's own `Name`, `Id` = the referenced id.
  - Unknown region or id: no dates, nothing thrown.
- **Own fixed holidays:** `HolidayMatching.FixedOccurrences`.

- [ ] **Step 1: Write the failing tests.** Call `Resolve` with `languages = ["en"]` unless a test says otherwise.

```csharp
[Fact] public void Region_PublicHolidaysOn_OtherTypesOff()
// Schedule { Region "AU/VIC" }, 2026-12-18..2026-12-31:
// ids exactly [christmas-day, boxing-day, boxing-day-substitute]; no term-4-holidays.
[Fact] public void Override_SwitchesOff_EnablesAType_RenamesAndWidens()
// Overrides: boxing-day enabled false; term-4-holidays enabled true;
// christmas-day { DaysBefore 1, DaysAfter 2, Name "Xmas shutdown", HoursMode Closed }.
// Result: christmas-day 12-24..12-27 "Xmas shutdown" Closed; no boxing-day; boxing-day-substitute present;
// term-4-holidays 12-19..12-30.
[Fact] public void Override_ForARemovedId_IsKeptAndIgnored()             // override id "no-such-day" → same as no override; nothing thrown
[Fact] public void UnknownOrLowerCaseRegion()
// "XX/YY" → empty, no exception; "au/vic" → same ids as "AU/VIC"
[Fact] public void OwnRuleHoliday_EasterLongWeekend()
// Own { Name "Easter long weekend", Rule "easter -2 P4D", HoursMode Closed }, 2027 →
// one occurrence 2027-03-26..2027-03-29, Source Own, Id null
[Fact] public void OwnRuleHoliday_InvalidRule_NoDates_NoThrow()          // Rule "nonsense rule"
[Fact] public void OwnRegionHoliday_FromAnotherCountry()
// Value region "AU/VIC"; own { Name "Chinese New Year", RegionHoliday { "CN", "spring-festival" } }, 2027-02-01..02-28 →
// three occurrences 02-06, 02-07, 02-08, named "Chinese New Year", Source Own, Id "spring-festival"
[Fact] public void OwnRegionHoliday_MissingId_NoDates_KeepsOthers()     // { "CN", "gone" }
[Fact] public void Ordering_ByStart_OwnBeforeRegion_ThenRank()
[Fact] public void WideningAcrossYearEnd_IsFoundFromJanuary()
// christmas-day override DaysAfter 10, Resolve 2027-01-03..2027-01-03 → christmas-day 2026-12-25..2027-01-04
[Fact] public void Names_FollowTheLanguageList_ThenCountryLanguage()
// Value region "CN": languages ["en"] → "Spring Festival"; languages [] → the engine's own-language name (not "Spring Festival")
[Fact] public void Resolve_RecordsValueAndReferencedRegions()            // tracker.Regions contains "AU/VIC" and "CN"
[Fact] public void Cache_SecondCallDoesNotReEvaluate()                    // CN 2027 twice: RegionHolidaySource.EngineCalls (internal counter) goes 1 → 1
[Fact] public void Regions_IsATree()                                       // AU child AU/VIC named "Victoria", with no children
// HolidayNamesTests: Languages order and dedupe; Choose ignores case ("de-CH" asked, "de-ch" present); falls back.
// HolidayRegionTrackerTests: Record persists and reloads (new tracker, same folder); duplicate returns false; RegionAdded fires once.
```

- [ ] **Step 2: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter "FullyQualifiedName~Holidays"`. Expected: compile failure.
- [ ] **Step 3: Implement.** `RegionHolidaySource` takes `IHolidayCatalogProvider` and, from Task 6, the dates store. Only the rules branch is built here.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: the holiday calendar: region, rule and region-reference holidays (#91)`

### Task 6: `Source: Dates`, with fallback to rules

**Files:**
- Create: `OpenOrClosed/Holidays/HolidayDatesStore.cs`
- Modify: `OpenOrClosed/Holidays/RegionHolidaySource.cs`
- Test: `tests/OpenOrClosed.Tests/Holidays/HolidayDatesSourceTests.cs`

**Interfaces:**
- Consumes: `HolidayCacheDirectory.DatesPath`, `HolidaysSettings.Source`.
- Produces:
  - `internal sealed class HolidayDatesStore(HolidayCacheDirectory cache, ILogger<HolidayDatesStore> logger)`:
    - `DatesFile? Find(string regionPath)`: reads `dates/<path>.json` once and caches it until `Clear()`. A missing, corrupt or newer-schema file gives null; a corrupt or newer-schema one logs one Warning.
    - `void Clear()`.
  - `internal sealed record DatesFile(DateOnly From, DateOnly To, IReadOnlyList<DatesFileHoliday> Holidays)`.
  - `internal sealed record DatesFileHoliday(string Id, IReadOnlyDictionary<string, string> Names, DateOnly Start, DateOnly End, string Type, bool Substitute)`.
  - File shape: `{ schemaVersion, version, region, from, to, holidays: [{ id, name: {lang: text}, start, end, type, substitute }] }`.
- With `Source == Dates`, a year with `file.From.Year <= y <= file.To.Year` uses the file's holidays that overlap that year. Any other year, or a region with no file, uses the rules.
- The fallback name for a dates-file holiday is the rules catalogue's name for the same `(Id, Start)` when there is one, otherwise the first value in `Names`.

- [ ] **Step 1: Write the failing tests.** Write a dates file for `AU/VIC` covering 2026-01-01..2026-12-31. It holds one holiday `{ id christmas-day, name { en "From dates file" }, start/end 2026-12-25 }`, so its source is visible.

```csharp
[Fact] public void Dates_InsideWindow_UsesTheFile()       // Resolve AU/VIC 2026-12-20..2026-12-31 → only "From dates file"
[Fact] public void Dates_OutsideWindow_FallsBackToRules() // 2027-03-20..2027-03-31 → good-friday 2027-03-26 from rules
[Fact] public void Dates_NoFileForRegion_FallsBackToRules() // AU/NSW 2026-12-25 → "Christmas Day"
[Fact] public void Dates_NewerSchemaFile_Ignored()          // schemaVersion supported + 1 → rules
[Fact] public void Rules_IgnoresDatesFiles()                // same file, Source Rules → "Christmas Day"
```

- [ ] **Step 2: Run the tests to see them fail.** Expected: compile failure.
- [ ] **Step 3: Implement.** The region cache key gains the data source.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: use the registry's dates files when Source is Dates (#91)`

### Task 7: Background refresh from the registry

**Files:**
- Create: `OpenOrClosed/Holidays/HolidayRegistryRefresher.cs`, `OpenOrClosed/Holidays/HolidayRegistryRefreshService.cs`
- Test: `tests/OpenOrClosed.Tests/Holidays/HolidayRegistryRefresherTests.cs`, plus `TestDoubles/StubHttpMessageHandler.cs` (serves a dictionary of path → (status, body) and records requests)

**Interfaces:**
- Consumes: Tasks 1, 4, 5 and 6. The tracker's `Regions`, the provider's `Reload()` and the store's `Clear()`.
- Produces:
  - `internal sealed class HolidayRegistryRefresher(IHttpClientFactory http, HolidayCacheDirectory cache, HolidayRegionTracker tracker, IHolidayCatalogProvider catalog, HolidayDatesStore dates, IOptionsMonitor<HolidaysSettings> settings, ILogger<HolidayRegistryRefresher> logger)`.
    - `public const string HttpClientName = "OpenOrClosed.HolidayRegistry"`.
    - `public Task<int> RefreshAsync(CancellationToken ct)` returns the number of files written.
  - `internal sealed class HolidayRegistryRefreshService(HolidayRegistryRefresher refresher, HolidayRegionTracker tracker, IOptionsMonitor<HolidaysSettings> settings, TimeProvider time, ILogger<HolidayRegistryRefreshService> logger) : BackgroundService`:
    - first refresh 30 s after start, then every `RefreshInterval`;
    - `RegionAdded` triggers a refresh 30 s later, debounced;
    - every exception is caught and logged.

`RefreshAsync`:
1. `Offline` → return 0, with no request made.
2. GET `index.json`. Its `schemaVersion` above `EngineInfo.SupportedSchemaVersion` → one Warning per index `version` (remember the last version warned), then return 0.
3. Work out what's needed:
   - `rules/<CC>.json` for each country of a tracked region;
   - with `Source == Dates`, also `dates/<path>.json` for each tracked region.
4. Fetch a needed file when it's missing from the cache, or when its cached `version` differs from the index's.
   - Check each fetched file's `schemaVersion`. A newer one is skipped with one Warning per version, and the old copy is kept.
   - A 404 for a dates file is skipped quietly.
   - Write with `WriteAtomic`.
5. Write `index.json` last.
6. If anything was written: `catalog.Reload()` and `dates.Clear()`.

Network or IO failures:
- an `HttpRequestException`, a timeout, a non-success status other than a dates-file 404, or an `IOException`/`UnauthorizedAccessException` on write;
- each logs one Warning naming the URL or path and ends that refresh;
- files already written stay.

- [ ] **Step 1: Write the failing tests.** Use the stub handler with base `https://registry.test/`. Index version `2026.12.20.1`. Tracked regions `AU/VIC` and `CN`.

```csharp
[Fact] public async Task Offline_MakesNoRequests()
[Fact] public async Task FirstRefresh_FetchesRulesForTrackedCountries_AndTheIndex()
// requests: index.json, rules/AU.json, rules/CN.json; files exist; returns 3; provider Generation went up
[Fact] public async Task SameVersion_SecondRefreshFetchesOnlyTheIndex()
[Fact] public async Task NewTrackedRegion_IsFetchedWithoutAVersionChange()   // track "DE/BY" after the first run → rules/DE.json fetched
[Fact] public async Task DatesSource_AlsoFetchesDatesFiles_404Skipped()      // dates/AU/VIC.json 200, dates/CN.json 404 → no warning
[Fact] public async Task NewerSchemaIndex_WarnsOncePerVersion_KeepsCache()
[Fact] public async Task NewerSchemaRuleFile_KeepsThePreviousCopy()
[Fact] public async Task NetworkFailure_LogsAndKeepsCache()                  // handler throws HttpRequestException
[Fact] public async Task ReadOnlyCache_LogsAndDoesNotThrow()                 // cache root is a path under a file (so Directory.Create fails)
[Fact] public async Task IndexIsWrittenLast_SoAFailedRunRetries()            // rules/CN.json → 500: index.json not written; next run refetches CN
```

- [ ] **Step 2: Run the tests to see them fail.** `dotnet test tests/OpenOrClosed.Tests --filter FullyQualifiedName~HolidayRegistryRefresherTests`. Expected: compile failure.
- [ ] **Step 3: Implement both classes.** Keep the service loop thin. Its logic lives in the refresher; the service isn't unit-tested beyond Task 8's composition test.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: refresh rule and dates files from the registry in the background (#91)`

### Task 8: Converter, Delivery API and composition

**Files:**
- Modify: `OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs`
- Create: `OpenOrClosed/Holidays/HolidaysComposer.cs` (`public sealed class HolidaysComposer : IComposer`) and `OpenOrClosed/Holidays/HolidaysBuilderExtensions.cs`
- Test: `tests/OpenOrClosed.Tests/DeliveryApi/HolidaysDeliveryApiTests.cs` (add tests), `tests/OpenOrClosed.Tests/Holidays/HolidaysCompositionTests.cs`

**Interfaces:**
- Consumes: `IHolidayCalendar` (Task 5), `HolidayMatching` (Task 3).
- Produces:
  - `public static IUmbracoBuilder AddOpenOrClosedHolidays(this IUmbracoBuilder builder)`. It calls `internal static IServiceCollection AddOpenOrClosedHolidayServices(this IServiceCollection services, IConfiguration config)`, which registers:
    - `HolidaysSettings` bound to `SectionName`;
    - `HolidayCacheDirectory`, at `IHostingEnvironment.MapPathContentRoot(Constants.SystemDirectories.Data)` + `OpenOrClosed/Holidays`;
    - `IHolidayCatalogProvider`, `HolidayDatesStore`, `RegionHolidaySource`, `HolidayRegionTracker` and `IHolidayCalendar`, all singletons;
    - the named `HttpClient` (30 s timeout), `HolidayRegistryRefresher`, `TimeProvider.System` (`TryAdd`), and the hosted `HolidayRegistryRefreshService`.
  - `HolidaysConverter` constructors: the existing `HolidaysConverter(ILogger<HolidaysConverter>? logger = null)` stays, plus `[ActivatorUtilitiesConstructor] public HolidaysConverter(ILogger<HolidaysConverter>? logger, IHolidayCalendar? calendar, IVariationContextAccessor? variationContextAccessor, IDefaultCultureAccessor? defaultCultureAccessor)`.
  - `internal static HolidaySchedule Project(HolidaySchedule? stored, bool removeExpired, DateOnly today, string? timeZone = null, IHolidayCalendar? calendar = null, IReadOnlyList<string>? languages = null)`. Existing callers keep compiling. It:
    - copies the new fields: `Region`, `RegionHolidays`, and each holiday's `Rule`, `RegionHoliday`, `DaysBefore` and `DaysAfter`;
    - expires only fixed, non-repeating holidays; rule and `regionHoliday` holidays never expire;
    - with a calendar, resolves the projected schedule (own holidays in their projected order) once, for 1 January last year to 31 December next year;
    - sets `Resolved` to the entries that aren't `IsFixed`;
    - sets `Upcoming` to the enabled entries with `End >= today` and `Start <= today + 365`, ordered by start;
    - without a calendar, leaves `Resolved` and `Upcoming` empty.
  - Languages come from `HolidayNames.Languages(variationContext?.Culture, defaultCulture)`.

- [ ] **Step 1: Write the failing tests.** Build the calendar from Task 5's fixture. Use zone `Australia/Melbourne` and today 2026-12-20.

```csharp
[Fact] public void Project_ResolvesRegionHolidays_IntoUpcomingAndResolved()
// stored { region "AU/VIC" } → Upcoming starts with christmas-day 2026-12-25, boxing-day 12-26, boxing-day-substitute 12-28, …;
// every Upcoming End >= 2026-12-20 and Start <= 2027-12-20; Resolved non-empty; no Upcoming entry has Id "term-4-holidays" (school, off by default)
[Fact] public void IsOpenAt_IsClosedOnTheSubstituteDay_InMelbourne()
// weekly Mon–Sun 09:00–17:00 (TimeZone "Australia/Melbourne"); projected schedule:
// IsOpenAt(2026-12-28T10:00+11:00) false, OpeningHoursOn(2026-12-28).RegionHolidayId "boxing-day-substitute", HolidaySource Region;
// with override boxing-day-substitute enabled false → IsOpenAt true
[Fact] public void Project_KeepsRuleAndReferenceHolidays_WhenRemovingExpired()
// own { rule "easter -2 P4D", Start 2000-01-01, End 2000-01-01 } survives removeExpired; Upcoming has 2027-03-26..29
[Fact] public void Project_WithoutCalendar_BehavesAsBefore()   // existing fixtures: Upcoming empty, Resolved empty, Holidays unchanged
[Fact] public void DeliveryApiJson_HasRegionAndUpcoming_InCamelCase()
// JsonSerializer.Serialize(projected) contains "\"region\":\"AU/VIC\"", "\"upcoming\":[", "\"source\":\"region\"", "\"id\":\"christmas-day\""
[Fact] public void ConvertIntermediate_UsesTheRequestCultureThenDefault()
// IVariationContextAccessor culture "de-DE", default culture "en-US", region "AU/VIC" →
// christmas-day name from "de" if the data has it, else "en"; assert it equals HolidayNames.Choose over the same map
// HolidaysCompositionTests:
[Fact] public void Services_Resolve_AndConverterGetsTheCalendar()
// ServiceCollection + AddLogging + AddOpenOrClosedHolidayServices(config) + a substitute IHostingEnvironment (MapPathContentRoot → temp)
// → IHolidayCalendar resolves; ActivatorUtilities.CreateInstance<HolidaysConverter>(provider) projects AU/VIC with a non-empty Upcoming
[Fact] public void Composer_IsDiscoverable() // typeof(HolidaysComposer) implements IComposer and is public
```

- [ ] **Step 2: Run the tests to see them fail.** Expected: compile failure.
- [ ] **Step 3: Implement.** `ProjectInZone` passes the calendar and languages. Keep the existing XML remarks about the intermediate cache, and add a sentence: resolution happens here, never in `ConvertSourceToIntermediate`.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: resolve region and rule holidays in the converter and the Delivery API (#91)`

### Task 9: Management API endpoints

**Files:**
- Create: `OpenOrClosed/Controllers/HolidaysController.cs`, `OpenOrClosed/Controllers/HolidayPreviewModels.cs`
- Test: `tests/OpenOrClosed.Tests/Controllers/HolidaysControllerTests.cs`

**Interfaces:**
- Consumes: `IHolidayCalendar`, `HolidayNames`, `RuleEvaluator`, and Umbraco's `IBackOfficeSecurityAccessor` (current user `Language`, for example `en-US`).
- Produces: `public sealed class HolidaysController(IHolidayCalendar calendar, IBackOfficeSecurityAccessor security, TimeProvider time) : ManagementApiControllerBase`. It carries `[VersionedApiBackOfficeRoute("open-or-closed/holidays")]`, `[ApiExplorerSettings(GroupName = "Open or Closed")]` and `[Authorize(Policy = AuthorizationPolicies.BackOfficeAccess)]`.
  - `GET regions` → `200 IReadOnlyList<HolidayRegion>`.
  - `GET regions/{**path}?from=&to=` → `200 IReadOnlyList<RegionHolidayOccurrence>`.
    - `from` defaults to 1 January this year; `to` defaults to 31 December next year.
    - `to < from`, or more than 3,660 days → 400.
    - An unknown path → 404.
    - The path is decoded, so `AU%2FVIC` works.
  - `POST preview` with `HolidayPreviewRequest`:
    - fields: `string? Rule`, `RegionHolidayReference? RegionHoliday`, `int DaysBefore`, `int DaysAfter`, `int Years = 1`, `DateOnly? From`;
    - returns `200 HolidayPreviewResponse`: `string Status` (`"ok"`, `"unsupported"`, `"invalid"` or `"missing"`), `string? Reason`, and `IReadOnlyList<HolidayPreviewOccurrence> Occurrences`;
    - `public sealed record HolidayPreviewOccurrence(DateOnly Start, DateOnly End)` carries its own `[JsonPropertyName("start")]`/`("end")`. Don't return the engine's `DateRange`: its names aren't attributed;
    - exactly one of `Rule`/`RegionHoliday` is required, else 400; `Years` must be 1–10, else 400.
    - A rule is checked with `RuleEvaluator.Evaluate` first, to get its status and reason. A region holiday reports `"missing"` when the region is unknown, or when the id has no occurrence in `[From, From + max(Years, 5) years)`.
    - Occurrences come from `calendar.Resolve` over a one-holiday schedule, widened, in `[From, From + Years years)`.
  - Every JSON name is in camel case.

- [ ] **Step 1: Write the failing tests.** Construct the controller directly, with the Task 5 calendar, a substitute `IBackOfficeSecurityAccessor` whose user's `Language` is `en-US`, and a fixed `TimeProvider` at 2026-12-20.

```csharp
[Fact] public void Regions_ReturnsTheTree()                         // contains AU with child AU/VIC "Victoria"
[Fact] public void RegionHolidays_DefaultWindow()                   // AU/VIC: includes christmas-day 2026-12-25 and term-4-holidays (all types, type "school")
[Fact] public void RegionHolidays_EncodedPath_Works()               // "AU%2FVIC" → same as "AU/VIC"
[Fact] public void RegionHolidays_Unknown_404()
[Fact] public void RegionHolidays_BadWindow_400()                   // to < from; 50 years
[Fact] public void Preview_Rule_WidenedOccurrences()                // "easter -2 P4D", DaysAfter 1, From 2027-01-01, Years 1 → [2027-03-26..2027-03-30]
[Fact] public void Preview_InvalidRule_ReportsReason()               // "nonsense rule" → Status "invalid", Reason "Cannot parse 'nonsense rule'"
[Fact] public void Preview_RegionHoliday()                          // { CN, spring-festival }, From 2027-01-01 → 3 occurrences from 2027-02-06
[Fact] public void Preview_RegionHoliday_Missing()                  // { CN, gone } → "missing"; { XX, a } → "missing"
[Fact] public void Preview_BothOrNeither_400()
[Fact] public void Preview_Years_OutOfRange_400()                   // 0 and 11
```

- [ ] **Step 2: Run the tests to see them fail.** Expected: compile failure.
- [ ] **Step 3: Implement.** Use problem details for 400 and 404 (`ValidationProblem`/`NotFound` with a title). This controller needs no OpenAPI document of its own; step 3 decides how the client is generated.
- [ ] **Step 4: Run both test projects to see them pass.**
- [ ] **Step 5: Commit.** `feat: Management API endpoints for regions, region holidays and preview (#91)`

### Task 10: Smoke run, ignore the cache folder, final check

**Files:**
- Modify: `.gitignore` (add `**/umbraco/Data/OpenOrClosed/`)

- [ ] **Step 1: Ignore the cache folder.** Add the line. `git check-ignore -v OpenOrClosed.TestSite.V19/umbraco/Data/OpenOrClosed/Holidays/index.json` must print the rule.
- [ ] **Step 2: Build everything in Release.** Run `dotnet build OpenOrClosed.slnx -c Release`, then `dotnet test tests/OpenOrClosed.Tests -c Release` and `dotnet test tests/OpenOrClosed.Tests.V17 -c Release`. Expected: 0 warnings from the new code, and all tests pass.
- [ ] **Step 3: Smoke-run the 19 test site.**
  - Start `OpenOrClosed.TestSite.V19` in the background. It's at https://localhost:44379.
  - Within 60 s, the log shows the refresher running, and `OpenOrClosed.TestSite.V19/umbraco/Data/OpenOrClosed/Holidays/index.json` exists. Tracking starts empty, so no rule files appear unless a value has a region.
  - Without a backoffice cookie, `GET /umbraco/management/api/v1/open-or-closed/holidays/regions` returns 401, which proves the route and the authorisation.
  - Stop only the process you started.
  - Then `git checkout -- OpenOrClosed.TestSite.V19/appsettings.json`, which undoes Umbraco 19's generated `Imaging:HMACSecretKey`, and check that `git status` shows only intended changes. Don't commit the test site's `Umbraco.sqlite.db`.
- [ ] **Step 4: Commit.** `chore: ignore the holiday registry cache folder (#91)`
