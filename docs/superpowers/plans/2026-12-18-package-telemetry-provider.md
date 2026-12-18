# OpenOrClosed package telemetry provider Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** OpenOrClosed reports which of its features a site uses, through the shared sender `YourITGroup.PackageTelemetry`, to the receiver.

**Architecture:** A small `HolidayUsage` recorder is filled by the Holidays converter as it reads stored values, the way `HolidayRegionTracker` already records regions. An `OpenOrClosedTelemetryProvider` reads data types, `HolidaysSettings`, the recorder and the region tracker, and is registered with `builder.AddPackageTelemetry<…>()` in a new composer. Everything is shared source, so both flavours (17/18 on `net10.0`, 19 on `net11.0`) get it.

**Tech Stack:** C# / Umbraco 17–19, `YourITGroup.PackageTelemetry` 1.0.0-preview.1, xUnit + FluentAssertions + NSubstitute (existing test projects, both flavours).

**Spec:** `/Users/gandalf/Source/PackageTelemetry/docs/superpowers/specs/2026-12-16-package-telemetry-design.md` (Azure DevOps repo, `main`), sections "First user: OpenOrClosed", "Testing" and "Sender". The sender's API is in `/Users/gandalf/Source/GitHub/PackageTelemetry` (branch `feature/sender-v1`, 8c2900c).

## Global Constraints

