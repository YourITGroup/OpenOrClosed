# Umbraco 19 Flavour Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a `19.x.y` OpenOrClosed package for Umbraco 19 on `net11.0`, built from the same commit as the unchanged `17.x.y` package (Umbraco 17 and 18, `net10.0`).

**Architecture:** One project file per flavour in `OpenOrClosed/`, sharing `OpenOrClosed/OpenOrClosed.props`; `OpenOrClosed/Directory.Build.props` gives each project its own `obj/` and `bin/`. Today's project moves to `OpenOrClosed.V17.csproj`; `OpenOrClosed.csproj` becomes the 19 flavour. `build.proj` (ported from Our.Umbraco.GMaps) maps each major to its project and test site, and CI runs one leg per major through `build.sh`.

**Tech Stack:** .NET 10 + .NET 11 SDKs, MSBuild, Umbraco CMS 17/18/19, xUnit, Vite/Vitest client, Python 3 seed scripts, GitHub Actions.

**Spec:** `docs/superpowers/specs/2026-12-13-umbraco-19-flavour-design.md`

**Reference implementation:** `~/Source/GitHub/Our.Umbraco.GMaps` — `build.proj`, `build.sh`, `build.ps1`, `Our.Umbraco.GMaps/Directory.Build.props`, `Our.Umbraco.GMaps/Our.Umbraco.GMaps.props`, `.github/workflows/build.yml`, `.github/workflows/release.yml`, `Docs/multi-version-support.md`. Port from these; do not invent a different shape.

## Global Constraints

- 19 flavour (`OpenOrClosed/OpenOrClosed.csproj`): `net11.0`, `Umbraco.Cms.Web.Website` `[19.0.0,20.0.0)`, `<Version>19.0.0</Version>`, `Product` "OpenOrClosed for Umbraco 19", `PackageReleaseNotes` "Targeting Umbraco 19", `DefineConstants` `UMBRACO_19`.
- 17 flavour (`OpenOrClosed/OpenOrClosed.V17.csproj`): `net10.0`, `Umbraco.Cms.Web.Website` `[17.0.0,19)`, `<Version>17.4.0</Version>`, `Product` "OpenOrClosed for Umbraco 17", `PackageReleaseNotes` "Targeting Umbraco 17 and 18", `DefineConstants` `UMBRACO_17`.
- Both flavours: `AssemblyName`, `RootNamespace` and `PackageId` are `OpenOrClosed` (set in the props file).
- No `#if UMBRACO_19` (or any flavour `#if`). If one seems necessary, stop and raise it.
- The 17 nupkg's file list is identical to the pre-change baseline; its nuspec differs only in `<repository … commit="…">`.
- Client untouched: `@umbraco-cms/backoffice` stays `^17.0.0`; `package.json` version unchanged.
- No `global.json`.
- Local SDK: prefix every `dotnet`/`./build.sh` command with `export PATH=/usr/local/share/dotnet:$PATH DOTNET_ROOT=/usr/local/share/dotnet;` and confirm `dotnet --list-sdks` shows `10.0.401` and `11.0.101`. Do not set `DOTNET_ROLL_FORWARD`.
- Never stage `OpenOrClosed.TestSite/umbraco/Data/Umbraco.sqlite.db` (it is modified locally). Stage files by path; never `git add -A` or `git add .`.
- Commits end with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
- Do not push, and do not open a PR. The controller asks the user first.
- Scratch files go in `/private/tmp/claude-501/s/145374061010/scratchpad`.

## Review Focus

1. **The 17 package silently changing** when its content moves into the props file: the assembly or package becomes `OpenOrClosed.V17`, the `App_Plugins` static web assets go missing, or the README and logo are no longer packed. Task 1 diffs the file list and nuspec against a baseline packed before any edit.
2. **`obj/` collisions** between two projects in one directory. A stale `OpenOrClosed/obj/project.assets.json` restored for `net10.0` would be picked up by the `net11.0` project. Task 1 deletes `OpenOrClosed/obj` and `OpenOrClosed/bin` and builds with `--clean`.
3. **Tests passing on one framework only**, or the `net11.0` run silently testing the V17 assembly. Task 2 requires two `Passed!` lines with equal totals, and checks that the `net11.0` output folder holds the `net11.0` `OpenOrClosed.dll`.
4. **The client or seed hitting something that changed in Umbraco 19**: a moved backoffice symbol, or a different Management API payload. Task 3 runs the seed against the 19 site and does a click-through with the browser console open.
5. **The release's `17` leg republishing or failing because `v17.4.0` already exists**, or the `19` leg skipping `19.0.0`. Task 4 runs the "already released" lookup by hand against the live repository for both tags.

