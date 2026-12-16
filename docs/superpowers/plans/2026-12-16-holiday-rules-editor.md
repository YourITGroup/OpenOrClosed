# Holiday rules: the backoffice editor (step 3 of #91) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Editors can pick a region and switch its holidays on or off, give them hours, add rule holidays, and pick one holiday from any region's list, all in the Holidays property editor, using the step 2 endpoints for every date.

**Architecture:**
- A global context (`OOC_HOLIDAY_REGISTRY_CONTEXT`) wraps the three Management API endpoints, calling them with Umbraco's own authenticated client. Elements consume the context, and component tests provide a fake.
- A pure `rule.ts` writes and reads rule strings in exactly the forms the engine evaluates. A JSON contract file pins those forms, and both the client tests and a C# engine test read it.
- New elements:
  - `ooc-region-picker`;
  - `ooc-public-holidays`, the section above the editor's own list;
  - `ooc-holiday-preview`.
- The holiday dialog gains a Dates choice and a region mode.

**Tech Stack:** Lit with `@umbraco-cms/backoffice` (^17.0.0), vitest (node and happy-dom projects), and C#/xUnit for the server parts.

**Spec:** `docs/superpowers/specs/2026-12-14-holiday-rules-design.md` (Part 3: *The stored value*, *Management API endpoints*, *Editor UI*, *Data type setting*, and *Testing → Client*).

**Branch:** `feature/91-holiday-editor`, cut from `feature/91-holiday-rules-server` at `e9c82a0`. Leave that branch as it is. Don't push.

## Global Constraints

- **One client bundle serves Umbraco 17, 18 and 19.** Use only backoffice APIs present in 17.0.
- **Never compose a change event.** Only the property editor element dispatches `UmbChangeEvent`. Child elements dispatch plain `CustomEvent`s that don't bubble out of the shadow root (memory: umbraco-no-composed-change-events).
- **Open modals with `umbOpenModal` and an `UmbModalToken`,** never inline (memory: umbraco-modals-use-the-modal-manager).
- **Manifest modules must not import backoffice runtime code at the top level.** `en.test.ts` imports them in node. Use `element: () => import(…)` and `api: () => import(…)`.
- **All new text goes in `src/localization/en.ts`,** under `openOrClosed`. Reuse the built-in keys listed at the top of that file.
- **"The browser never works out dates itself; it asks the server."** No date arithmetic for holidays in the client, beyond today and the request windows.
- **Today** is `todayIso(zone)`, where zone is the editor's effective zone.
- **Dates are formatted as UTC midnight** with `timeZone: 'UTC'`, so a day never shifts: `localize.date(\`${iso}T00:00:00Z\`, { …, timeZone: 'UTC' })`.
- **Stored value rules:**
  - `region` absent means "use the data type's Default region". `region: ""` means "no region".
  - Overrides that say nothing beyond the defaults are pruned.
  - A fixed holiday never carries `rule` or `regionHoliday`: never `""`, never `{}`.
  - `daysBefore` and `daysAfter` are integers from 0 to 366, left out when 0.
- **Loading a value never marks the document dirty.** Mounting must dispatch 0 change events, including when a Default region applies.
- **Commands:**
  - client tests: `cd OpenOrClosed/Client && npm test`;
  - client build: `npm run build`;
  - server tests: `dotnet test tests/OpenOrClosed.Tests && dotnet test tests/OpenOrClosed.Tests.V17`, with `export PATH=/usr/local/share/dotnet:$PATH DOTNET_ROOT=/usr/local/share/dotnet`.
  - Baselines: 330 client tests and 375 server tests.
- **Never commit** `OpenOrClosed.TestSite*/appsettings.json` changes or `Umbraco.sqlite.db`.

## Review Focus

1. **A value saved before step 3** (no `region` key, fixed holidays only) must open without being marked changed, and after an unrelated edit it must save byte-identical apart from that edit. Pinned in Task 1 (`sanitizeSchedule` round trip) and Task 5 (0 changes on mount, with and without a Default region).
2. **Registry responses arriving out of order:**
   - the editor switches region twice quickly;
   - preview requests race while someone types.

   The older response must never overwrite the newer one. Pinned in Task 5 (region switch) and Task 6 (preview).
3. **A stored rule the dialog can't represent** (hand-written, from the API, or with a duration such as `P4D`) must survive open and save unchanged. Pinned in Task 7.
4. **A `regionHoliday` whose id or region is gone** stays, with a warning, in the list and in the dialog. It's never dropped and never blocks saving. Pinned in Tasks 8 and 9.
5. **The registry unavailable** (network down, or a 401 after the session expires):
   - the Public holidays section shows the stored region and overrides read-only, with an error;
   - the dialog's preview shows an error;
   - the editor's own fixed holidays still add, edit and save;
   - nothing throws.

   Pinned in Tasks 5 and 6.

## Decisions this plan makes (calls), with their cost if wrong

- **The client is hand-written over `umbHttpClient`** (spec: "builder's call"). It's three endpoints, and Umbraco's own generated SDK calls the same client with `security: [{ scheme: 'bearer', type: 'http' }]`. Cost: if the endpoints grow, a generator may become worth adding.
- **Default region is applied on the server when `region` is absent,** not written into the value on load. Writing it would mark every new document dirty (Global Constraints). Cost: existing values with no `region` get the Default region once an admin sets one. That is the setting's purpose.
- **The name and dates are read-only in region mode,** as the spec's *Editor UI* says. The stored `name` override stays supported, but the UI doesn't offer renaming. Cost: renaming a region holiday needs a later UI.
- **Overrides for ids the region no longer lists aren't shown.** They're kept in the value untouched, as the spec says. Cost: none visible.
- **A one-month "Weekday of a month" rule offers 1st to 4th and last; "every month" adds 5th.** The engine evaluated `5th friday in May` as 4 June in 2027, which spills into the next month.
- **"Last weekday of a month" is written `<weekday> before <MM+1>-01`, and December as `<weekday> before 01-01`.** The engine rejects `last monday in May`; both forms were checked against the engine (see the contract file).
- **Easter offsets are limited to −99 to 99.** That's the engine's grammar.
- **Rule and region-reference holidays sort after fixed ones, by name, in the editor list.** Their stored `start` means nothing. The server's order is unaffected.
- **Rule and region-reference holidays keep valid `start`/`end` values in the stored JSON,** taken from the fixed-date fields. The server reads `start` as a `DateOnly`, so `""` would make the whole value unreadable.

