# Umbraco 19 flavour — design

## Intent

Umbraco 19.0.0 is out. OpenOrClosed should ship a `19.x.y` package from the same commit as today's
`17.x.y` package, the way Our.Umbraco.GMaps did earlier today (its
`Docs/superpowers/specs/2026-12-13-umbraco-19-flavour-design.md` and
`Docs/multi-version-support.md` are the model). Every fix and feature keeps reaching every
supported Umbraco major, and nothing is cherry-picked between branches.

## How OpenOrClosed differs from GMaps

- **There is one package today, and it covers two majors.** `OpenOrClosed/OpenOrClosed.csproj` is
  `17.4.0`, `net10.0`, with `Umbraco.Cms.Web.Website` `[17.0.0,19)`, so one `17.x.y` stream serves
  both Umbraco 17 and 18. GMaps already had one project per major.
- **Umbraco 19 targets `net11.0`.** A `net10.0` build can't stretch to cover it.
- **There is no build infrastructure yet:** no shared props file, no `Directory.Build.props`, no
  `build.proj` or `build.sh`. CI runs `dotnet build`, `dotnet test` and `dotnet pack` on the one
  project.
- **The test site runs Umbraco 18.0.2** and commits its SQLite database. GMaps' demo sites
  git-ignore theirs.

Recon, using a scratch copy and nothing in the repo:

- The C# builds against `Umbraco.Cms.Web.Website` `[19.0.0,20.0.0)` on `net11.0` with no source
  changes. The only warning is NU1903, from a package Umbraco itself pulls in.
- All 269 .NET tests pass on `net11.0`.
- Every `@umbraco-cms/backoffice/*` entry point the client imports exists in `19.0.0`. Individual
  symbols are not checked; a click-through on the 19 test site covers that.

## Goals

- A `19.x.y` package: `net11.0`, `Umbraco.Cms.Web.Website` `[19.0.0,20.0.0)`, starting at `19.0.0`,
  same features as the `17.x.y` package.
- The `17.x.y` package unchanged in content, target framework, dependency range and version.
- CI builds, tests and packs both flavours. The release workflow publishes and tags both, and skips
  a flavour whose version is already released.
- The .NET tests run against both flavours: `net10.0` and `net11.0`.
- A test site for Umbraco 19 that the seed script can populate.
- Documentation of the two flavours.
- **Merging this PR to `master` releases `19.0.0`.** The release workflow publishes it to NuGet and
  tags `v19.0.0`. The `17` leg finds `v17.4.0` already released and publishes nothing. This was
  Robert's choice over holding 19 back for the next release PR.

## Non-goals

- Splitting Umbraco 17 and 18 into separate flavours. `17.x.y` keeps covering both.
- Forking the client bundle, or bumping its `@umbraco-cms/backoffice` dev dependency, which stays
  `^17.0.0`.
- Bumping the `17.x.y` version. It stays at `17.4.0`, which is already tagged, so this merge
  releases only `19.0.0`. The pending `17.4.1` and `17.5.0` change log entries ship in a later 17
  release PR, as with #86.
- Adding a `global.json`.

## Anti-goals

- A `#if UMBRACO_19`. The code compiles unchanged. If something turns up that seems to need one,
  stop and find an approach that works on every major.
- Any change to what the `17.x.y` nupkg contains.

## Approaches

- **A. A separate `19.x.y` flavour, following the GMaps recipe. Chosen by Robert.** One project file
  per flavour, all in the `OpenOrClosed/` directory, sharing a props file. The newest major is the
  unsuffixed project. It matches GMaps and the convention that a package's major is the Umbraco
  major. It costs build and release plumbing that OpenOrClosed doesn't have yet.
- **B. One `17.x.y` package multi-targeting `net10.0` and `net11.0`, with a dependency group per
  framework. Not chosen.** It needs much less plumbing, but Umbraco 19 users would install a
  "17.x". An Umbraco 18 site that targets `net11.0` would also be pulled up to Umbraco 19.

## The design

### Package projects (`OpenOrClosed/`)

All in one directory, for the reason GMaps' `multi-version-support.md` gives: static web assets
are discovered only under the project's own `wwwroot`, so a project in another folder would ship
no `App_Plugins` files.