---

### Task 1: Split the 17 flavour out and make the default project 19

**Files:**
- Create: `OpenOrClosed/OpenOrClosed.props`, `OpenOrClosed/Directory.Build.props`, `OpenOrClosed/OpenOrClosed.V17.csproj`
- Create: `build.proj`, `build.sh` (executable, `git update-index --chmod=+x`), `build.ps1`
- Modify: `OpenOrClosed/OpenOrClosed.csproj`
- Modify: `OpenOrClosed.slnx` (add `OpenOrClosed/OpenOrClosed.V17.csproj`), `OpenOrClosed.Release.slnx` (add `OpenOrClosed/OpenOrClosed.V17.csproj`)
- Modify: `OpenOrClosed.TestSite/OpenOrClosed.TestSite.csproj:23` (`ProjectReference` → `../OpenOrClosed/OpenOrClosed.V17.csproj`)
- Modify: `.gitignore` (add `/build-out/`)

**Interfaces:**
- Produces: `PackageFlavour` rows: `17` → `OpenOrClosed/OpenOrClosed.V17.csproj` with site `OpenOrClosed.TestSite/OpenOrClosed.TestSite.csproj`; `19` → `OpenOrClosed/OpenOrClosed.csproj` with site `OpenOrClosed.TestSite.V19/OpenOrClosed.TestSite.V19.csproj` (the site is created in Task 3). `ClientDir` = `OpenOrClosed/Client`, `ClientOutputDir` = `OpenOrClosed/wwwroot/App_Plugins/OpenOrClosed`. `dotnet msbuild build.proj -t:PrintVersion -p:UmbracoMajors=19 -nologo -v:m` prints `19.0.0`; with `17` it prints `17.4.0`. `build.sh` takes the same flags as GMaps' (`--major <17|19|all>`, `-c`, `-o`, `--no-client`, `--npm-install`, `--no-pack`, `--sites`, `--clean`, `-v`, `-t`, `-h`). `build.ps1` takes `-Major 17, 19, or all` plus GMaps' other parameters.

- [ ] **Step 1: Capture the baseline** (before any edit)

```bash
S=/private/tmp/claude-501/s/145374061010/scratchpad
(cd OpenOrClosed/Client && npm ci && npm run build)
dotnet pack OpenOrClosed/OpenOrClosed.csproj -c Release -o $S/baseline
for f in $S/baseline/*.nupkg; do unzip -Z1 "$f" | sort > "$f.files"; unzip -p "$f" '*.nuspec' > "$f.nuspec"; done
```
Expected: `$S/baseline/OpenOrClosed.17.4.0.nupkg` with `.files` and `.nuspec` beside it.