---

### Task 1: The stored value in the client

**Files:**
- Modify: `OpenOrClosed/Client/src/holidays/holiday.ts`, `OpenOrClosed/Client/src/holidays/holiday.test.ts`

**Interfaces:**
- Produces (all exported from `holiday.ts`):

```ts
export const MAX_WIDENING_DAYS = 366;
export interface RegionHolidayReference { region: string; id: string; }
export interface Holiday { /* existing fields */ rule?: string; regionHoliday?: RegionHolidayReference; daysBefore?: number; daysAfter?: number; }
export interface RegionHolidayOverride { id: string; enabled?: boolean; name?: string; daysBefore?: number; daysAfter?: number; hoursMode?: HolidayHoursMode; hours?: HoursRange[]; }
export interface HolidaySchedule { defaultHours: HoursRange[]; holidays: Holiday[]; region?: string; regionHolidays?: RegionHolidayOverride[]; }
export type HolidayKind = 'fixed' | 'rule' | 'regionHoliday';
export function holidayKind(holiday: Holiday): HolidayKind;                 // regionHoliday wins over rule, as on the server
export function isRegionHolidayEnabled(type: string, override?: RegionHolidayOverride): boolean; // override.enabled ?? type === 'public'
export function overrideFor(overrides: RegionHolidayOverride[] | undefined, id: string): RegionHolidayOverride | undefined; // the last with that id
export function withOverride(overrides: RegionHolidayOverride[] | undefined, next: RegionHolidayOverride, type: string): RegionHolidayOverride[];
export function holidayForRegionRow(row: { id: string; name: string; start: string; end: string }, override?: RegionHolidayOverride): Holiday;
export function overrideFromRegionHoliday(existing: RegionHolidayOverride | undefined, id: string, edited: Holiday, type: string): RegionHolidayOverride;
```

`withOverride` does three things:
- It drops every existing entry with `next.id`.
- It normalises `next`: it removes `enabled` when it equals the type's default, removes `name` when it's blank, removes days of 0, removes `hoursMode` `default`, and removes empty `hours`.
- It appends `next` only if something is left beyond `id`.

- [ ] **Step 1: Write the failing tests** in `holiday.test.ts`:

```ts
it('round-trips a value saved before step 3 unchanged', ...)
// legacy = { defaultHours:[…one range…], holidays:[{ name:'Xmas', start:'2026-12-25', end:'2026-12-25', repeatYearly:true, hoursMode:'closed', hours:[] }] }
// JSON.stringify(sanitizeSchedule(legacy)) === JSON.stringify(legacy); result has no 'region' or 'regionHolidays' key ('region' in result is false)
it('keeps region, "" region and overrides', ...)
// { region:'au/vic ' } → 'AU/VIC'; { region:'' } → ''; overrides keep order, drop entries without a string id, clamp days to 0–366 (500 → 366, -1 → omitted)
it('keeps rule and regionHoliday holidays even with unusable dates', ...)
// { name:'Easter', rule:' easter -2 ', start:'', end:'x' } → rule 'easter -2', start === end === '2000-01-01'
// { name:'CNY', regionHoliday:{ region:'cn', id:'spring-festival' }, start:'2027-02-06', end:'2027-02-06' } → region 'CN'
it('drops blank rule and incomplete regionHoliday, making the holiday fixed', ...)
// rule:'' → no 'rule' key; regionHoliday:{ region:'CN' } → no 'regionHoliday' key; a fixed holiday with invalid dates is still dropped (today's rule)
it('regionHoliday wins over rule', ...)               // both present → holidayKind 'regionHoliday' and the sanitised holiday has no 'rule'
it('never expires rule or regionHoliday holidays', ...) // isExpired({…rule, end:'2000-01-01'}, '2026-12-20') === false
it('validates rule and regionHoliday holidays without dates', ...) // validateHoliday({ name:'Easter', rule:'easter', start:'', end:'' }) === null
it('sorts fixed holidays by start, then others by name', ...)
it('isRegionHolidayEnabled: public on, others off, override wins', ...)
it('withOverride prunes overrides that say nothing', ...)
// withOverride([{id:'boxing-day', enabled:false}], {id:'boxing-day', enabled:true}, 'public') → []
// withOverride([], {id:'term-4-holidays', enabled:true}, 'school') → [{id:'term-4-holidays', enabled:true}]
// withOverride([{id:'a',enabled:false},{id:'a',daysAfter:1}], {id:'a', daysAfter:2}, 'public') → [{id:'a', daysAfter:2}]
it('overrideFromRegionHoliday keeps enabled and name, takes days and hours', ...)
it('duplicateHoliday copies rule and regionHoliday', ...)
```

- [ ] **Step 2: Run** `npm test -- holiday.test`. Expected: the new tests fail on missing exports or assertions.
- [ ] **Step 3: Implement.**
  - `sanitizeSchedule` writes only the keys that have values. `region` is present in the output only when the input has a string `region`.
  - For rule and region-reference holidays, `sanitizeHoliday` puts any one valid date in place of an unusable one, otherwise `'2000-01-01'`, with a comment: the server ignores these dates but must be able to read them.
  - `isExpired` and `validateHoliday` skip date checks for those kinds.