- Branch `feature/package-telemetry`, cut from `feature/91-holiday-rules-server` (PR #101). Its PR targets `master` after #101 merges.
- **Never personal or identifying data:** no content, names, URLs, domains. Never send the registry URL itself, nor a state or region below the country.
- `GetFeaturesAsync` must be cheap: no content scans. It reads data types, settings, and state the package already keeps.
- Feature keys: `^[a-z][a-z0-9]*(\.[a-zA-Z0-9]+)*$`, at most 64 characters, at most 50 per package. Values: `true`/`false`, a whole number 0 to 1,000,000, a string of up to 100 characters, or a list of up to 100 such strings.
- A key keeps its meaning and its type for good.
- Recording in the converter must never break a page, and goes in `ConvertSourceToIntermediate` (cached per element, not date-dependent), never in the per-request projection.
- The package id is `OpenOrClosed`.
- No version bump in this plan: #101's `19.1.0-preview.1` / `17.6.0-preview.1` is unreleased, so this ships in the same preview or the next, decided at release.
- Until the sender is on nuget.org, build against a local feed (below); nothing about the local feed is committed.
- Commands: `export PATH=/usr/local/share/dotnet:$PATH DOTNET_ROOT=/usr/local/share/dotnet RestoreAdditionalProjectSources=$PT_FEED`, where `$PT_FEED` is the feed made below. Don't set `DOTNET_ROLL_FORWARD`.
- Never commit `OpenOrClosed.TestSite/umbraco/Data/Umbraco.sqlite.db`, or any test-site appsettings holding a generated `Imaging:HMACSecretKey`.

### The local feed (before Task 3)

The sender preview isn't published yet. Pack it, with a version that sorts above the real `1.0.0-preview.1` so the real one wins once it exists and the two never share a cache entry:

```bash
cd /Users/gandalf/Source/GitHub/PackageTelemetry   # feature/sender-v1
PT_FEED=<scratch dir>/pt-feed
dotnet pack src/YourITGroup.PackageTelemetry.Contract -c Release -p:Version=1.0.0-preview.1.local -o $PT_FEED
dotnet pack src/YourITGroup.PackageTelemetry -c Release -p:Version=1.0.0-preview.1.local -o $PT_FEED
```

MSBuild reads the `RestoreAdditionalProjectSources` environment variable as a property, so restore finds the feed with no repo change. Restore warns NU1603 (the lower bound `1.0.0-preview.1` isn't found exactly); that is expected locally and gone once the real preview is published.

## Review Focus

1. **Data type configuration arriving as `JsonElement`, numbers or `"1"` strings** — a site upgraded over the years stores settings in every shape; a zone or default region must still count. (Task 3 test `Configuration_values_stored_as_json_elements_count`.)
2. **More than 100 countries in use** — a list over 100 items is dropped whole by the sender; the provider must cap it. (Task 3 test `Countries_are_capped_at_100`.)
3. **A stored Holidays value with null lists or null entries** (`"holidays": null`, `[null]`) — recording must not throw, and the page must still render. (Task 2 test `Null_lists_and_entries_are_ignored`.)
4. **Many requests converting at once** — the recorder is shared by every request thread. (Task 2 test `Concurrent_records_keep_every_flag`.)
5. **An explicit "no region" (`"region": ""`) on a data type with a default region** — the converter keeps `""` as "none", so it must not count as using regions. (Task 2 test `An_explicit_empty_region_is_not_a_region_even_with_a_default`.)

---

### Task 1: Classify a rule into the editor's kinds

**Files:**
- Create: `OpenOrClosed/Holidays/RuleKinds.cs`
- Test: `tests/OpenOrClosed.Tests/Holidays/RuleKindsTests.cs`

**Interfaces:**
- Produces: `internal static class RuleKinds` with `const string Date = "date", Easter = "easter", Weekday = "weekday", EveryWeeks = "everyWeeks", Custom = "custom"`, `static IReadOnlyList<string> All` (in that order) and `static string Of(string rule)`.

The kinds are the editor's, from `OpenOrClosed/Client/src/holidays/rule.ts` (`parseRule`, lines ~100–160): a rule the dialog can show gets its kind, anything else is `custom`. Port the five regexes and their extra checks (a known weekday name; a month name capitalised exactly; `last` only with `every month`; `before MM-01` with a valid month). Skip the client's build-and-compare round trip: telemetry needs the kind, not a guarantee the dialog rebuilds the same text.

- [ ] **Step 1: Write the failing tests**

```csharp
public class RuleKindsTests
{
    public static TheoryData<string, string> ContractRules() { /* every { model.kind, rule } in Holidays/rule-contract.json, read as RuleContractTests does */ }

    [Theory, MemberData(nameof(ContractRules))]
    public void Every_rule_the_editor_writes_gets_the_editors_kind(string rule, string kind) => RuleKinds.Of(rule).Should().Be(kind);

    [Theory]
    [InlineData("last sunday in every month", "weekday")]
    [InlineData("  easter  ", "easter")]
    [InlineData("1st monday in june", "custom")]       // lower-case month
    [InlineData("last monday in June", "custom")]      // last needs "every month"
    [InlineData("funday before 06-01", "custom")]
    [InlineData("easter -2 P4D", "custom")]
    [InlineData("12-25 P2D", "custom")]
    [InlineData("", "custom")]
    public void Anything_else_is_custom_or_its_kind(string rule, string kind) => RuleKinds.Of(rule).Should().Be(kind);

    [Fact]
    public void All_lists_the_kinds_in_the_editors_order() =>
        RuleKinds.All.Should().Equal("date", "easter", "weekday", "everyWeeks", "custom");
}
```

- [ ] **Step 2: Run, expect a compile failure (`RuleKinds` missing)**

Run: `dotnet test tests/OpenOrClosed.Tests --filter RuleKindsTests`

- [ ] **Step 3: Implement `RuleKinds`** with `[GeneratedRegex]` patterns (anchored with `\z`, not `$`), trimming the rule first.

- [ ] **Step 4: Run `dotnet test tests/OpenOrClosed.Tests --filter RuleKindsTests`, expect PASS**

- [ ] **Step 5: Commit** `feat(telemetry): classify holiday rules into the editor's kinds`

### Task 2: Record holiday feature use from the converter

**Files:**
- Create: `OpenOrClosed/Holidays/HolidayUsage.cs`
- Modify: `OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs` (constructor, `ConvertSourceToIntermediate`)
- Modify: `OpenOrClosed/Holidays/HolidaysBuilderExtensions.cs` (`AddOpenOrClosedHolidayServices`: `services.AddSingleton<HolidayUsage>()`)
- Test: `tests/OpenOrClosed.Tests/Holidays/HolidayUsageTests.cs`, `tests/OpenOrClosed.Tests/Holidays/HolidaysCompositionTests.cs`

**Interfaces:**
- Consumes: `RuleKinds.Of`, `RuleKinds.All` (Task 1).
- Produces: `public sealed class HolidayUsage` (public because the public converter constructor takes it; its members are internal) with `internal void Record(HolidaySchedule? stored, string? defaultRegion)` and `internal HolidayUsageSnapshot Snapshot()`; `internal sealed record HolidayUsageSnapshot(bool Regions, bool Overrides, bool RegionReferences, bool ExtraDays, IReadOnlyList<string> RuleKinds)`. Flags only ever go from false to true, for the life of the application.

What each flag means, for one stored value:
- `Regions`: its effective region is non-blank: `stored.Region` when not null (so `""` means none), otherwise `defaultRegion`.
- `Overrides`: `RegionHolidays` has an entry.
- `RegionReferences`: a holiday has `RegionHoliday`.
- `ExtraDays`: a holiday or an override has `DaysBefore` or `DaysAfter` above 0.
- `RuleKinds`: `RuleKinds.Of(rule)` of each holiday with a non-blank `Rule` and no `RegionHoliday`; the snapshot lists the kinds seen, in `RuleKinds.All` order.

- [ ] **Step 1: Write the failing tests** in `HolidayUsageTests`: `Nothing_recorded_snapshot_is_all_false_and_no_kinds`; `A_region_of_its_own_counts`; `A_data_type_default_region_counts_for_a_value_without_one`; `An_explicit_empty_region_is_not_a_region_even_with_a_default`; `Overrides_references_and_extra_days_are_seen` (one value each, and extra days on an override only); `Rule_kinds_are_listed_in_the_editors_order` (record `everyWeeks`, then `easter`, then `easter` again → `["easter","everyWeeks"]`); `A_reference_with_a_rule_counts_as_a_reference_only`; `Null_lists_and_entries_are_ignored` (deserialise `{"holidays":null,"regionHolidays":[null]}` and `{"holidays":[null]}` with `StoredValueJson`, record both and `null`; no throw, all false); `Concurrent_records_keep_every_flag` (`Parallel.For` 0–999 recording values that each set one of the four flags or one kind; every flag true, all five kinds listed).

  In `HolidaysCompositionTests`, `The_converter_records_what_it_reads`: resolve `HolidayUsage` from `Services()`, create the converter with `ActivatorUtilities`, call `ConvertSourceToIntermediate` with `PropertyTypeStub.For(HolidaysPropertyEditor.EditorAlias, new() { ["defaultRegion"] = "AU" })` and source `{"holidays":[{"name":"x","rule":"easter"}]}`; the snapshot has `Regions` true and `RuleKinds` `["easter"]`.

- [ ] **Step 2: Run `dotnet test tests/OpenOrClosed.Tests --filter "HolidayUsageTests|HolidaysCompositionTests"`, expect compile failure, then (after a stub `Record` that does nothing) assertion failures.**

- [ ] **Step 3: Implement.** `HolidayUsage` keeps its state behind a `Lock` (as `HolidayRegionTracker` does). The converter's `[ActivatorUtilitiesConstructor]` constructor gains a trailing optional `HolidayUsage? usage = null`; `ConvertSourceToIntermediate` records the deserialised value with `DataTypeConfig.Text(propertyType, PreValues.DefaultRegion)`, inside `try`/`catch (Exception)` that logs at Debug and carries on, so recording can never fail a conversion.

- [ ] **Step 4: Run the filter again, then the whole of `tests/OpenOrClosed.Tests` and `tests/OpenOrClosed.Tests.V17`, expect PASS.**

- [ ] **Step 5: Commit** `feat(telemetry): record which holiday features values use`

### Task 3: The provider, registered with the shared sender

**Files:**
- Modify: `OpenOrClosed/OpenOrClosed.props` (add `<PackageReference Include="YourITGroup.PackageTelemetry" Version="[1.0.0-preview.1,2.0.0)" />` with a comment: what it is, link to its README)
- Modify: `OpenOrClosed/PropertyValueConverters/DataTypeConfig.cs` (add `internal static string? Text(IDictionary<string, object>? configuration, string alias)`; the existing `Text(IPublishedPropertyType, string)` calls it)
- Create: `OpenOrClosed/Telemetry/OpenOrClosedTelemetryProvider.cs`, `OpenOrClosed/Telemetry/TelemetryComposer.cs`
- Test: `tests/OpenOrClosed.Tests/Telemetry/OpenOrClosedTelemetryProviderTests.cs`, `tests/OpenOrClosed.Tests/PropertyValueConverters/DataTypeConfigTests.cs`

**Interfaces:**
- Consumes: `HolidayUsage.Snapshot()` (Task 2), `HolidayRegionTracker.Regions`, `IOptionsMonitor<HolidaysSettings>`, `IDataTypeService.GetByEditorAliasAsync(string[])` (same on 17.0 and 19.0), `IDataType.EditorAlias` / `ConfigurationData`.
- Produces: `internal sealed class OpenOrClosedTelemetryProvider(IDataTypeService dataTypes, IOptionsMonitor<HolidaysSettings> holidays, HolidayUsage usage, HolidayRegionTracker regions) : IPackageTelemetryProvider`; `public sealed class TelemetryComposer : IComposer` whose `Compose` is `builder.AddPackageTelemetry<OpenOrClosedTelemetryProvider>()`.

`PackageId` is `"OpenOrClosed"`. `PackageVersion` is the assembly's `AssemblyInformationalVersion` up to any `+`. `GetFeaturesAsync` makes one `GetByEditorAliasAsync` call with the five editor aliases and returns, in this order:

| Key | Value | Level |
|---|---|---|
| `editors.standardHours`, `editors.specialHours`, `editors.weeklyHours`, `editors.holidays`, `editors.timeZone` | count of data types with that editor alias (0 included) | Basic |
| `timeZones.configured` | any of those data types has a non-blank `timeZone` or `timeZoneProperty` setting | Basic |
| `holidays.source` | `Source.ToString()`: `Rules` or `Dates` | Basic |
| `holidays.customRegistry` | `RegistryBase` differs from `new HolidaysSettings().RegistryBase` | Basic |
| `holidays.defaultRegion` | count of Holidays data types with a non-blank `defaultRegion` | Basic |
| `holidays.regions`, `holidays.overrides`, `holidays.regionReferences`, `holidays.extraDays` | the `HolidayUsage` flags | Basic |
| `holidays.ruleKinds` | the `HolidayUsage` kinds | Basic |
| `holidays.countries` | the region tracker's regions cut to the part before the first `/`, distinct, ordinal-sorted, first 100 | Detailed |

- [ ] **Step 0: Make the local feed** (Global Constraints) and export `RestoreAdditionalProjectSources`; add the package reference; `dotnet build OpenOrClosed.slnx` succeeds with only NU1603.

- [ ] **Step 1: Write the failing tests.** Data types are NSubstitute `IDataType`s with `EditorAlias` and `ConfigurationData`; settings via the existing `TestOptionsMonitor`; a real `HolidayUsage`; a real `HolidayRegionTracker` over `TempCacheDirectory`.

  - `Reports_the_packages_id_and_a_plain_version` (`"OpenOrClosed"`, no `+`).
  - `With_nothing_configured_every_key_is_sent_with_its_zero_value` — the exact list: 5 × `0`, `false`, `"Rules"`, `false`, `0`, 4 × `false`, `[]`, `[]`, with the levels from the table, in the table's order.
  - `Counts_data_types_per_editor` (2 Standard Hours, 1 Holidays → those counts).
  - `A_zone_or_zone_property_on_any_data_type_counts_as_time_zones_configured` (one each, and blank `" "` doesn't).
  - `Configuration_values_stored_as_json_elements_count` (`defaultRegion` and `timeZone` as `JsonSerializer.SerializeToElement("AU")`).
  - `Reports_the_source_and_whether_the_registry_is_custom_never_the_url` (`Dates` + `https://example.org/fork` → `"Dates"`, `true`; `https://youritgroup.github.io/HolidayRules` without the slash → `false`; no feature value contains `example.org`).
  - `Reports_what_the_converter_recorded` (record values setting each flag and two kinds → the four `true`s and the kinds).
  - `Countries_are_the_country_part_only_and_detailed` (`AU/VIC`, `AU`, `CN`, `nz/auk` → `["AU","CN","NZ"]`, level Detailed, and no value contains `VIC`).
  - `Countries_are_capped_at_100` (150 regions → 100).
  - `Every_feature_passes_the_contract` (with everything set, each key passes `ContractValidation.ValidateKey` and each value `ValidateValue`, and there are at most 50).
  - `The_composer_is_discoverable_and_the_provider_resolves` (`TelemetryComposer` is public and an `IComposer`; `ActivatorUtilities.CreateInstance<OpenOrClosedTelemetryProvider>` over the holiday services plus a substitute `IDataTypeService` succeeds).
  - In `DataTypeConfigTests`, `Text_reads_a_configuration_dictionary` (string, `JsonElement` string, blank, missing, a number → null).

- [ ] **Step 2: Run `dotnet test tests/OpenOrClosed.Tests --filter "OpenOrClosedTelemetryProviderTests|DataTypeConfigTests"`, expect compile failure, then assertion failures against a provider returning `[]`.**

- [ ] **Step 3: Implement the provider, the composer and the `DataTypeConfig` overload.**

- [ ] **Step 4: Run both test projects, expect PASS:** `dotnet test tests/OpenOrClosed.Tests && dotnet test tests/OpenOrClosed.Tests.V17`. Then `dotnet build OpenOrClosed.Release.slnx -c Release` with no new warnings beyond NU1603.

- [ ] **Step 5: Commit** `feat(telemetry): report OpenOrClosed's feature use through YourITGroup.PackageTelemetry`

### Task 4: Docs, and the end-to-end check

**Files:**
- Modify: `README.md` (new `## Telemetry` section before `## Change Log`; a bullet in the `19.1.0-preview.1 and 17.6.0-preview.1` change log)
- Modify: `README.nuget.md` (a short `## Telemetry` section before `## Change Log` linking to the README section)

- [ ] **Step 1: Write the README section.** What is sent and why, in two sentences; that it follows **Settings › Telemetry data** and can be switched off with `PackageTelemetry:Packages:OpenOrClosed:Disabled` or `PackageTelemetry:Disabled`; that **Settings › Package telemetry** shows the exact JSON; the table of keys (key, what it means, level) from Task 3, saying the converter-recorded keys cover values read since the site started, and that countries never include a state or region; a link to https://github.com/YourITGroup/PackageTelemetry#readme for the payload, the levels and the retention period.

- [ ] **Step 2: End-to-end check, by hand** (spec › Testing › Manual):
  1. Start the receiver's test host (`/Users/gandalf/Source/PackageTelemetry`, launch profile `Umbraco.Web.UI`, https://localhost:44367; `OpenOrClosed` is registered there).
  2. Run `OpenOrClosed.TestSite` (18) and `OpenOrClosed.TestSite.V19` (19), each with environment variables `PackageTelemetry__SendInDevelopment=true`, `PackageTelemetry__Endpoint=https://localhost:44367/package-telemetry/v1/report`, `PackageTelemetry__FirstRunDelay=00:00:30`. Nothing goes into their appsettings.
  3. Open a page with a Holidays property on each, so the converter records.
  4. On each site, **Settings › Package telemetry** shows an `OpenOrClosed` package with the keys above; after the first send it shows `HTTP 202`.
  5. On the receiver: the stored row's features equal the dashboard's JSON; **Features** lists the keys; the site's countries are country codes only.
  Expected: both sites stored, no errors in either site's log. Record what was checked in the PR description.

- [ ] **Step 3: Run both test projects and the client tests once more** (`npm test` in `OpenOrClosed/Client`), expect PASS.

- [ ] **Step 4: Commit** `docs: OpenOrClosed's telemetry, what it sends and how to switch it off`