- [ ] **Step 2: Make the edits listed under Files.**
  - `OpenOrClosed.props`: everything common from today's `OpenOrClosed.csproj` (the SDK properties `Nullable`, `ImplicitUsings`, `AddRazorSupportForMvc`, `StaticWebAssetBasePath`, `EnableDefaultContentItems`; all package metadata except `Version`, `Product` and `PackageReleaseNotes`; `InternalsVisibleTo`; `Content Remove="Client\**"`; the `umbraco-package.json` `None` item; the logo and `README.nuget.md` pack items, with paths still relative to `OpenOrClosed/`), plus `AssemblyName`, `RootNamespace` and `PackageId` = `OpenOrClosed`. No `TargetFramework` and no `PackageReference`.
  - `Directory.Build.props`: GMaps' `Our.Umbraco.GMaps/Directory.Build.props` verbatim (comment text may name OpenOrClosed).
  - `OpenOrClosed.V17.csproj` and `OpenOrClosed.csproj`: `Microsoft.NET.Sdk.Razor`, `<Import Project="OpenOrClosed.props" />`, then the per-flavour values from Global Constraints and the `Umbraco.Cms.Web.Website` `PackageReference`. Each gets a header comment naming its flavour and pointing at `docs/multi-version-support.md` (mirror GMaps' project files).
  - `build.proj`, `build.sh`, `build.ps1`: GMaps' files with the product name, paths and the two `PackageFlavour` rows changed. Keep `PrintVersion`'s check that a flavour's version starts with `<major>.`.

- [ ] **Step 3: Clean build both flavours and the 17 test site**

```bash
rm -rf OpenOrClosed/obj OpenOrClosed/bin
./build.sh --clean --major 17 --sites --output ./build-out
./build.sh --major 19 --no-client --output ./build-out
for m in 17 19; do dotnet msbuild build.proj -t:PrintVersion -p:UmbracoMajors=$m -nologo -v:m; done
./build.sh --help
```
Expected: `build-out/OpenOrClosed.17.4.0.nupkg` and `build-out/OpenOrClosed.19.0.0.nupkg` (plus `.snupkg`s); the 17 test site builds with no NU1201; `PrintVersion` prints `17.4.0` then `19.0.0`; help lists `--major <17|19|all>`. `ls OpenOrClosed/obj` shows `OpenOrClosed/` and `OpenOrClosed.V17/` subfolders and no loose `project.assets.json`. The 19 site does not exist yet, so `--sites` is not used for 19 here.

- [ ] **Step 4: Compare against the baseline**

```bash
S=/private/tmp/claude-501/s/145374061010/scratchpad
for f in build-out/*.nupkg; do unzip -Z1 "$f" | sort > "$S/$(basename $f).files"; unzip -p "$f" '*.nuspec' > "$S/$(basename $f).nuspec"; done
diff $S/baseline/OpenOrClosed.17.4.0.nupkg.files $S/OpenOrClosed.17.4.0.nupkg.files
diff $S/baseline/OpenOrClosed.17.4.0.nupkg.nuspec $S/OpenOrClosed.17.4.0.nupkg.nuspec
diff <(sed 's#lib/net10.0/#lib/net11.0/#' $S/OpenOrClosed.17.4.0.nupkg.files) $S/OpenOrClosed.19.0.0.nupkg.files
grep -n 'targetFramework\|Umbraco.Cms.Web.Website' $S/OpenOrClosed.19.0.0.nupkg.nuspec
```
Expected: the first diff is empty; the second differs only in the `commit="…"` attribute of `<repository>`; the third is empty; the grep shows `<group targetFramework="net11.0">` and `version="[19.0.0, 20.0.0)"`. Also confirm both packages contain `staticwebassets/App_Plugins/OpenOrClosed/…` entries and `lib/<tfm>/OpenOrClosed.dll`.

- [ ] **Step 5: Commit**

```bash
git add OpenOrClosed/OpenOrClosed.props OpenOrClosed/Directory.Build.props OpenOrClosed/OpenOrClosed.V17.csproj OpenOrClosed/OpenOrClosed.csproj build.proj build.sh build.ps1 OpenOrClosed.slnx OpenOrClosed.Release.slnx OpenOrClosed.TestSite/OpenOrClosed.TestSite.csproj .gitignore
git commit -m "feat(build): add the Umbraco 19 flavour on net11.0; move 17 to V17.csproj"
```

### Task 2: Run the .NET tests against both flavours

**Files:**
- Modify: `tests/OpenOrClosed.Tests/OpenOrClosed.Tests.csproj`

**Interfaces:**
- Consumes: `OpenOrClosed/OpenOrClosed.V17.csproj` (`net10.0`) and `OpenOrClosed/OpenOrClosed.csproj` (`net11.0`) from Task 1.

- [ ] **Step 1: Change the test project** to `<TargetFrameworks>net10.0;net11.0</TargetFrameworks>`. Replace the single `ProjectReference` with two, conditioned on `'$(TargetFramework)'`: `net10.0` → `..\..\OpenOrClosed\OpenOrClosed.V17.csproj`, `net11.0` → `..\..\OpenOrClosed\OpenOrClosed.csproj`.

- [ ] **Step 2: Run the tests**

Run: `dotnet test tests/OpenOrClosed.Tests -c Release`
Expected: two `Passed!` lines, one ending `(net10.0)` and one `(net11.0)`, each `Failed: 0` with the same total (269 at time of writing). If a test package does not support `net11.0`, bump that package only and say so in the commit message.

- [ ] **Step 3: Confirm each framework tests its own flavour**

Run: `for t in net10.0 net11.0; do strings tests/OpenOrClosed.Tests/bin/Release/$t/OpenOrClosed.dll | grep -m1 -o 'Umbraco 1[79]'; done`
Expected: `Umbraco 17` for `net10.0`, `Umbraco 19` for `net11.0` (from the `Product` attribute). If `strings` finds nothing, compare `AssemblyInformationalVersion` (`17.4.0…` vs `19.0.0…`) instead.

- [ ] **Step 4: Commit**

```bash
git add tests/OpenOrClosed.Tests/OpenOrClosed.Tests.csproj
git commit -m "test: run the .NET tests against the 17 and 19 flavours"
```

### Task 3: Umbraco 19 test site and seed support

**Files:**
- Create: `OpenOrClosed.TestSite.V19/` from these tracked files of `OpenOrClosed.TestSite/`: `.gitignore`, `OpenOrClosed.TestSite.csproj` (renamed `OpenOrClosed.TestSite.V19.csproj`), `Program.cs`, `Properties/launchSettings.json`, `Views/_ViewImports.cshtml`, `Views/tzLocation.cshtml`, `appsettings.json`, `appsettings.Development.json`, `wwwroot/favicon.ico`. Do not copy `Views/Test.cshtml`, `uSync/`, `seed/` or `umbraco/Data/`.
- Modify: `OpenOrClosed.TestSite/seed/auth.py`, `OpenOrClosed.TestSite/seed/README.md`, and `OpenOrClosed.TestSite/seed/seed_time_zones.py` only if a 19 payload differs
- Modify: `OpenOrClosed.slnx` (add `OpenOrClosed.TestSite.V19/OpenOrClosed.TestSite.V19.csproj`), `.gitignore` (add V19 equivalents of the `OpenOrClosed.TestSite/appsettings-schema.*` and `OpenOrClosed.TestSite/umbraco-package-schema.json` lines)

**Interfaces:**
- Consumes: `OpenOrClosed/OpenOrClosed.csproj` (19) from Task 1; the `PackageFlavour` 19 row already points at this site's path.
- Produces: environment variable `OOC_TESTSITE`, the site directory name: `OpenOrClosed.TestSite` (the default) or `OpenOrClosed.TestSite.V19`. `auth.SITE` becomes `<repo root>/$OOC_TESTSITE`. `auth.BASE` defaults to the first `https://` URL in that site's `Properties/launchSettings.json` profile `Umbraco.Web.UI`. `OOC_TESTSITE_URL` still overrides `BASE`.

- [ ] **Step 1: Create the site.** In the csproj: `net11.0`; `Umbraco.Cms` and `Umbraco.Cms.DevelopmentMode.Backoffice` at the newest `19.0.x` on nuget.org (`dotnet package search Umbraco.Cms --exact-match` lists them); `Microsoft.ICU.ICU4C.Runtime` as in the 18 site; `ProjectReference` → `../OpenOrClosed/OpenOrClosed.csproj`. In `launchSettings.json`: `https://localhost:44379;http://localhost:1782`, with `iisSettings` `http://localhost:1782` and `sslPort` `44379`. In `appsettings.json`: a new `Umbraco:CMS:Global:Id` GUID. Keep the unattended install settings and `DeliveryApi` `Enabled`/`PublicAccess` true. The copied `.gitignore` already ignores `/umbraco/Data/*.sqlite.db`. Check that with `git check-ignore -v OpenOrClosed.TestSite.V19/umbraco/Data/Umbraco.sqlite.db` after the first run.

- [ ] **Step 2: Teach the seed to choose a site** (see Interfaces). Then update `seed/README.md` with a "Seeding the Umbraco 19 site" section: `OOC_TESTSITE=OpenOrClosed.TestSite.V19 python3 OpenOrClosed.TestSite/seed/seed_time_zones.py`.

- [ ] **Step 3: Build every flavour with its site**

Run: `./build.sh --clean --sites --output ./build-out`, then `cd OpenOrClosed/Client && npm test && npm run build`
Expected: two nupkgs and two sites build; client tests pass (330 at time of writing).

- [ ] **Step 4: Run the 19 site and seed it**

Run (background): `dotnet run --project OpenOrClosed.TestSite.V19 --launch-profile Umbraco.Web.UI`. Wait for `Now listening on: https://localhost:44379`. Then run `OOC_TESTSITE=OpenOrClosed.TestSite.V19 python3 OpenOrClosed.TestSite/seed/seed_time_zones.py`.
Expected: the unattended install completes and the seed reports 7 published pages. If a Management API call fails on 19, fix the payload per site in `seed_time_zones.py`. Then prove the default still targets the 18 site without touching it: run `python3 -c "import sys; sys.path.insert(0, 'OpenOrClosed.TestSite/seed'); import auth; print(auth.SITE, auth.BASE)"` with no `OOC_TESTSITE` (expected: `…/OpenOrClosed.TestSite https://localhost:44378`), and again with `OOC_TESTSITE=OpenOrClosed.TestSite.V19` (expected: `…/OpenOrClosed.TestSite.V19 https://localhost:44379`). Do not run the seed against the 18 site, and never revert or stage its database.

- [ ] **Step 5: Verify the rendered output and the Delivery API on 19**

Run: `curl -sk https://localhost:44379/<each TZ page path>`. The seed prints the paths. Also run `curl -sk 'https://localhost:44379/umbraco/delivery/api/v2/content?filter=contentType:tzLocation'`.
Expected: every page returns 200 with no `THREW` in the body. The Delivery API shows Sydney `Australia/Sydney` `+11:00`, London `+00:00`, Honolulu `-10:00`. The block NY branch is `America/New_York`. These are the same results as on the 18 site.

- [ ] **Step 6: Backoffice click-through** (the controller does this or hands it to the user; a subagent without a browser reports it as not done)

At `https://localhost:44379/umbraco`, with the browser console open, open a seeded TZ page. Check that Standard Hours, Special Hours, Weekly Hours, Holidays and the Time Zone editor load. Change a value, save, reload: the value persists. Navigate away: there is no "discard changes" prompt. There are no console errors from `App_Plugins/OpenOrClosed`.

- [ ] **Step 7: Stop the sites you started** (by process id), then commit

```bash
git add OpenOrClosed.TestSite.V19 OpenOrClosed.TestSite/seed OpenOrClosed.slnx .gitignore
git status --short   # must not list OpenOrClosed.TestSite/umbraco/Data/Umbraco.sqlite.db as staged, nor any V19 umbraco/Data file
git commit -m "feat(test-site): add the Umbraco 19 test site; seed either site"
```

### Task 4: CI builds, tests and releases both flavours

**Files:**
- Modify: `.github/workflows/build.yml`, `.github/workflows/release.yml`

**Interfaces:**
- Consumes: `build.proj` `PrintVersion` and `build.sh` flags from Task 1.

- [ ] **Step 1: Edit `build.yml`.** Model it on GMaps' `.github/workflows/build.yml`:
  - matrix `umbraco-major: ['17', '19']`;
  - `actions/setup-dotnet@v6` with `dotnet-version: |` `10.x` / `11.x`;
  - the version comes from `dotnet msbuild build.proj -t:PrintVersion -p:UmbracoMajors=${{ matrix.umbraco-major }} -nologo -verbosity:minimal | tr -d '[:space:]'`, keeping the semver check from the current step;
  - the build is `./build.sh --major ${{ matrix.umbraco-major }} --configuration Release --output ./build-out/`;
  - `npm test` runs in `OpenOrClosed/Client` on the `'17'` leg only;
  - `dotnet test tests/OpenOrClosed.Tests -c Release` runs on the `'19'` leg only.

  Keep the existing triggers, the unshallow fetch, `actions/checkout@v7` and `actions/setup-node@v7`. Drop `PLUGIN_PROJECT` and the separate build/pack steps, which are now `build.sh`'s job. The commented-out publish block may go.

- [ ] **Step 2: Edit `release.yml`.** Model it on GMaps' `.github/workflows/release.yml`:
  - the same matrix, with `fail-fast: false`, and the same SDKs, version and build steps;
  - the "already released" step, run before the build: `gh api "repos/$GITHUB_REPOSITORY/releases/tags/v$VERSION"`. Success sets `released=true` and emits a `::notice::`. A 404 sets `released=false`. Any other error fails the job;
  - `dotnet test tests/OpenOrClosed.Tests -c Release` on the `'19'` leg;
  - the NuGet push (`--skip-duplicate`), `gh release create` and release-information steps, all conditioned on `released != 'true'`. Keep this repo's current `gh release create` step and the `--prerelease` handling.

- [ ] **Step 3: Validate**

```bash
python3 -c "import yaml,sys;[yaml.safe_load(open(f)) for f in sys.argv[1:]]" .github/workflows/build.yml .github/workflows/release.yml
gh api repos/umbraco-community/OpenOrClosed/releases/tags/v17.4.0 --jq .tag_name
gh api repos/umbraco-community/OpenOrClosed/releases/tags/v19.0.0 --jq .tag_name; echo "exit=$?"
```
Expected: the YAML check prints nothing. The first lookup prints `v17.4.0`, so the 17 leg would skip. The second fails with `HTTP 404` and a non-zero exit, so the 19 leg would publish. Check that the step's shell logic tells a 404 apart from other failures: run that logic locally as a bash snippet against both tags.

- [ ] **Step 4: Commit**

```bash
git add .github/workflows/build.yml .github/workflows/release.yml
git commit -m "ci: build, test and release the 17 and 19 flavours"
```

The PR's CI run (two green legs, and both `Passed!` lines on the 19 leg) is checked after the user approves the push. It is part of the final verification, not this task.

### Task 5: Documentation and change log

**Files:**
- Create: `docs/multi-version-support.md`
- Modify: `README.md` (top, the `## Change Log` section at line 346, and the `### Version 17` entry at line 448), `README.nuget.md` (top, and line 34)

- [ ] **Step 1: Write `docs/multi-version-support.md`**, adapted from GMaps' `Docs/multi-version-support.md`, with these sections:
  - the version table: `17.x.y` covers Umbraco 17 and 18, `[17.0.0,19)`, `net10.0`, project `OpenOrClosed.V17.csproj`, test site `OpenOrClosed.TestSite` (Umbraco 18); `19.x.y` covers Umbraco 19, `[19.0.0,20.0.0)`, `net11.0`, project `OpenOrClosed.csproj`, test site `OpenOrClosed.TestSite.V19`;
  - why there is one project per flavour, all in `OpenOrClosed/`;
  - what lives in the props file and in `Directory.Build.props`;
  - building with `build.sh`, `build.ps1` and `build.proj`;
  - the two test sites and `OOC_TESTSITE`;
  - how the release skips an already-released flavour;
  - adding the next major: a project file with its `TargetFramework`; a `PackageFlavour` row; a CI matrix entry and its SDK in `setup-dotnet`; the test project's `TargetFrameworks` and conditional reference; a test site.

- [ ] **Step 2: Edit the READMEs.**
  - `README.md` and `README.nuget.md`, near the top: a table with columns Umbraco | Package version (`17`, `18` → `17.x`; `19` → `19.x`), and a link to `docs/multi-version-support.md`. In `README.nuget.md`, use the absolute GitHub URL (`https://github.com/umbraco-community/OpenOrClosed/blob/master/docs/multi-version-support.md`).
  - Leave the historic `### Version 17` / "Updated for Umbraco 17" entries alone. They describe 17.0.0.
  - `README.md` change log: a new top entry `### Version 19.0.0`. It says the release supports Umbraco 19 on `net11.0`, that Umbraco 19 sites install `19.x` and Umbraco 17/18 sites stay on `17.x`, and that it includes everything in the 17.5.0 and 17.4.1 entries below it, which have not shipped for 17 and 18 yet.

- [ ] **Step 3: Check**

Run: `grep -n "multi-version-support" README.md README.nuget.md` (expected: one link in each), then open `docs/multi-version-support.md` and confirm every path it names exists (`ls` each).

- [ ] **Step 4: Commit**

```bash
git add docs/multi-version-support.md README.md README.nuget.md
git commit -m "docs: document the 17 and 19 package flavours"
```