- [ ] **Step 4: Run** `npm test`. Expected: every test passes (330 plus the new ones).
- [ ] **Step 5: Commit** `feat(client): region, overrides, rule and region-reference fields on the Holidays value (#91)`

### Task 2: Rule strings, pinned by a contract file

**Files:**
- Create:
  - `OpenOrClosed/Client/src/holidays/rule.ts`, `rule.test.ts`
  - `OpenOrClosed/Client/src/holidays/rule-contract.json`
  - `tests/OpenOrClosed.Tests/Holidays/RuleContractTests.cs`
- Modify:
  - `tests/OpenOrClosed.Tests/OpenOrClosed.Tests.csproj` and `tests/OpenOrClosed.Tests.V17/OpenOrClosed.Tests.V17.csproj` (copy the JSON to the output as `Holidays/rule-contract.json`);
  - `OpenOrClosed/Extensions/HolidayMatching.cs` (`IsFixed`);
  - `OpenOrClosed/Holidays/HolidayCalendar.cs`;
  - `tests/OpenOrClosed.Tests/Extensions/HolidayMatchingTests.cs`

**Interfaces:**
- Produces:

```ts
export type Weekday = 'monday' | 'tuesday' | 'wednesday' | 'thursday' | 'friday' | 'saturday' | 'sunday';
export type RuleModel =
    | { kind: 'date'; month: number; day: number }
    | { kind: 'easter'; offset: number }
    | { kind: 'weekday'; nth: 1 | 2 | 3 | 4 | 5 | 'last'; weekday: Weekday; month: number | 'every' }
    | { kind: 'everyWeeks'; weeks: number; since: string };
export function buildRule(model: RuleModel): string | null; // null when incomplete or out of range
export function parseRule(rule: string): RuleModel | null;  // null for anything buildRule does not write
```

The exact forms:

| Kind | Range | Writes |
|---|---|---|
| `date` | month 1–12, day 1 to that month's length (29 for February) | `MM-DD` |
| `easter` | offset −99 to 99 | `easter`, `easter -2`, `easter 1` |
| `weekday`, one month, nth 1–4 | | `1st monday in June`: lower-case weekday, English month name capitalised |
| `weekday`, one month, `last` | | `monday before 06-01`; December gives `monday before 01-01` |
| `weekday`, `every`, nth 1–5 or `last` | | `last sunday in every month` |
| `everyWeeks` | weeks 1–52, `since` a valid ISO date | `every 2 weeks since 2027-01-07` |

`parseRule` also accepts `week`, a leading `+` on the Easter offset, and any letter case for the weekday and month. For every valid model, `parseRule(buildRule(m))` deep-equals `m`.

`rule-contract.json` is an array of `{ "model": RuleModel, "rule": string, "from": "YYYY-MM-DD", "to": "YYYY-MM-DD", "starts": [ … ] }`. These entries were checked against the engine while planning:

| model | rule | window | starts |
|---|---|---|---|
| date 12/25 | `12-25` | 2026-01-01..2027-12-31 | 2026-12-25, 2027-12-25 |
| easter 0 | `easter` | 2026–2027 | 2026-04-05, 2027-03-28 |
| easter −2 | `easter -2` | 2026–2027 | 2026-04-03, 2027-03-26 |
| easter 1 | `easter 1` | 2026–2027 | 2026-04-06, 2027-03-29 |
| 1st monday June | `1st monday in June` | 2026–2027 | 2026-06-01, 2027-06-07 |
| 2nd tuesday March | `2nd tuesday in March` | 2026–2027 | 2026-03-10, 2027-03-09 |
| last monday May | `monday before 06-01` | 2026–2027 | 2026-05-25, 2027-05-31 |
| last monday December | `monday before 01-01` | 2026–2027 | 2026-12-28, 2027-12-27 |
| 1st monday every | `1st monday in every month` | 2026-01-01..2026-03-31 | 2026-01-05, 2026-02-02, 2026-03-02 |
| last sunday every | `last sunday in every month` | 2026-01-01..2026-03-31 | 2026-01-25, 2026-02-22, 2026-03-29 |
| every 2 weeks | `every 2 weeks since 2027-01-07` | 2027-01-01..2027-02-28 | 2027-01-07, 2027-01-21, 2027-02-04, 2027-02-18 |

- [ ] **Step 1: Write the failing tests.**
  - `rule.test.ts`:
    - for each contract entry, `buildRule(model) === rule` and `parseRule(rule)` deep-equals `model`;
    - incomplete or out-of-range models give null: month 13, day 30 of February, nth 5 for one month, offset 100, weeks 0, an invalid `since`;
    - `parseRule('easter -2 P4D')`, `parseRule('12-25 and 12-26')`, `parseRule('')` and `parseRule('1st monday in june')` give null.
  - `RuleContractTests.cs` (one `[Theory]` over the file):
    - `RuleEvaluator.Evaluate(rule, from, to)` is `Ok`, and its starts equal `starts`.
  - `HolidayMatchingTests`:
    - `IsFixed` is true for `Rule = ""`, `Rule = "  "`, and `RegionHoliday = new() { Region = "CN" }` (no id). A holiday with `Rule = ""` and fixed dates matches on its dates.
    - `HolidayCalendar.Resolve` ignores that blank rule rather than evaluating it.
- [ ] **Step 2: Run** both suites. Expected:
  - the client fails on the missing module;
  - the C# contract test fails on the missing file;
  - `IsFixed` fails for blank rules.
