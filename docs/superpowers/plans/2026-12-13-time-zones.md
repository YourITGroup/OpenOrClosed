# Time Zones for the Hours Editors — Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Let a developer give any of the four hours data types a time zone, either fixed on the data type or read from another property on the same element. The zone fixes "today", and the converted values and the Delivery API report it, together with offset-carrying times.

**Architecture:**
- **Server:** one resolver (`HoursTimeZone.Resolve`) reads the zone from configuration or a sibling property at conversion time. Two helpers on `HoursDate` turn a zone into "today" and wall-clock times into instants. Each converter passes the resolved zone into its existing `internal static` projection.
- **Client:** one controller observes the property dataset, the same way Our.Umbraco.GMaps' property mapping does, and produces the effective zone. One element renders it as a line above each editor. One `todayIn` helper replaces the three browser-today functions.
- **New editor:** the package ships a small Time Zone property editor whose value is a plain IANA id string.

**Tech Stack:**
- Server: .NET 10, Umbraco 17, System.Text.Json; tests in xUnit, FluentAssertions and NSubstitute.
- Client: TypeScript, Lit, `@umbraco-cms/backoffice` 17; tests in Vitest 3 with a `unit` project (node) and a `component` project (happy-dom).

**Spec:** `docs/superpowers/specs/2026-12-13-time-zones-design.md`. Read it before Task 1, in particular:
- *What the code does today*: Standard Hours already writes the server's offset.
- *Output: additive only* and *Per editor*.
- *Editor (all four)*.
- *Decisions*.

**Prior state:**
- This work depends on PR #98 (`fix/special-hours-sort-and-legacy-values`). That PR adds the component-test project (`src/test/mount.ts`, `src/test/component-setup.ts`) and changes `SpecialHoursConverter.AnchorToDates` (dateless entries dropped, date ordering).
- Branch from it:

  ```bash
  git switch -c feature/93-time-zones fix/special-hours-sort-and-legacy-values
  git cherry-pick 257018c 321867a   # the spec
  ```

  Then commit this plan to the same branch. Once #98 merges, rebase onto `master`.

## Global Constraints

- **Without a zone configured, every output is byte-identical to today's**, including Standard Hours' server offset (`Kind = Local`). Every task that touches a converter keeps the existing Delivery API tests passing unchanged.
- **With a zone,** `opensAt` / `closesAt` are wall-clock times with `Kind = Unspecified` (no offset) in both Standard and Special Hours. The instant is in `opensAtOffset` / `closesAtOffset`.
- **New output members are `null` when no zone resolves.** No `GetPropertyValueType` changes and no cache-level changes: Standard, Special and Holidays stay at `None`, Weekly stays at `Element`.
- **`ConvertSourceToIntermediate` stays pure deserialisation.** Zone resolution happens only in `ConvertIntermediateToObject` and `ConvertIntermediateToDeliveryApiObject`.
- **Converters never throw over a zone.** An unknown id falls back and is logged once per id. A missing alias is never logged.
- **The zone property is read invariant** (culture `""`). A property that varies by culture counts as empty.
- **Resolution order:** the `timeZoneProperty` value, if usable, then the `timeZone` setting, then no zone.
- **Data type setting aliases** are exactly `timeZone` and `timeZoneProperty`. The new editor alias is exactly `OpenOrClosed.TimeZone` and its UI is `OpenOrClosed.PropertyEditorUi.TimeZone`.
- **Daylight-saving rule:** a wall-clock time in a spring-forward gap moves forward by the gap. An ambiguous (fall-back) time takes the earlier instant, which is the daylight offset.
- **No hard casts on configuration values.** Read through `DataTypeConfig`.
- **Commands:**
  - .NET tests from the repo root: `dotnet test tests/OpenOrClosed.Tests`.
  - Client from `OpenOrClosed/Client/`: tests with `npm test`; type-check and build with `npm run build`.
- **House style:**
  - C#: file-scoped namespaces and `internal static` helpers exposed to tests via `InternalsVisibleTo`.
  - TypeScript: 4-space indent, single quotes, `.js` on relative imports, `import type` for types.
  - Comments explain why.
  - New UI strings go in `src/localization/en.ts` as `openOrClosed_*` keys.