- **`OpenOrClosed.props` (new).** Everything common, moved out of today's csproj:
  - the SDK properties: `Nullable`, `ImplicitUsings`, `AddRazorSupportForMvc`,
    `StaticWebAssetBasePath`, `EnableDefaultContentItems`;
  - the package metadata, except the per-flavour items listed below;
  - `InternalsVisibleTo`;
  - the `Client` exclusion and the `umbraco-package.json` item;
  - the logo and README pack items.

  It does not hold `TargetFramework`. It also sets `AssemblyName`, `RootNamespace` and `PackageId`
  to `OpenOrClosed`, so the `.V17` project name never reaches the DLL, the Razor namespaces or the
  package id.
- **`OpenOrClosed/Directory.Build.props` (new).** GMaps' file verbatim: per-project `obj\` and
  `bin\`, and `obj/**;bin/**` excluded from the default globs. It lives in `OpenOrClosed/` only, not
  at the repo root, so the tests and test sites keep their usual `obj/` and `bin/` paths.
- **`OpenOrClosed.V17.csproj` (new).** The `17.x.y` flavour, for Umbraco 17 and 18:
  - `net10.0`;
  - `Umbraco.Cms.Web.Website` `[17.0.0,19)`;
  - `<Version>17.4.0</Version>`, the current version and the latest tag;
  - `Product` "OpenOrClosed for Umbraco 17";
  - `PackageReleaseNotes` "Targeting Umbraco 17 and 18";
  - `DefineConstants` `UMBRACO_17`, for symmetry. Nothing uses it.
- **`OpenOrClosed.csproj` (becomes the 19 flavour):**
  - `net11.0`;
  - `Umbraco.Cms.Web.Website` `[19.0.0,20.0.0)`;
  - `<Version>19.0.0</Version>`;
  - `Product` "OpenOrClosed for Umbraco 19";
  - `PackageReleaseNotes` "Targeting Umbraco 19";
  - `UMBRACO_19`.

Both produce the same `AssemblyName` and `PackageId` (`OpenOrClosed`). Only the version stream,
framework and dependency range differ.

### Build

`build.proj`, `build.sh` and `build.ps1` are ported from GMaps, with paths changed:

- Client: `OpenOrClosed/Client`, building into `OpenOrClosed/wwwroot/App_Plugins/OpenOrClosed`.
- `PackageFlavour` items:
  - `17` → `OpenOrClosed/OpenOrClosed.V17.csproj`, site `OpenOrClosed.TestSite/OpenOrClosed.TestSite.csproj`;
  - `19` → `OpenOrClosed/OpenOrClosed.csproj`, site `OpenOrClosed.TestSite.V19/OpenOrClosed.TestSite.V19.csproj`.
- `PrintVersion` keeps GMaps' guard that a flavour's version starts with its own major. So the `17`
  flavour must be `17.*`, even though it also serves Umbraco 18.

`build-out/` goes in `.gitignore`, if it isn't already.

### Solutions

- `OpenOrClosed.slnx` adds `OpenOrClosed.V17.csproj` and the V19 test site.
- `OpenOrClosed.Release.slnx` adds `OpenOrClosed.V17.csproj`.

### Tests

`tests/OpenOrClosed.Tests` multi-targets `net10.0;net11.0`, with a `ProjectReference` conditioned on
the framework:

- `net10.0` → `OpenOrClosed.V17.csproj`;
- `net11.0` → `OpenOrClosed.csproj`.

`InternalsVisibleTo` has to reach both, which is why it lives in the props file. Bump a test
package only if it doesn't support `net11.0`.

### Test sites

- **`OpenOrClosed.TestSite`** stays on Umbraco 18.0.2 and `net10.0`. Its `ProjectReference` moves to
  `OpenOrClosed.V17.csproj`.
- **`OpenOrClosed.TestSite.V19` (new)**, built from the tracked files of `OpenOrClosed.TestSite`:
  - `net11.0`;
  - `Umbraco.Cms` and `Umbraco.Cms.DevelopmentMode.Backoffice` `19.0.x`;
  - references `OpenOrClosed.csproj`;
  - its own ports;
  - the same unattended install settings and the Delivery API enabled;
  - `Program.cs` with `AddDeliveryApi()`;
  - `Views/tzLocation.cshtml` and `_ViewImports.cshtml`;
  - its database is git-ignored rather than committed.

  `Test.cshtml`, the old `Test` content and the `uSync/` folder are not copied. Nothing loads
  `uSync/`, since neither site references uSync. The seed script is how the 19 site gets its
  content.
- **The seed scripts** (`OpenOrClosed.TestSite/seed/`) stay where they are, but learn to target
  either site. They read the credentials and the template from the chosen site's directory, and
  default the URL to that site's `https` launch profile. They do this through one option or
  environment variable, which the builder chooses. `seed/README.md` says how. If an Umbraco 19
  Management API payload differs from 18's, the script adapts per site; that is not a reason to
  stop.

### CI

Both workflows follow GMaps' current ones:

- **Matrix:** `umbraco-major: ['17', '19']`, with `fail-fast: false` in the release workflow.
- **SDKs:** `setup-dotnet@v6` installs both `10.x` and `11.x` on every leg.
- **Version:** read through `dotnet msbuild build.proj -t:PrintVersion -p:UmbracoMajors=<major>`.
- **Build and pack:** through `./build.sh --major <major>`.
- **`build.yml`:**
  - the client tests run on the `17` leg;
  - `dotnet test tests/OpenOrClosed.Tests -c Release` runs on the `19` leg and covers both
    frameworks.
- **`release.yml`:**
  - GMaps' "already released" check, so a flavour whose tag exists publishes nothing and doesn't
    fail;
  - the rest is GMaps' `gh release create` step.

`codeql-analysis.yml` is disabled in the repository and is left alone.

This builds on PR #99, which already replaced the deprecated actions. The branch starts from
`ci/node24-actions` and is rebased onto `master` once #99 merges.

### Docs

- **`docs/multi-version-support.md` (new)**, adapted from GMaps' file:
  - a version table:
    - `17.x.y`: Umbraco 17 and 18, `[17.0.0,19)`, `net10.0`;
    - `19.x.y`: Umbraco 19, `[19.0.0,20.0.0)`, `net11.0`;
  - why there is one project per flavour in one directory;
  - building, with `build.sh`, `build.ps1` and `build.proj`;
  - test sites;
  - adding the next major.
- **`README.md`:** a version table near the top, and a link to the multi-version doc. "Updated for
  Umbraco 17" becomes the two-flavour wording.
- **`README.nuget.md`:** the same.
- **Change log:** a `19.0.0` entry at the top. It says:
  - it supports Umbraco 19 on `net11.0`, and Umbraco 19 sites install `19.x`;
  - it includes everything in the `17.5.0` and `17.4.1` entries below it, which have not shipped
    for 17 and 18 yet.

## Done when

- `./build.sh --clean` produces two nupkgs:
  - **17:** compared with a baseline packed from `master` before the change, its file list is
    identical, and its nuspec is identical apart from the `<repository commit=…>` attribute.
  - **19:** its nuspec has `<group targetFramework="net11.0">` with `Umbraco.Cms.Web.Website`
    `[19.0.0, 20.0.0)`, and its file list is 17's with `lib/net10.0/` replaced by `lib/net11.0/`.
- `dotnet test tests/OpenOrClosed.Tests` prints two `Passed!` lines, one for `net10.0` and one for
  `net11.0`, with equal totals.
- `npm test` and `npm run build` in `OpenOrClosed/Client` pass.
- The V19 test site starts.
  - `seed_time_zones.py` populates it.
  - All four hours editors and the Time Zone editor load and save, with no console errors from
    `App_Plugins/OpenOrClosed`, and with no "discard changes" prompt on navigate-away.
  - The `TZ` pages render, and the Delivery API returns the zones.
- The PR's CI shows two green legs, `17` and `19`, and the `19` leg's log has both `Passed!` lines.
- All of the above is done before the PR is merged, because the merge publishes `19.0.0` and a
  NuGet publish can't be undone.

## Left to the builder

- The exact wording of the docs and README.
- How the seed script chooses a site: an option or an environment variable.
- The V19 test site's ports, and its `Umbraco:CMS:Global:Id`.
- Whether `UMBRACO_17` is defined at all. It's harmless either way; nothing reads it.

## Environment note

The .NET 11 SDK (`11.0.101`) is under `/usr/local/share/dotnet`. Homebrew's `dotnet` on `PATH`
is .NET 11-only and lacks the .NET 10 runtime. Prefix commands with
`export PATH=/usr/local/share/dotnet:$PATH DOTNET_ROOT=/usr/local/share/dotnet;`.