- [ ] **Step 3: Implement.**
  - Write `rule.ts` and the JSON.
  - Add the `<None Include="..\..\OpenOrClosed\Client\src\holidays\rule-contract.json" Link="Holidays\rule-contract.json" CopyToOutputDirectory="PreserveNewest" />` item to both test projects (the V17 path is `..\..\OpenOrClosed\…` as well).
  - `IsFixed` treats a blank `Rule`, and a `RegionHoliday` missing a non-blank `Region` or `Id`, as absent. `HolidayCalendar` uses the same test for choosing a holiday's branch.
- [ ] **Step 4: Run** both suites. Expected: all pass.
- [ ] **Step 5: Commit** `feat: rule strings the editor writes, pinned against the engine; blank rules count as fixed (#91)`

### Task 3: The registry client

**Files:**
- Create:
  - `OpenOrClosed/Client/src/holiday-registry/holiday-registry.ts` (types, the token, and the plain `OocHolidayRegistryClient`);
  - `holiday-registry.http.ts` (the default `send`, with `umbHttpClient` and `tryExecute`);
  - `holiday-registry.context.ts` (`OocHolidayRegistryContext extends UmbContextBase`, exported as `api`);
  - `manifest.ts`
  - `holiday-registry.test.ts`
- Modify: `OpenOrClosed/Client/src/bundle.manifests.ts` (add the manifests, after localisation)

**Interfaces:**
- Produces:

```ts
export interface OocRegion { path: string; code: string; name: string; children: OocRegion[] }
export interface OocRegionHoliday { id: string; name: string; start: string; end: string; type: string; substitute: boolean }
export interface OocHolidayPreviewRequest { rule?: string; regionHoliday?: RegionHolidayReference; daysBefore: number; daysAfter: number; years: number; from?: string }
export interface OocHolidayPreview { status: 'ok' | 'unsupported' | 'invalid' | 'missing'; reason: string | null; occurrences: Array<{ start: string; end: string }> }
export interface OocHolidayRegistry {
    regions(): Promise<OocRegion[]>;
    regionHolidays(path: string, from: string, to: string): Promise<OocRegionHoliday[]>;
    preview(request: OocHolidayPreviewRequest): Promise<OocHolidayPreview>;
}
export const OOC_HOLIDAY_REGISTRY_CONTEXT = new UmbContextToken<OocHolidayRegistry>('OpenOrClosed.Context.HolidayRegistry');
export type OocRegistrySend = (request: { method: 'GET' | 'POST'; url: string; query?: Record<string, string>; body?: unknown }) => Promise<unknown>;
export class OocHolidayRegistryClient implements OocHolidayRegistry { constructor(send: OocRegistrySend) }
export function findRegion(tree: OocRegion[], path: string): OocRegion | undefined; // case-insensitive
```

Other requirements:
- **URLs:** `/umbraco/management/api/v1/open-or-closed/holidays/regions`, `…/regions/${encodeURIComponent(path)}`, and `…/preview`.
- **Failures:** `send` rejects on any failure. `tryExecute` gets `{ disableNotifications: true }`, because the elements show their own error.
- **`regions()` caching:** one promise for the session; a rejected one is forgotten so the next call retries.
- **`regionHolidays` caching:** results are cached by `path|from|to`, at most 50 entries, oldest dropped first.
- **`preview`** is never cached.
- **Manifest:** `{ type: 'globalContext', alias: 'OpenOrClosed.GlobalContext.HolidayRegistry', name: 'Open Or Closed Holiday Registry', api: () => import('./holiday-registry.context.js') }`.
- **Context:** the context class creates an `OocHolidayRegistryClient` with the `send` imported from `holiday-registry.http.ts`, and delegates to it.

- [ ] **Step 1: Write the failing tests** (`holiday-registry.test.ts`, node, with a fake `send`):
  - the region path is encoded (`AU/VIC` → `regions/AU%2FVIC`) and the query is `{ from, to }`;
  - the preview body is posted as given;
  - `regions()` is cached; after a rejection, the next call retries;
  - the `regionHolidays` cache keeps 50 entries and drops the oldest;
  - `findRegion(tree, 'au/vic')` finds the nested node;
  - `en.test.ts`'s manifest import keeps working when it imports `holiday-registry/manifest.ts` too. Add it to that test's imports.
- [ ] **Step 2: Run** `npm test`. Expected: fails on the missing module.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass, and the build has no type errors.
- [ ] **Step 5: Commit** `feat(client): a backoffice client for the holiday registry endpoints (#91)`

### Task 4: Region picker and the Default region setting

**Files:**
- Create:
  - `OpenOrClosed/Client/src/holiday-registry/ooc-region-picker.element.ts`, `.element.test.ts`
  - `OpenOrClosed/Client/src/holidays/ooc-property-editor-ui-holiday-region.element.ts`, `.element.test.ts`
  - `OpenOrClosed/Client/src/test/fake-registry.ts`
- Modify:
  - `OpenOrClosed/Client/src/holidays/manifest.ts`
  - `src/localization/en.ts`
  - `OpenOrClosed/Constants/PropertyEditors.cs`
  - `OpenOrClosed/PropertyValueConverters/HolidaysConverter.cs`
  - `tests/OpenOrClosed.Tests/DeliveryApi/HolidaysDeliveryApiTests.cs`