- **Every commit message ends with** `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. **Do not bump `OpenOrClosed.csproj`.**

## Review Focus

1. **A machine not in UTC.** Golden tests that hardcode `+00:00` pass in CI and fail on a developer's laptop. Any "unchanged output" assertion derives the expected offset from `TimeZoneInfo.Local` (Task 3).
2. **A zone property holding junk.** Examples: `"Sydney"`, `" Australia/Sydney "`, an old Windows id such as `"AUS Eastern Standard Time"`. Each should fall back without throwing. Surrounding whitespace is trimmed. A Windows id that .NET resolves is accepted (Task 1).
3. **The same data type used on a page and in a block** whose element type lacks the alias. The line shows the data type zone with the "isn't on this element" note and no warning (Task 9).
4. **Hours on the night a daylight-saving change happens**, including a range that ends at `24:00` on that date. Offsets come from each moment's own date and time (Tasks 1 and 7).
5. **Opening the editor with a zone configured must not mark the document dirty.** The zone line is read-only, and Special Hours' `_removeOldDates` with the zone's today must not drop an entry that the browser's today would keep, or the other way round, on load. That would change the value (Task 10).

---

### Task 1: Zone resolution and time helpers (server)

**Files:**
- Modify: `OpenOrClosed/Constants/PropertyEditors.cs` (add `PreValues.TimeZone = "timeZone"` and `PreValues.TimeZoneProperty = "timeZoneProperty"`)
- Modify: `OpenOrClosed/PropertyValueConverters/DataTypeConfig.cs`
- Modify: `OpenOrClosed/PropertyValueConverters/HoursDate.cs`
- Create: `OpenOrClosed/TimeZones/HoursTimeZone.cs` (namespace `OpenOrClosed.Core.TimeZones`)
- Create: `tests/OpenOrClosed.Tests/TestDoubles/PublishedElementStub.cs`
- Test: `tests/OpenOrClosed.Tests/TimeZones/HoursTimeZoneTests.cs`, `tests/OpenOrClosed.Tests/PropertyValueConverters/HoursDateTests.cs`, `tests/OpenOrClosed.Tests/PropertyValueConverters/DataTypeConfigTests.cs`

**Interfaces:**
- Produces:
  - `internal static string? DataTypeConfig.Text(IPublishedPropertyType propertyType, string alias)`. It reads a `string` or a string `JsonElement`, trims it, and returns `null` when absent or blank.
  - `internal sealed record ResolvedTimeZone(string Id, TimeZoneInfo Zone)`. `Id` is the id exactly as configured, after trimming, and that is what the output reports.
  - `internal static ResolvedTimeZone? HoursTimeZone.Resolve(IPublishedElement? owner, IPublishedPropertyType propertyType, ILogger? logger = null)`.
  - `internal static ResolvedTimeZone? HoursTimeZone.Find(string? id, ILogger? logger = null)`. It returns null for blank or unknown ids and logs an unknown id once per id, using a static `ConcurrentDictionary`.
  - `internal static DateTime HoursDate.TodayIn(ResolvedTimeZone? zone, DateTimeOffset utcNow)`:
    - without a zone: `utcNow.LocalDateTime.Date`, `Kind = Local`, so it is identical to today's `DateTime.Now.Date`
    - with a zone: `TimeZoneInfo.ConvertTime(utcNow, zone.Zone).DateTime.Date`, `Kind = Unspecified`
  - `internal static DateTimeOffset HoursDate.ToOffset(DateTime wallClock, TimeZoneInfo zone)`. It applies the daylight-saving rule from Global Constraints.

`PublishedElementStub.For(params (string alias, object? value, bool variesByCulture)[] properties)` returns an `IPublishedElement` substitute:
- `GetProperty(alias)` returns an `IPublishedProperty`.
- That property's `PropertyType.Variations` is `ContentVariation.Culture` when `variesByCulture`, otherwise `Nothing`.
- Its `GetValue(Arg.Any<string?>(), Arg.Any<string?>())` returns `value`.
- Unknown aliases return `null`.

- [ ] **Step 1: Write the failing tests**

`HoursTimeZoneTests`, using `PropertyTypeStub.For(StandardHoursPropertyEditor.EditorAlias, config)` and `PublishedElementStub`:

```csharp
[Fact] Resolve_NothingConfigured_IsNull()
[Fact] Resolve_DataTypeZoneOnly_UsesIt()                 // config timeZone "Australia/Sydney" -> Id "Australia/Sydney"
[Fact] Resolve_PropertyWinsOverDataType()                // property "Europe/London", config "Australia/Sydney" -> "Europe/London"
[Theory, InlineData(null), InlineData(""), InlineData("   "), InlineData("Sydney"), InlineData("Not/AZone")]
       Resolve_UnusablePropertyValue_FallsBackToDataType(string? value)   // -> "Australia/Sydney"