**Interfaces:**
- Consumes: `OOC_HOLIDAY_REGISTRY_CONTEXT`, `findRegion` (Task 3).
- Produces:
  - **`<ooc-region-picker>`:**
    - properties: `.value: string` (a path, or `''`), `.allowNone: boolean`;
    - event: `region-change`, a `CustomEvent<{ value: string }>` that bubbles but isn't composed.
    - It shows up to three `uui-combobox`es, labelled `regionCountry`, `regionState` and `regionSubregion`, each with search.
    - A lower level appears when the chosen node has children. Its first option is `regionWhole(name)`, which keeps the parent's path.
    - With `allowNone`, the country list starts with `regionNone` (`''`).
    - Countries are sorted by `localeCompare` on name.
    - On a registry failure it shows `registryUnavailable` and the stored path as text.
  - **`fake-registry.ts`:** `provideFakeRegistry(host, { regions?, holidays?: Record<path, OocRegionHoliday[]>, preview?, fail? })` returns `{ calls, resolveLater }` for ordering tests. It's built on `UmbContextProvider`, like `fake-dataset.ts`. It includes a small AU and CN tree and AU/VIC data:
    - `christmas-day` 2026-12-25, public;
    - `boxing-day` 2026-12-26, public;
    - `boxing-day-substitute` 2026-12-28, public, substitute, named "Boxing Day";
    - `term-4-holidays` 2026-12-19..2026-12-30, school;
    - `new-year-s-day` 2027-01-01, public.
  - **Settings UI `OpenOrClosed.PropertyEditorUi.HolidayRegion`:** element `ooc-property-editor-ui-holiday-region`. It wraps the picker with `allowNone`, stores a string, and dispatches `UmbChangeEvent`.
    - Its manifest has no `propertyEditorSchemaAlias`, like Preset Hours.
    - The Holidays settings gain `{ alias: 'defaultRegion', label: '#openOrClosed_settingDefaultRegion', description: '{#openOrClosed_settingDefaultRegionDescription}', propertyEditorUiAlias: 'OpenOrClosed.PropertyEditorUi.HolidayRegion' }` after `presetHours`.
  - **Server:**
    - `PreValues.DefaultRegion = "defaultRegion"`.
    - `HolidaysConverter.Project` gains a trailing `string? defaultRegion = null`. When `stored?.Region` is null and `defaultRegion` isn't blank, the projected `Region` is `defaultRegion`. A null `stored` is treated as an empty schedule when a default region applies.
    - `ProjectInZone` passes `DataTypeConfig.Text(propertyType, PreValues.DefaultRegion)`.
- New text:

| Key | English |
|---|---|
| `settingDefaultRegion` | Default Region |
| `settingDefaultRegionDescription` | The region a new value starts with, so editors on a single-country site needn't choose. Editors can change it per value. |
| `regionCountry` | Country |
| `regionState` | State or region |
| `regionSubregion` | Region |
| `regionWhole(name)` | All of ${name} |
| `regionNone` | No region |
| `registryUnavailable` | Public holiday data couldn't be loaded. What is saved is shown; try again later. |

- [ ] **Step 1: Write the failing tests.**
  - Picker:
    - choosing Australia then Victoria emits `AU` then `AU/VIC`;
    - choosing "All of Australia" emits `AU`;
    - value `au/vic` shows both levels selected;
    - `allowNone` and "No region" emit `''`;
    - a failing registry shows `registryUnavailable` and the text `AU/VIC`;
    - setting `.value` never emits.
  - Settings UI: picking dispatches one `UmbChangeEvent`; mounting dispatches none.
  - C#:
    - `Project_UsesTheDefaultRegion_WhenTheValueHasNone`: `Region` null with default `AU/VIC` → `Region` `AU/VIC` and Upcoming has `christmas-day`.
    - `Project_EmptyRegion_MeansNone`: `Region ""` with a default → no region entries.
    - `Project_NullValue_WithDefaultRegion`: Upcoming has `christmas-day`.
    - `ConvertIntermediate_ReadsDefaultRegionFromTheDataType`: `PropertyTypeStub.For(…, new() { ["defaultRegion"] = "AU/VIC" })`.