[Fact] Resolve_PropertyValueIsTrimmed()                   // " Australia/Sydney " -> Id "Australia/Sydney"
[Fact] Resolve_WindowsIdThatDotNetResolves_IsAccepted()   // "AUS Eastern Standard Time" -> Id as given, Zone not null
[Fact] Resolve_MissingAlias_FallsBackToDataType()         // owner has no such property
[Fact] Resolve_NullOwner_FallsBackToDataType()            // the Delivery API tests pass null! as owner
[Fact] Resolve_CultureVariantProperty_FallsBackToDataType()
[Fact] Resolve_UnknownDataTypeZone_IsNullAndDoesNotThrow()
[Fact] Find_UnknownId_LogsOnceAcrossCalls()               // NSubstitute ILogger: one Log call with LogLevel.Warning for two Find("Not/AZone")
```

`HoursDateTests`:

```csharp
// 2026-12-13T21:30Z is Monday 14 Dec 08:30 in Sydney (UTC+11) but still Sunday 13 Dec in UTC.
[Fact] TodayIn_Zone_IsTheZonesDate()          // TodayIn(Sydney, 2026-12-13T21:30Z) == 2026-12-14, Kind Unspecified
[Fact] TodayIn_NoZone_IsServerLocalDate()     // == new DateTimeOffset(2026,12,13,21,30,0,TimeSpan.Zero).LocalDateTime.Date, Kind Local
[Fact] ToOffset_Summer()                      // 2026-12-14 09:00 Sydney -> +11:00
[Fact] ToOffset_Winter()                      // 2026-07-14 09:00 Sydney -> +10:00
[Fact] ToOffset_SpringForwardGap_MovesForward()  // 2026-10-04 02:30 Sydney -> 2026-10-04T03:30+11:00
[Fact] ToOffset_FallBackOverlap_TakesEarlier()   // 2026-04-05 02:30 Sydney -> 2026-04-05T02:30+11:00
```

`DataTypeConfigTests`: add `Text` cases for a string, a string `JsonElement`, a padded string (trimmed), blank, and absent.

- [ ] **Step 2: Run them to verify they fail**

Run: `dotnet test tests/OpenOrClosed.Tests --filter "FullyQualifiedName~HoursTimeZone|FullyQualifiedName~HoursDateTests|FullyQualifiedName~DataTypeConfig"`
Expected: build errors (`HoursTimeZone`, `TodayIn`, `ToOffset`, `Text` undefined).

- [ ] **Step 3: Implement the four producers above.**

`Resolve` reads the sibling with `owner?.GetProperty(alias)`:
- It skips the property when `property.PropertyType.VariesByCulture()`.
- Otherwise it takes `GetValue("")?.ToString()`.

`Find` wraps `TimeZoneInfo.FindSystemTimeZoneById` in a try/catch for `TimeZoneNotFoundException` and `InvalidTimeZoneException`.

`ToOffset`:
- For a time in the gap (`zone.IsInvalidTime`), add the adjustment rule's `DaylightDelta` and use the offset after the gap.
- For an ambiguous time (`zone.IsAmbiguousTime`), take the largest of `zone.GetAmbiguousTimeOffsets(wallClock)`.

- [ ] **Step 4: Run them to verify they pass**

Run: the same filter. Expected: PASS. Then run `dotnet test tests/OpenOrClosed.Tests`. Expected: all pass.

- [ ] **Step 5: Commit**

```bash
git add OpenOrClosed/Constants OpenOrClosed/PropertyValueConverters/DataTypeConfig.cs OpenOrClosed/PropertyValueConverters/HoursDate.cs OpenOrClosed/TimeZones tests/OpenOrClosed.Tests
git commit -m "feat: resolve a time zone from the data type or a sibling property (#93)"
```

---

### Task 2: Zone members on the view models

**Files:**
- Modify: `OpenOrClosed/ViewModels/DaysViewModel.cs`, `SpecialDaysViewModel.cs`, `HoursViewModel.cs`
- Modify: `OpenOrClosed/Models/WeeklyHoursDay.cs`, `HolidaySchedule.cs`, `OpeningHoursForDate.cs`
- Test: `tests/OpenOrClosed.Tests/Serialization/StoredValueJsonTests.cs`

**Interfaces:**
- Produces (all `null` by default):
  - `DaysViewModel.TimeZone` and `SpecialDaysViewModel.TimeZone`: `string?`, JSON `timeZone`.
  - `HoursViewModel.OpensAtOffset` and `HoursViewModel.ClosesAtOffset`: `DateTimeOffset?`, JSON `opensAtOffset` and `closesAtOffset`.
  - `WeeklyHoursDay.TimeZone` (`string?`, `init`) and `HolidaySchedule.TimeZone` (`string?`, `init`): JSON `timeZone`.
  - `OpeningHoursForDate.TimeZone` (`string?`, `init`).

These classes are also the *stored* shape for Standard and Special Hours, so a stray `timeZone` key in stored JSON would deserialise into them. That's harmless, because the converters overwrite these members from the resolver, but test it.

- [ ] **Step 1: Write the failing test** `Deserialize_IgnoresNoZoneMembersInOldValues`. The existing Standard stored value deserialises with `TimeZone == null` and with `OpensAtOffset == null` on every hours row.
- [ ] **Step 2: Run it.** `dotnet test tests/OpenOrClosed.Tests --filter Deserialize_IgnoresNoZoneMembersInOldValues`. Expected: build error.
- [ ] **Step 3: Add the members** with `[JsonPropertyName]` as listed.
- [ ] **Step 4: Run the whole suite.** Expected: all pass. The existing Delivery API tests do not compare whole JSON, so they are unaffected.
- [ ] **Step 5: Commit** `feat: time zone members on the hours view models (#93)`.

---

### Task 3: Standard and Special Business Hours converters

**Files:**
- Modify: `OpenOrClosed/PropertyValueConverters/StandardHoursConverter.cs`, `SpecialHoursConverter.cs`
- Test: `tests/OpenOrClosed.Tests/DeliveryApi/StandardHoursDeliveryApiTests.cs`, `SpecialHoursDeliveryApiTests.cs`

**Interfaces:**
- Consumes: `HoursTimeZone.Resolve`, `HoursDate.TodayIn`, `HoursDate.ToOffset`, and `ResolvedTimeZone` from Task 1; the members from Task 2.
- Produces:
  - `internal static IEnumerable<DaysViewModel> AnchorToCurrentWeek(IEnumerable<DaysViewModel>? days, DateTime today, ResolvedTimeZone? zone = null)`.
  - `internal static IEnumerable<SpecialDaysViewModel> AnchorToDates(IEnumerable<SpecialDaysViewModel>? days, bool removeOldDates, DateTime today, ResolvedTimeZone? zone = null)`.
  - The converter classes gain a primary constructor `(ILogger<StandardHoursConverter>? logger = null)` (and the same for Special), so `new StandardHoursConverter()` in the tests still compiles and DI can still supply a logger.

**Behaviour with `zone`:**
- Each day's `TimeZone` is `zone.Id`.
- Dates passed to `HoursDate.OnDate` carry `Kind = Unspecified`. For Standard this follows from `TodayIn`. For Special, the stored date already has it.
- `OpensAtOffset` and `ClosesAtOffset` are `ToOffset(OpensAt, zone.Zone)`, or `null` when the time is `null`.

**Without `zone`:** byte-identical to today.

The converter entry points become `AnchorToCurrentWeek(days, HoursDate.TodayIn(zone, DateTimeOffset.UtcNow), zone)` with `zone = HoursTimeZone.Resolve(owner, propertyType, logger)`. Special Hours works the same way.

- [ ] **Step 1: Write the failing tests** in both Delivery API test classes, calling the internal helpers with fixed values.

```csharp
// Standard
[Fact] WithoutZone_OutputIsUnchanged()
//   Golden. Serialise AnchorToCurrentWeek(stored, new DateTime(2026,12,16,0,0,0,DateTimeKind.Local))
//   with System.Text.Json and assert opensAt == $"2026-12-14T09:00:00{offset}", where offset is
//   TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026,12,14,9,0,0)) formatted "+hh:mm".
//   Also assert that timeZone, opensAtOffset and closesAtOffset are null.
[Fact] WithZone_OpensAtHasNoOffset_AndOffsetMemberIsTheInstant()
//   zone Sydney, today 2026-12-16 Unspecified:
//   opensAt "2026-12-14T09:00:00", opensAtOffset "2026-12-14T09:00:00+11:00", timeZone "Australia/Sydney"
[Fact] WithZone_MondayMorningInSydney_AnchorsToSydneysWeek()
//   Through the converter: owner zone property "Australia/Sydney". The converter uses the real
//   clock, so assert via AnchorToCurrentWeek(stored, HoursDate.TodayIn(zone, 2026-12-13T21:30Z), zone):
//   Monday's opensAt date == 2026-12-14
[Fact] WithZone_ClearedCloseTime_HasNullOffset()
[Fact] Converter_ReadsZoneFromOwnerProperty()
//   ConvertIntermediateToDeliveryApiObject with PublishedElementStub(("timeZone","Australia/Sydney",false))
//   and config timeZoneProperty "timeZone": every day's TimeZone == "Australia/Sydney"

// Special
[Fact] WithoutZone_OutputIsUnchanged()       // opensAt "2099-12-25T08:30:00" with no offset, as today
[Fact] WithZone_OffsetsFollowEachDatesDaylightSaving()
//   entries on 2026-07-14 and 2026-12-14, Sydney: +10:00 and +11:00
[Fact] WithZone_RemoveOldDates_UsesZonesToday()
//   today = TodayIn(Sydney, 2026-12-13T21:30Z) = 14 Dec: an entry dated 13 Dec is removed.
//   Contrast in the same test: AnchorToDates(..., today: new DateTime(2026,12,13), zone: null) keeps it.
```

- [ ] **Step 2: Run them.** `dotnet test tests/OpenOrClosed.Tests --filter "FullyQualifiedName~HoursDeliveryApiTests"`. Expected: build errors, then the new tests failing.
- [ ] **Step 3: Implement** the signatures and behaviour above.
- [ ] **Step 4: Run the whole suite.** Expected: all pass, with every pre-existing Delivery API test unchanged.
- [ ] **Step 5: Commit** `feat: standard and special hours report their time zone and offsets (#93)`.

---

### Task 4: Weekly Hours converter

**Files:**
- Modify: `OpenOrClosed/PropertyValueConverters/WeeklyHoursConverter.cs`
- Test: `tests/OpenOrClosed.Tests/DeliveryApi/WeeklyHoursDeliveryApiTests.cs`

**Interfaces:**
- Consumes: `HoursTimeZone.Resolve`.
- Produces: `internal static IEnumerable<WeeklyHoursDay> ExpandWeek(IEnumerable<WeeklyHoursDayDto>? stored, string? timeZone = null)`. Every one of the seven days carries `TimeZone = timeZone`. The constructor gains `(ILogger<WeeklyHoursConverter>? logger = null)`.

- [ ] **Step 1: Write the failing tests**
  - `WithZone_EveryDayCarriesIt`: seven days, each with `TimeZone == "Australia/Sydney"`.
  - `WithoutZone_TimeZoneIsNull`.
  - `CacheLevel_StaysElement`.
  - `ConvertingTwiceWithDifferentZones_GivesEachZone`: the converter holds no state, so a republished element with a new zone gets the new zone.
- [ ] **Step 2: Run them.** Filter `WeeklyHoursDeliveryApiTests`. Expected: FAIL.
- [ ] **Step 3: Implement.** Pass `HoursTimeZone.Resolve(owner, propertyType, logger)?.Id` into `ExpandWeek` from both conversion methods.
- [ ] **Step 4: Run the whole suite.** Expected: all pass.
- [ ] **Step 5: Commit** `feat: weekly hours report their time zone (#93)`.

---

### Task 5: Holidays converter

**Files:**
- Modify: `OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs`
- Test: `tests/OpenOrClosed.Tests/DeliveryApi/HolidaysDeliveryApiTests.cs`

**Interfaces:**
- Consumes: `HoursTimeZone.Resolve`, `HoursDate.TodayIn`.
- Produces:
  - `internal static HolidaySchedule Project(HolidaySchedule? stored, bool removeExpired, DateOnly today, string? timeZone = null)`, which sets `HolidaySchedule.TimeZone`. Without a stored value it still returns an empty schedule carrying `TimeZone`.
  - The `Today` property is replaced by `DateOnly.FromDateTime(HoursDate.TodayIn(zone, DateTimeOffset.UtcNow))`.
  - The constructor gains a logger, as in Task 4.

- [ ] **Step 1: Write the failing tests**
  - `WithZone_ScheduleCarriesIt`.
  - `WithZone_RemoveExpired_UsesZonesToday`: a holiday ending 13 Dec 2026 is removed when today is `TodayIn(Sydney, 2026-12-13T21:30Z)`.
  - `WithoutZone_TimeZoneIsNull`.
- [ ] **Step 2: Run them.** Filter `HolidaysDeliveryApiTests`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the whole suite.** Expected: all pass.
- [ ] **Step 5: Commit** `feat: holidays report their time zone and expire in it (#93)`.

---

### Task 6: Extension methods for "open now"

**Files:**
- Modify: `OpenOrClosed/Extensions/OpeningHoursExtensions.cs`, `OpenOrClosed/Models/OpeningHoursForDate.cs`
- Test: `tests/OpenOrClosed.Tests/Extensions/OpeningHoursExtensionsTests.cs`

**Interfaces:**
- Consumes: `HoursTimeZone.Find` and `HoursDate.ToOffset` from Task 1; `WeeklyHoursDay.TimeZone` and `HolidaySchedule.TimeZone` from Task 2.
- Produces:
  - `public static bool IsOpenAt(this IEnumerable<WeeklyHoursDay> weekly, DateTimeOffset instant, HolidaySchedule? holidays = null)`.
  - `public static OpeningHoursForDate OpeningHoursToday(this IEnumerable<WeeklyHoursDay> weekly, HolidaySchedule? holidays = null)`, plus an `internal` overload that adds `DateTimeOffset utcNow` for tests.
  - `OpeningHoursOn` sets `OpeningHoursForDate.TimeZone`.
  - `public DateTimeOffset? OpeningHoursForDate.StartOf(HoursRange range)` and `EndOf(HoursRange range)`. Each places the range on `Date` (`End` of `24:00` lands on the next day's midnight) and returns `ToOffset` in the zone, or `null` without one.

**Which zone:**
- The first weekly day's `TimeZone`, otherwise `holidays?.TimeZone`, resolved with `HoursTimeZone.Find`.
- Without a zone, `IsOpenAt(DateTimeOffset)` uses `instant.LocalDateTime` (server local), and `OpeningHoursToday` uses `DateTime.Now`. The XML docs say so.
- `StartOf` and `EndOf` need the resolved `TimeZoneInfo`. Store it on `OpeningHoursForDate` as an `internal` member set by `OpeningHoursOn`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] IsOpenAt_Instant_ConvertsIntoTheZone()
//   Sydney weekly, Monday 08:00-17:00: 2026-12-13T21:30Z (Mon 08:30 Sydney) -> true; 2026-12-14T06:30Z (17:30) -> false
[Fact] IsOpenAt_Instant_JustAfterLocalMidnight_UsesTheLocalDay()
//   Monday 00:00-02:00 only; 2026-12-13T13:30Z is Mon 00:30 Sydney (still Sunday in UTC) -> true
[Fact] IsOpenAt_Instant_RangeEndingAt24()
//   Sunday 20:00-24:00 Sydney; 2026-12-13T12:59Z (Sun 23:59 Sydney) -> true; 2026-12-13T13:00Z (Mon 00:00) -> false
[Fact] OpeningHoursToday_HolidayOverridesInTheZonesToday()
//   holiday on 2026-12-14, Closed mode; utcNow 2026-12-13T21:30Z -> Holiday set, IsOpen false
[Fact] WeeklyZoneWinsOverHolidaysZone()
[Fact] StartOfEndOf_AreInstantsWithEachDatesOffset()
//   2026-12-14 09:00-24:00 Sydney -> 2026-12-14T09:00+11:00 and 2026-12-15T00:00+11:00
[Fact] StartOf_WithoutZone_IsNull()
```

- [ ] **Step 2: Run them.** Filter `OpeningHoursExtensionsTests`. Expected: build errors.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run the whole suite.** Expected: all pass, with the existing `DateTime` overload tests unchanged.
- [ ] **Step 5: Commit** `feat: open-now extensions that take an instant and honour the zone (#93)`.

---

### Task 7: Time Zone property editor

**Files:**
- Create: `OpenOrClosed/PropertyEditors/TimeZonePropertyEditor.cs`: `[DataEditor(EditorAlias, ValueType = ValueTypes.String, ValueEditorIsReusable = true)]`, with `EditorAlias = "OpenOrClosed.TimeZone"` and `UiEditorAlias = "OpenOrClosed.PropertyEditorUi.TimeZone"`.
- Create: `OpenOrClosed/PropertyValueConverters/TimeZoneConverter.cs`: value type `string`, cache level `Element`, returns the trimmed id or `null`. The Delivery API returns the same.
- Create: `OpenOrClosed/Client/src/time-zone/manifest.ts`, `ooc-property-editor-ui-time-zone.element.ts`, `ooc-property-editor-ui-time-zone.element.test.ts`
- Modify: `OpenOrClosed/Client/src/bundle.manifests.ts` (add `...timeZone` before `...standardHours`), `OpenOrClosed/Client/src/localization/en.ts`
- Test: `tests/OpenOrClosed.Tests/DeliveryApi/TimeZoneDeliveryApiTests.cs`

**Interfaces:**
- Produces:
  - The UI element `ooc-property-editor-ui-time-zone`. Its value is `string | undefined` (an IANA id), and it fires `UmbChangeEvent` on selection.
  - It reads one setting, `timeZones`: `{ mode: 'all' | 'local' | 'custom', timeZones: string[] }`, edited with `Umb.PropertyEditorUi.TimeZonePicker`. An absent setting means `all`. `local` offers only `getClientTimeZone()`.
  - The options come from `getTimeZoneList(filter)` in `@umbraco-cms/backoffice/utils`. Each label is the zone name plus its current offset, as Umbraco's date-time-with-time-zone picker shows them. Use a searchable `uui-combobox`.
  - A stored id outside the allowed list is still shown and selected, marked `(not allowed)`, and opening the editor never changes it.
  - Task 10 reuses this element as the UI for the hours data types' `timeZone` setting. There it has no config, so it offers all zones.

- [ ] **Step 1: Write the failing tests**
  - .NET: `TimeZoneDeliveryApiTests`:
    - `ReturnsTheTrimmedId` (`" Australia/Sydney "` → `"Australia/Sydney"`)
    - `Blank_IsNull`
    - `ValueType_IsString`
  - Component, using `mount` from `src/test/mount.ts`:
    - `offers only the custom zones`: config `{ mode: 'custom', timeZones: ['Australia/Sydney', 'Europe/London'] }` gives 2 options.
    - `offers every zone in all mode`: more than 300 options.
    - `selecting a zone writes the plain id and fires one change`.
    - `keeps a stored zone that is no longer allowed`: value `'Asia/Tokyo'` with a custom list without it is still shown, with `mount`'s change counter at 0.
    - `does not fire a change on load`.
- [ ] **Step 2: Run them.** `dotnet test tests/OpenOrClosed.Tests --filter TimeZoneDeliveryApiTests`, then `npm test -- time-zone`. Expected: FAIL.
- [ ] **Step 3: Implement** the editor, converter, manifest (label `#openOrClosed_timeZoneLabel`, icon `icon-globe`, group `pickers`) and the `en.ts` keys `timeZoneLabel`, `settingTimeZones`, `settingTimeZonesDescription` and `timeZoneNotAllowed`.
- [ ] **Step 4: Run** `dotnet test tests/OpenOrClosed.Tests`, `npm test` and `npm run build`. Expected: all pass, and the build succeeds.
- [ ] **Step 5: Commit** `feat: Time Zone property editor (#93)`.

---

### Task 8: Client zone helpers

**Files:**
- Create: `OpenOrClosed/Client/src/shared/time-zone.ts`, `shared/time-zone.test.ts` (in the unit project)
- Modify: `OpenOrClosed/Client/src/holidays/holiday.ts` (`todayIso`), `holiday.test.ts`

**Interfaces:**
- Produces:
  - `export function todayIn(zone?: string, now: Date = new Date()): string`. It returns `YYYY-MM-DD`: in `zone` via `Intl.DateTimeFormat('en-CA', { timeZone: zone, year: 'numeric', month: '2-digit', day: '2-digit' })`, or in the browser's zone when `zone` is undefined.
  - `export function isKnownZone(zone: string): boolean`. It tries `new Intl.DateTimeFormat('en', { timeZone: zone })` and catches the error.
  - `export function offsetLabel(zone: string, now: Date = new Date()): string`, returning for example `'UTC+11:00'`. It uses `timeZoneName: 'longOffset'` and maps `GMT` to `UTC`, and bare `GMT` to `UTC+00:00`.
  - `export interface OocTimeZoneSettings { timeZone?: string; timeZoneProperty?: string }`.
  - `export function readTimeZoneSettings(config: Array<{ alias: string; value: unknown }> | undefined): OocTimeZoneSettings`. It trims strings and turns blanks into `undefined`.
  - `todayIso(zone?: string, now?: Date)` in `holiday.ts` becomes a thin wrapper over `todayIn`, keeping its export name for existing callers.

- [ ] **Step 1: Write the failing tests**

```ts
it('todayIn gives the zone\'s date', () =>
    expect(todayIn('Australia/Sydney', new Date('2026-12-13T21:30:00Z'))).toBe('2026-12-14'));
it('todayIn without a zone matches the old browser-local key', () => { /* compare to getFullYear/getMonth/getDate of the same Date */ });
it('isKnownZone', () => { expect(isKnownZone('Europe/London')).toBe(true); expect(isKnownZone('Sydney')).toBe(false); });
it('offsetLabel follows daylight saving', () => {
    expect(offsetLabel('Australia/Sydney', new Date('2026-12-14T00:00:00Z'))).toBe('UTC+11:00');
    expect(offsetLabel('Australia/Sydney', new Date('2026-07-14T00:00:00Z'))).toBe('UTC+10:00');
    expect(offsetLabel('UTC', new Date('2026-07-14T00:00:00Z'))).toBe('UTC+00:00');
});
it('readTimeZoneSettings trims and drops blanks', () =>
    expect(readTimeZoneSettings([{ alias: 'timeZone', value: ' Australia/Sydney ' }, { alias: 'timeZoneProperty', value: '' }]))
        .toEqual({ timeZone: 'Australia/Sydney', timeZoneProperty: undefined }));
```

- [ ] **Step 2: Run them.** `npm test -- time-zone holiday`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat: client helpers for a zone's today and offset (#93)`.

---

### Task 9: Zone source controller and zone line

**Files:**
- Create: `OpenOrClosed/Client/src/time-zone/time-zone-source.controller.ts`, `time-zone/ooc-time-zone-line.element.ts`, `time-zone/ooc-time-zone-line.element.test.ts`
- Create: `OpenOrClosed/Client/src/test/fake-dataset.ts`
- Modify: `OpenOrClosed/Client/src/localization/en.ts`

**Interfaces:**
- Consumes: `OocTimeZoneSettings`, `isKnownZone`, `offsetLabel` from Task 8.
- Produces:

```ts
export type OocTimeZoneNote = 'empty' | 'missing' | 'invalid' | 'variant';
export interface OocTimeZoneState {
    zone?: string;                       // effective IANA id; undefined = no zone
    source: 'none' | 'dataType' | 'property';
    propertyLabel?: string;              // the property's name when known, else its alias
    note?: OocTimeZoneNote;              // why the property was not used
    warning?: 'missing' | 'variant';     // a developer mistake to show instead of / beside the line
}
export class OocTimeZoneSourceController extends UmbControllerBase {
    constructor(host: UmbControllerHost, onChange: (state: OocTimeZoneState) => void);
    setSettings(settings: OocTimeZoneSettings): void;   // no-op when unchanged (compare JSON), like GMaps' setConfig
    get state(): OocTimeZoneState;
}
```

**Rules (spec, *Editor*):**
- The controller consumes `UMB_PROPERTY_DATASET_CONTEXT` and `UMB_PROPERTY_CONTEXT`, the latter to ignore its own alias.
- It probes the alias with `dataset.propertyVariantId(alias)`, as GMaps does in `property-mapping.controller.ts`:
  - `undefined` means missing.
  - A variant id with a non-null `culture` means variant.
- It observes `propertyValueByAlias(alias)` and trims the value.
- **Property usable:** `source: 'property'`.
- **Otherwise,** the data type zone if set (`source: 'dataType'`), with `note` saying why the property wasn't used.
- **`missing` with no data type zone:** `warning: 'missing'`.
- **`variant`:** `warning: 'variant'` always, as the spec says to flag it.
- **No dataset at all** (the setting UI, or tests without one) behaves as `missing`.
- `propertyLabel` comes from the property's name via `UMB_PROPERTY_STRUCTURE_WORKSPACE_CONTEXT` `propertyStructureByAlias(alias)` when available, otherwise the alias.

`ooc-time-zone-line` takes `.state=${OocTimeZoneState}` and renders nothing when `source === 'none'` and there is no warning. Otherwise it renders one line using these `en.ts` keys:

| Case | Key and English |
|---|---|
| zone from property | `timeZoneLine`: `Times are in {0} ({1}) · from "{2}"` |
| zone from data type | `timeZoneLineDataType`: `Times are in {0} ({1}) · from data type` |
| note `empty` | `timeZoneNoteEmpty`: `"{0}" is empty` |
| note `missing` | `timeZoneNoteMissing`: `"{0}" isn't on this element` |
| note `invalid` | `timeZoneNoteInvalid`: `"{0}" isn't a recognised time zone` |
| warning `missing` | `timeZoneWarningMissing`: `No property "{0}" here, and no data type time zone to fall back on` |
| warning `variant` | `timeZoneWarningVariant`: `"{0}" varies by culture - make it invariant` |

In the table, `{0}` is the zone's display name from `getTimeZoneName`, `{1}` is `offsetLabel`, and `{2}` is `propertyLabel`. A note is appended in brackets after the data type line.

`src/test/fake-dataset.ts`: `provideFakeDataset(host: HTMLElement, properties: Record<string, { value?: unknown; culture?: string | null }>)` provides a minimal `UMB_PROPERTY_DATASET_CONTEXT` on `host`. It implements:
- `propertyValueByAlias`
- `propertyVariantId`, which returns `undefined` for unknown aliases
- `getVariantId`

It returns `{ set(alias: string, value: unknown): void }`, which pushes through `UmbObjectState`, so the tests can change the zone live.

- [ ] **Step 1: Write the failing component tests** (`ooc-time-zone-line.element.test.ts`). Mount a small host that owns an `OocTimeZoneSourceController` and renders the line.
  - `no settings renders nothing`
  - `data type zone only` → `Times are in … (UTC+…) · from data type`
  - `property zone wins` → `from "timeZone"`
  - `follows the property live` → after `set('timeZone', 'Europe/London')`, the line names London
  - `empty property falls back with a note`
  - `missing alias with a data type zone falls back, no warning`
  - `missing alias without a data type zone warns`
  - `culture-variant property warns and falls back`
  - `unknown id falls back with the invalid note`
- [ ] **Step 2: Run them.** `npm test -- time-zone-line`. Expected: FAIL.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat: show the effective time zone above an hours editor (#93)`.

---

### Task 10: Wire the zone into all four editors

**Files:**
- Modify the manifests: `OpenOrClosed/Client/src/standard-hours/manifest.ts`, `special-hours/manifest.ts`, `weekly-hours/manifest.ts`, `holidays/manifest.ts`
- Modify the shared editor: `OpenOrClosed/Client/src/shared/business-hours-base.element.ts`
- Modify Special Hours: `special-hours/ooc-property-editor-ui-special-hours.element.ts`, `special-hours/clipboard/paste.translator.ts`
- Modify the timeline editors: `weekly-hours/ooc-weekly-hours.element.ts`, `holidays/ooc-holidays.element.ts`, `holidays/ooc-holiday-modal.element.ts`, `holidays/holiday-modal.token.ts`
- Modify: `OpenOrClosed/Client/src/localization/en.ts`
- Test: the existing `*.element.test.ts` for Standard and Special; new `weekly-hours/ooc-weekly-hours.element.test.ts` and `holidays/ooc-holidays.element.test.ts` (zone cases only); `special-hours/clipboard/paste.translator.test.ts`

**Interfaces:**
- Consumes: `OocTimeZoneSourceController`, `ooc-time-zone-line` and `readTimeZoneSettings` (Tasks 8 and 9); `todayIn` and `todayIso(zone)` (Task 8); the UI `OpenOrClosed.PropertyEditorUi.TimeZone` (Task 7).
- Produces:
  - In all four manifests, two settings appended to `settings.properties`:
    - `{ alias: 'timeZone', label: '#openOrClosed_settingTimeZone', description: '{#openOrClosed_settingTimeZoneDescription}', propertyEditorUiAlias: 'OpenOrClosed.PropertyEditorUi.TimeZone' }`
    - `{ alias: 'timeZoneProperty', label: '#openOrClosed_settingTimeZoneProperty', description: '{#openOrClosed_settingTimeZonePropertyDescription}', propertyEditorUiAlias: 'Umb.PropertyEditorUi.TextBox' }`
    - No `defaultData` entries, because absent means off.
  - `HolidayModalData` gains `timeZone?: string`, so the modal's new-holiday default date uses the zone's today.

**Wiring:**
- Each editor owns one `OocTimeZoneSourceController`. It calls `setSettings(readTimeZoneSettings(config))` when config arrives, keeps the last state in an `@state`, and renders `<ooc-time-zone-line .state=…>` first:
  - above the rows in Standard and Special Business Hours, via the base element's render
  - above the axis in Weekly Hours
  - above the default-hours track in Holidays
- **Today** uses `state.zone`:
  - `todayIso(zone)` at every `todayIso()` call in `ooc-holidays.element.ts`, which covers the *Expired* marking and the new-holiday default
  - `todayIn(zone)` in Special Hours' `_removeOldDates`
- **Special Hours on load:** `_removeOldDates` runs in `_initializeValue`, before the dataset has reported a property zone.
  - With `timeZoneProperty` set, defer the removal until the controller's first settled state, then run it once.
  - With only a data type zone, use it straight away.
  - This is Review Focus 5: removing entries with one "today" and then another would change the value after load.
- **Paste translator:** `isCompatibleValue` uses `todayIn(readTimeZoneSettings(config).timeZone)`. A translator has no property dataset, so a property-sourced zone isn't visible to it. It uses the data type zone, or the browser's today. This affects only which clipboard entries are offered within a day of expiry. Record it in a comment.

- [ ] **Step 1: Write the failing tests**
  - Standard and Special component tests:
    - `shows the data type zone line`
    - `no zone settings, no line` (to guard against regressions)
    - `zone line does not mark the value changed on load` (change counter 0)
  - Special component tests:
    - `removeOldDates uses the zone's today`: fake timers at `2026-12-13T21:30:00Z` (`vi.setSystemTime`), data type zone Sydney. An entry dated `2026-12-13` is removed. Don't assert the no-zone case: it depends on the test machine's zone.
    - `removeOldDates waits for a property zone`: `provideFakeDataset` with `timeZone: 'Australia/Sydney'`, `timeZoneProperty: 'timeZone'`. Same dates, entry removed once, and change counter 0.
  - Weekly and Holidays (new, zone-only tests):
    - `shows the zone line`
    - Holidays: `expired marking uses the zone's today` (fake timers as above; a holiday ending `2026-12-13` is marked expired under Sydney)
  - Paste translator: `isCompatibleValue uses the data type zone's today`.
- [ ] **Step 2: Run them.** `npm test`. Expected: the new tests FAIL and the existing ones PASS.
- [ ] **Step 3: Implement** the wiring and the four `en.ts` setting keys:
  - `settingTimeZone`: `Time zone`
  - `settingTimeZoneDescription`: `The time zone these hours are in. Used when the property below is not set, is empty, or is not on the page.`
  - `settingTimeZoneProperty`: `Time zone property`
  - `settingTimeZonePropertyDescription`: `Alias of a property on the same page or block that holds the time zone - for example a Time Zone picker. Must not vary by culture.`
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat: time zone settings and today in the zone for all four editors (#93)`.

---

### Task 11: README, change log and manual checklist

**Files:**
- Modify: `README.md`. Add a *Time zones* section after *Combining Weekly Hours and Holidays*, and a change log entry under a new version heading at the top.
- Create: `docs/superpowers/plans/2026-12-13-time-zones-checklist.md`

**Content the README section must contain (spec, *Left to the builder*):**
- The two setups, with the resolution order.
- The Time Zone property editor.
- The same-element rule: groups and tabs are fine; a block can't see the page.
- The zone property must not vary by culture.
- The output table from the spec's *Per editor*.
- The statement that `opensAt` drops its offset when a zone is configured, and that without one nothing changes.
- The daylight-saving rule.
- A Razor "open now" example using `weekly.IsOpenAt(DateTimeOffset.UtcNow, holidays)`.
- A Delivery API example using `opensAtOffset`.

The change log entry names #93 and has a bold note that turning a zone on changes Standard Hours' `opensAt` format.

The **checklist** (manual, backoffice and Delivery API) covers:
1. A Sydney page on a UTC site at 00:30 Sydney time: the Delivery API dates Standard Hours into Sydney's week.
2. A zone picker in a different group or tab from the hours: the line follows it live before saving.
3. The same data type on a page and in a block without the zone property: the block shows the data type zone with the note.
4. Opening each of the four editors with a zone configured: no "unsaved changes" on navigate-away.
5. A culture-variant zone property: the warning shows.
6. The Time Zone editor in custom mode, then the allowed list shrinks: the stored value survives.

- [ ] **Step 1: Write** the README section, the change log entry and the checklist.
- [ ] **Step 2: Verify** that every C# member named in the README exists: `grep -n "OpensAtOffset\|OpeningHoursToday\|StartOf" OpenOrClosed -r`.
- [ ] **Step 3: Run** `dotnet test tests/OpenOrClosed.Tests`, `npm test` and `npm run build` one last time. Expected: all pass.
- [ ] **Step 4: Commit** `docs: time zones in the README, change log and manual checklist (#93)`.