- [ ] **Step 2: Run** both suites. Expected: they fail on the missing elements and the missing parameter.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** both suites and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat: region picker and the Default region data type setting (#91)`

### Task 5: The Public holidays section

**Files:**
- Create: `OpenOrClosed/Client/src/holidays/ooc-public-holidays.element.ts`, `.element.test.ts`
- Modify: `OpenOrClosed/Client/src/holidays/ooc-holidays.element.ts`, `ooc-holidays.element.test.ts`, `holiday-modal.token.ts` (add the `region?` field and its type, as Task 6 describes; the dialog ignores it until Task 6), `src/localization/en.ts`

**Interfaces:**
- Consumes:
  - Task 1's `withOverride`, `overrideFor`, `isRegionHolidayEnabled`, `holidayForRegionRow` and `overrideFromRegionHoliday`;
  - Task 3's registry;
  - Task 4's picker;
  - `OOC_HOLIDAY_MODAL` with `region` data. This task adds the field to the token's type and passes it; Task 6 makes the dialog use it.
- Produces: `<ooc-public-holidays>`.
  - **Properties:** `.region?: string`, `.defaultRegion?: string`, `.overrides: RegionHolidayOverride[]`, `.today: string`, and the modal inputs: `.defaultHours`, `.presetHours`, `.use24Hour`, `.showAppointmentOnly`, `.timeZone`.
  - **Events** (bubble, not composed): `region-change` `{ region: string }` and `overrides-change` `{ overrides: RegionHolidayOverride[] }`.
  - **The holidays shown:**
    - The effective region is `region ?? defaultRegion ?? ''`.
    - It loads `regionHolidays(effective, today, today + 365 days)`.
    - It keeps each id's first occurrence ending on or after today, ordered by start.
    - A row shows when its type is `public`, or its override enables it, or "Show other observances" is on.
  - **Columns:**
    - Holiday: the override's `name`, otherwise the registry name, plus `substituteSuffix` for a substitute.
    - Next: `localize.date` with `{ weekday:'short', day:'numeric', month:'short', year:'numeric', timeZone:'UTC' }`.
    - Observe: a `uui-checkbox` labelled `observeAction(name)`.
    - Hours: enabled rows show the summary (`defaultHolidayHours`, `hoursClosed`, or the custom ranges) with a ✎ button labelled `editRegionHolidayAction(name)`; disabled rows show `normalHours`.
  - **✎** opens `OOC_HOLIDAY_MODAL` with `{ holiday: holidayForRegionRow(row, override), region: { id, name, start, end, type }, … }`. The result goes through `overrideFromRegionHoliday`, then `withOverride`.
  - **The toggle button** (`showOtherObservances` or `hideOtherObservances`) appears only when there are hidden rows.
  - **No effective region:** only the picker shows, with `pickRegionHint`.
  - **`region` absent with a default:** the picker shows the default, with `regionFromDataType` beneath it.
  - **Registry failure:** `registryUnavailable` shows, plus the effective region's path and a read-only list of the overrides (`id`, and observed or not).
  - **Ordering:** each load carries a generation number, and a response for an older generation is dropped.
  - **`ooc-holidays`** renders it between Default holiday hours and the Holidays list, and commits `region` and `regionHolidays` through `_commit`. Its `defaultRegion` comes from the `defaultRegion` config.
- New text:

| Key | English |
|---|---|
| `publicHolidays` | Public holidays |
| `pickRegionHint` | Pick a region to add its public holidays. |
| `regionFromDataType` | The data type's default region |
| `columnHoliday` | Holiday |
| `columnNext` | Next |
| `columnObserve` | Observe |
| `normalHours` | Normal hours |
| `substituteSuffix` | (substitute) |
| `showOtherObservances` | Show other observances |
| `hideOtherObservances` | Hide other observances |
| `observeAction(name)` | Observe ${name} |
| `editRegionHolidayAction(name)` | Edit hours for ${name} |
| `noRegionHolidays` | No public holidays in the next year. |

- [ ] **Step 1: Write the failing tests** (`ooc-holidays.element.test.ts`, with fake timers at `2026-12-20T00:00:00Z`, zone `Australia/Melbourne` and the fake registry):
  - With region `AU/VIC`, the rows read Christmas Day, Boxing Day, "Boxing Day (substitute)", New Year's Day; term 4 is hidden.
  - Show other observances adds term 4, unchecked.
  - Unchecking Boxing Day → one change; the value's `regionHolidays` is `[{ id:'boxing-day', enabled:false }]`. Checking it again → `regionHolidays` is `[]`.
  - Checking term 4 → `[{ id:'term-4-holidays', enabled:true }]`.
  - No `region` and `defaultRegion: 'AU/VIC'` → the rows show, the hint shows, and **0 changes** after 20 ms.
  - A legacy value (no region, no default) → 0 changes; only the picker and hint show.
  - Picking "No region" writes `region: ''`.
  - Switching AU/VIC → CN → AU/VIC with the first response resolved last shows AU/VIC's rows, not CN's.
  - A failing registry → `registryUnavailable`, the text `AU/VIC`, and the override list. "Add holiday" still opens (the existing own-holiday path); no exception.
  - The overrides of a value are kept when the region changes.
- [ ] **Step 2: Run.** Expected: fails on the missing element.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(client): the Public holidays section (#91)`

### Task 6: The preview element and the dialog's region mode

**Files:**
- Create: `OpenOrClosed/Client/src/holidays/ooc-holiday-preview.element.ts`, `.element.test.ts`, `ooc-holiday-modal.element.test.ts`
- Modify: `holiday-modal.token.ts`, `ooc-holiday-modal.element.ts`, `src/localization/en.ts`

**Interfaces:**
- Produces:
  - **`OocHolidayModalData`** gains `region?: OocRegionHolidayModalInfo`, where `OocRegionHolidayModalInfo` is `{ id: string; name: string; start: string; end: string; type: string }`.
    - When `region` is set, the dialog is in region mode. Name and dates are read-only text, with `regionModeHint`.
    - It shows `daysBefore`/`daysAfter` number inputs (0–366), plus the hours mode and custom timeline. There's no Remove button.
    - Save returns the holiday with the edited days and hours.
  - **`<ooc-holiday-preview>`:** property `.request: OocHolidayPreviewRequest | null`.
    - After 300 ms of no change it calls `preview`, unless the request is JSON-equal to the last one sent.
    - It shows up to three occurrences, formatted like the Next column. A range shows as `start – end`.
    - `invalid` shows `previewInvalid(reason)`; `unsupported` shows `previewUnsupported(reason)`; `missing` shows `regionHolidayMissing`; `ok` with no dates shows `previewNone`; a failure shows `registryUnavailable`.
    - Responses to older requests are dropped.
    - A null request clears it.
- New text:

| Key | English |
|---|---|
| `regionModeHint` | Dates come from the public holiday list. You can add extra days and set the hours. |
| `daysBefore` | Extra days before |
| `daysAfter` | Extra days after |
| `previewHeading` | Next dates |
| `previewNone` | No dates in the next three years. |
| `previewInvalid(reason)` | This rule can't be worked out: ${reason} |
| `previewUnsupported(reason)` | The installed HolidayRules engine doesn't support this rule yet: ${reason} |
| `regionHolidayMissing` | This holiday is no longer in that region's list, so it has no dates. It is kept in case it returns. |

- [ ] **Step 1: Write the failing tests.**
  - **Preview** (fake timers, fake registry):
    - one call 300 ms after two quick changes;
    - three dates rendered;
    - the reason shows for `invalid`;
    - `missing` shows the warning;
    - a failure shows the error;
    - a stale response is ignored;
    - an identical request isn't re-sent.
  - **Modal:**
    - mount `ooc-holiday-modal` with `.data` set, and spy on `updateValue` and `_submitModal` with `vi.spyOn`; don't set `modalContext`;
    - region mode shows the name as text (no `uui-input` for it), shows no Remove button, and saving after setting days after to 2 returns `daysAfter: 2` and the hours mode;
    - own mode is unchanged (the existing fields render, and Save validates as before).
- [ ] **Step 2: Run.** Expected: fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(client): holiday preview and the dialog's region mode (#91)`

### Task 7: The dialog's rule mode

**Files:**
- Modify: `ooc-holiday-modal.element.ts`, `ooc-holiday-modal.element.test.ts`, `holiday.ts` (error codes), `src/localization/en.ts`, `src/localization/en.test.ts`

**Interfaces:**
- Consumes: Task 2's `buildRule` and `parseRule`, and Task 6's preview.
- Produces:
  - **The Dates choice:** a `uui-button-group` with `datesFixed`, `datesRule` and `datesRegionHoliday`. The *A public holiday* choice renders in Task 8; here it shows nothing.
  - **Rule kinds:** a `uui-select` with `ruleKindDate`, `ruleKindEaster`, `ruleKindWeekday` and `ruleKindEveryWeeks`, each with its own controls:
    - date: month and day;
    - Easter: an offset, with `ruleEasterOffsetHint`;
    - weekday: which (`ruleOrdinal1`–`4`, plus `5` only with every month, and `ruleLast`), the weekday, and the month or `ruleEveryMonth`;
    - every N weeks: the number of weeks and a since date.
  - **Labels:** month and weekday names come from `localize.date` (`{ month:'long' }` and `{ weekday:'long' }`, UTC).
  - **A stored rule `parseRule` can't read:** it shows `ruleCustom(rule)` and keeps the raw string until the editor picks a kind.
  - **Days and preview:** rule mode shows days before and after, and the preview with `{ rule, daysBefore, daysAfter, years: 3, from: today }`.
  - **New error code** `ruleIncomplete` (`HolidayError`), raised by Save when `buildRule` gives null.
  - **Save for a rule holiday:** `{ …, rule, repeatYearly: false, start, end }`, keeping the fixed fields' valid dates, with no `regionHoliday`.
  - **Save for a fixed holiday:** no `rule` and no `regionHoliday` keys.
  - Opening a rule holiday selects *A rule* with the parsed kind.
- New text:

| Key | English |
|---|---|
| `fieldDates` | Dates |
| `datesFixed` | Fixed dates |
| `datesRule` | A rule |
| `datesRegionHoliday` | A public holiday |
| `ruleKind` | Repeats |
| `ruleKindDate` | Same date each year |
| `ruleKindEaster` | Days around Easter |
| `ruleKindWeekday` | Weekday of a month |
| `ruleKindEveryWeeks` | Every N weeks |
| `ruleMonth` | Month |
| `ruleDay` | Day |
| `ruleEasterOffset` | Days from Easter Sunday |
| `ruleEasterOffsetHint` | Negative numbers are before Easter: -2 is Good Friday. |
| `ruleWhich` | Which |
| `ruleWeekday` | Weekday |
| `ruleEveryMonth` | Every month |
| `ruleOrdinal1`–`ruleOrdinal5` | 1st, 2nd, 3rd, 4th, 5th |
| `ruleLast` | Last |
| `ruleWeeks` | Every how many weeks |
| `ruleSince` | Starting on |
| `ruleCustom(rule)` | This holiday uses a rule this dialog can't show: ${rule}. It is kept unless you choose a kind above. |
| `errorRuleIncomplete` | Finish the rule: every field is needed. |

- [ ] **Step 1: Write the failing tests** (modal):
  - choosing *A rule*, then *Days around Easter*, offset −2, days after 3, Save → `rule: 'easter -2'`, `daysAfter: 3`, no `regionHoliday`;
  - each kind's controls produce the contract string. Pick three: the weekday `last monday` of May → `monday before 06-01`; every month → `last sunday in every month`; every 2 weeks since 2027-01-07.
  - opening `rule: '2nd tuesday in March'` shows the weekday kind with 2nd, Tuesday and March selected;
  - opening `rule: 'easter -2 P4D'` shows `ruleCustom`, and saving without changes returns `rule: 'easter -2 P4D'` unchanged;
  - switching from a rule back to *Fixed dates* and saving returns a holiday with no `rule` key;
  - an incomplete rule (the weekday kind with no weekday) → `errorRuleIncomplete`, and no submit;
  - the preview gets `{ rule:'easter -2', daysBefore:0, daysAfter:3, years:3, from:<today> }`;
  - `en.test.ts` covers the new `HolidayError` codes `ruleIncomplete` and `regionHolidayRequired` through its existing every-code check.
- [ ] **Step 2: Run.** Expected: fails.
- [ ] **Step 3: Implement.** Add both error codes and both texts in this task, although Task 8 is the first to raise `regionHolidayRequired`. That keeps `en.test.ts` green. `errorRegionHolidayRequired` is "Choose a region and one of its holidays."
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(client): rule holidays in the holiday dialog (#91)`

### Task 8: The dialog's *A public holiday* mode

**Files:**
- Modify: `ooc-holiday-modal.element.ts`, `ooc-holiday-modal.element.test.ts`, `src/localization/en.ts`

**Interfaces:**
- Consumes: Task 4's picker (without `allowNone`), Task 3's registry, and Task 6's preview.
- Produces:
  - **Picking:** *A public holiday* shows the region picker, then a `uui-select` labelled `regionHolidayPick`. It lists `regionHolidays(path, today, today + 5 years − 1 day)`: every type, one entry per id (its first occurrence), ordered by start, each labelled with its name and next date.
  - **The name:** choosing a holiday fills it when it's blank or still equals the last name filled in automatically.
  - **A stored reference whose id isn't listed** (or whose region is unknown): the select keeps the stored id as an option, and `regionHolidayMissing` shows. Saving is still allowed.
  - **Days and preview:** this mode also shows days before and after, and the preview with `{ regionHoliday, daysBefore, daysAfter, years: 3, from: today }`.
  - **Save:** `{ …, regionHoliday: { region, id }, repeatYearly: false }` with no `rule`. With no region or id it raises `regionHolidayRequired`.
- New text:

| Key | English |
|---|---|
| `regionHolidayPick` | Holiday |
| `regionHolidayChoose` | Choose a holiday |

- [ ] **Step 1: Write the failing tests** (modal, fake registry with CN listing `spring-festival` "Spring Festival" 2027-02-06):
  - choose *A public holiday* → China → Spring Festival → the name fills with "Spring Festival". Save → `regionHoliday: { region:'CN', id:'spring-festival' }`, no `rule`;
  - a name the editor typed isn't overwritten;
  - opening `{ region:'CN', id:'gone' }` shows the warning and keeps `gone` selected, and Save returns it unchanged;
  - Save with no holiday chosen → `errorRegionHolidayRequired`;
  - the preview request carries the reference.
- [ ] **Step 2: Run.** Expected: fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(client): pick a holiday from any region's list (#91)`

### Task 9: The holiday list for rule and region-reference holidays

**Files:**
- Modify: `ooc-holidays.element.ts`, `ooc-holidays.element.test.ts`, `src/localization/en.ts`

**Interfaces:**
- Consumes: Task 2's `parseRule`, and Task 3's registry (`preview` and `regions` with `findRegion`).
- Produces:
  - **The Repeats column** (`columnYearly`'s text becomes "Repeats"):
    - fixed holidays: `general_yes` or `general_no`, as today;
    - rule holidays: in words, via the `repeats*` keys;
    - a rule `parseRule` can't read: `repeatsRule(rule)`;
    - region-reference holidays: `repeatsFromRegion(name)`, with the region's name from `findRegion`, otherwise the path.
  - **The Dates column for rule and region-reference rows:** the next occurrence from `preview({ …, years: 1, from: today })`, formatted like the Next column. It shows `—` when there's none.
  - **A `missing` status** adds `regionHolidayMissing` as a warning under the row's name.
  - **Previews** are cached per row by the request's JSON and refetched only when that changes.
  - **Errors:** a failed preview shows `—`, with nothing thrown.
- New text:

| Key | English |
|---|---|
| `columnYearly` | Repeats (changed from Yearly) |
| `repeatsDate(day, month)` | Every year on ${day} ${month} |
| `repeatsEaster(offset)` | 0 gives "Easter Sunday"; otherwise "${n} day(s) before/after Easter", singular for 1 |
| `repeatsWeekday(which, weekday, month)` | ${which} ${weekday} of ${month} |
| `repeatsOrdinal1`–`repeatsOrdinal5`, `repeatsLast` | First, Second, Third, Fourth, Fifth, Last |
| `repeatsEveryMonth` | every month |
| `repeatsEveryWeeks(weeks, since)` | "Every week from ${since}" for 1, otherwise "Every ${weeks} weeks from ${since}" |
| `repeatsRule(rule)` | Rule: ${rule} |
| `repeatsFromRegion(name)` | From ${name}'s public holidays |

  The weekday is lower-case mid-sentence, as `localize.date` gives it in English. So `last sunday in every month` reads "Last Sunday of every month".

- [ ] **Step 1: Write the failing tests:**
  - a rule row shows "Last Sunday of every month" and the next date from the fake preview;
  - `easter -2` shows "2 days before Easter";
  - a `regionHoliday` to CN shows "From China's public holidays";
  - a `missing` preview shows the warning under the name;
  - Remove expired keeps rule and region-reference rows;
  - a failing registry shows `—` and the fixed rows still edit;
  - mounting dispatches 0 changes.
- [ ] **Step 2: Run.** Expected: fails.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `npm test` and `npm run build`. Expected: all pass.
- [ ] **Step 5: Commit** `feat(client): show rule and region-reference holidays in the list (#91)`

### Task 10: Docs, build and final checks

**Files:**
- Modify: `README.md` (Holidays section), `README.nuget.md`, and `OpenOrClosed/wwwroot/App_Plugins/OpenOrClosed/*` (the build output, if it's tracked — check with `git ls-files`)

- [ ] **Step 1: Docs.** Under Holidays in `README.md`:
  - **Public holidays:** a region; switching holidays off; hours; other observances; the Default region setting.
  - **Rule holidays:** the four kinds, with extra days.
  - **A public holiday from any region**, kept as a reference.
  - **Settings:** an `appsettings.json` block for `OpenOrClosed:Holidays`, with `Source` (`Rules`/`Dates`), `RegistryUrl`, `RefreshInterval` and `Offline`, their defaults, and that registry files are cached in `umbraco/Data/OpenOrClosed/Holidays`. Credit "Holiday data: HolidayRules (CC BY-SA 4.0), from date-holidays".
  - Give `README.nuget.md` a two-line summary.
- [ ] **Step 2: Build everything.**
  - `npm test` and `npm run build`;
  - `dotnet build OpenOrClosed.slnx -c Release`;
  - both server suites in Release.

  Expected: all pass, and no new warnings beyond NU1902/NU1903.
- [ ] **Step 3: Smoke-run the 19 test site.**
  - Start the site. The backoffice bundle loads without console errors.
  - `GET /App_Plugins/OpenOrClosed/open-or-closed.js` returns 200.
  - Stop only the process you started.
  - `git checkout -- OpenOrClosed.TestSite.V19/appsettings.json`
- [ ] **Step 4: Write the manual checklist** for the maintainer into the final message. These are the spec's steps, on the 17 and 19 test sites:
  - pick AU-VIC;
  - switch Boxing Day off;
  - add "Easter long weekend" (Easter −2, 3 extra days after);
  - add Chinese New Year from China's list;
  - check the Delivery API's `upcoming`.
- [ ] **Step 5: Commit** `docs: public holidays, rule holidays and registry settings (#91)`
