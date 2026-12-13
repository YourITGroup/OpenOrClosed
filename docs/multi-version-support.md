# Supporting Umbraco 17, 18 and 19 from one codebase

OpenOrClosed ships one NuGet flavour per supported Umbraco major, all built from the same commit on
the same branch. There is no separate branch to cherry-pick into: every fix and feature reaches
every flavour as soon as it is merged.

| Umbraco  | Package versions | Umbraco dependency | Target framework | Project                  | Test site                       |
| -------- | ---------------- | ------------------ | ---------------- | ------------------------ | ------------------------------- |
| 17 and 18 | `17.x.y`        | `[17.0.0,19)`      | `net10.0`        | `OpenOrClosed.V17.csproj` | `OpenOrClosed.TestSite` (Umbraco 18) |
| 19       | `19.x.y`         | `[19.0.0,20.0.0)`  | `net11.0`        | `OpenOrClosed.csproj`    | `OpenOrClosed.TestSite.V19`     |

Umbraco 17 and 18 share one package because they share `net10.0` and every line of this code.
The bounded upper bound stops NuGet offering a `19.x` package to an Umbraco 17 or 18 site.

## Why there is a project file per flavour

Each flavour has its own version stream and its own release tag, and one project packs one version,
so this cannot be a `TargetFrameworks` dimension. It also cannot be an MSBuild property on a single
project, because a project path has exactly one `obj/project.assets.json`: one project cannot
restore two different dependency graphs.

So each flavour gets its own project file, all in `OpenOrClosed/`, and everything they share lives
in a props file:

| File | Contents |
| ---- | -------- |
| `OpenOrClosed/OpenOrClosed.props` | everything common: assembly and package identity (`OpenOrClosed` for all), package metadata, item groups |
| `OpenOrClosed/OpenOrClosed.csproj` | Umbraco 19: target framework, dependency range, version, product name, release notes, `UMBRACO_19` |
| `OpenOrClosed/OpenOrClosed.V17.csproj` | Umbraco 17 and 18: the same set of properties, with `UMBRACO_17` |
| `OpenOrClosed/Directory.Build.props` | a separate `obj/` and `bin/` per project (see below) |

The project files share a directory on purpose. Static web asset discovery is hardcoded to the
project's own `wwwroot/`, so a project in a folder of its own would ship no `App_Plugins` assets.
Sharing the directory means every project globs the real source and the real `wwwroot`.

The cost is that `obj/` and `bin/` would collide. `Directory.Build.props` gives each project its own
(`obj/<project name>/`, `bin/<project name>/`); it has to be there rather than in the project files
because the SDK defaults those paths before the project body is evaluated. It also excludes
`obj/**;bin/**` from the default globs, so no project picks up another's generated sources.

There is no flavour `#if` in the source. Both flavours compile the same code. If a change seems to
need one, prefer an approach that works on every major. The `UMBRACO_17` and `UMBRACO_19` symbols
exist but are not used.

## Building

`build.proj` holds the build logic: the client bundle first, then build and pack each flavour into
`build-out/`. `build.sh` and `build.ps1` are thin wrappers that turn friendly flags into its
properties, so there is one implementation to change. CI calls `build.sh`.

```bash
./build.sh                      # client + every supported major
./build.sh --major 17           # one flavour
./build.sh --sites              # also build the test site for each major
./build.sh --help               # all options
```

```powershell
./build.ps1                     # the same, on Windows
./build.ps1 -Major 17 -Sites
```

Both wrappers pass unrecognised arguments through to MSBuild, and `build.proj` can be driven
directly:

```bash
dotnet msbuild build.proj -p:UmbracoMajors=17 -p:BuildSites=true
dotnet msbuild build.proj -t:Help          # the full property list
dotnet msbuild build.proj -t:PrintVersion -p:UmbracoMajors=19
```

`build.proj`'s `PackageFlavour` item list is the single place that maps a major to its project file
and test site. Building a flavour by hand is just its project file:

```bash
dotnet pack OpenOrClosed/OpenOrClosed.V17.csproj -c Release
```

Building needs both the .NET 10 and .NET 11 SDKs. The client bundle is built once and serves every
major: `@umbraco/*` is externalised, so it resolves against whichever backoffice it is installed
into. Do not fork the client.

## Testing

The unit tests run against both flavours, one test project each:

| Test project | Target framework | References |
| ------------ | ---------------- | ---------- |
| `tests/OpenOrClosed.Tests` | `net11.0` | `OpenOrClosed.csproj` (19) |
| `tests/OpenOrClosed.Tests.V17` | `net10.0` | `OpenOrClosed.V17.csproj` (17 and 18) |

A single multi-targeted test project cannot do both: NuGet keys project references by `PackageId`,
and both flavours are `OpenOrClosed`, so restore keeps only one of them. The test sources live in
`tests/OpenOrClosed.Tests`; `tests/OpenOrClosed.Tests.V17` compiles the same files by link, so a new
test goes in `tests/OpenOrClosed.Tests` and runs against both. Shared settings and package
references (including the `OpenOrClosed.Tests` assembly name) live in
`tests/OpenOrClosed.Tests/OpenOrClosed.Tests.props`.

```bash
dotnet test tests/OpenOrClosed.Tests        # 19 flavour
dotnet test tests/OpenOrClosed.Tests.V17    # 17 flavour
```

## Test sites

Two test sites, one per flavour, each referencing its own package project:

| Test site | Umbraco | References | URL |
| --------- | ------- | ---------- | --- |
| `OpenOrClosed.TestSite` | 18 | `OpenOrClosed.V17.csproj` | `https://localhost:44378` |
| `OpenOrClosed.TestSite.V19` | 19 | `OpenOrClosed.csproj` | `https://localhost:44379` |

```bash
dotnet run --project OpenOrClosed.TestSite --launch-profile "Umbraco.Web.UI"
dotnet run --project OpenOrClosed.TestSite.V19 --launch-profile "Umbraco.Web.UI"
```

The seed scripts in `OpenOrClosed.TestSite/seed/` target `OpenOrClosed.TestSite` by default. Set
`OOC_TESTSITE` to the other site's directory name to seed it:

```bash
OOC_TESTSITE=OpenOrClosed.TestSite.V19 python3 -B OpenOrClosed.TestSite/seed/seed_time_zones.py
```

See `OpenOrClosed.TestSite/seed/README.md` for the details. On first run Umbraco 19 writes a
generated `Imaging:HMACSecretKey` into `OpenOrClosed.TestSite.V19/appsettings.json`. It is a local
secret: don't commit it.

## Releasing

Merging to `master` runs `.github/workflows/release.yml`, one leg per major (`build.yml` runs the
same matrix on pull requests). Each leg asks `build.proj` for its flavour's version and:

* **refuses to build** if the version does not start with its own major. The 19 project at
  `18.2.3` would otherwise publish a 19-only package as `18.2.3`, and nuget.org packages can only
  be unlisted, never deleted;
* **skips with a notice** if a GitHub release `v<version>` already exists, so a release that bumps
  only one flavour goes green. A notice for a flavour you meant to release means its version was not
  bumped. Any error other than "no such release" fails the leg rather than being read as "not
  released".

Each leg runs the tests for the flavour it is about to publish (`tests/OpenOrClosed.Tests.V17` on the
17 leg, `tests/OpenOrClosed.Tests` on the 19 leg), after the build and before the NuGet push, and only
when that leg is publishing. A release of one flavour is therefore always tested, whatever the other
leg does.

## Adding the next major

Taking Umbraco 20 as the example, with 19 currently the default `OpenOrClosed.csproj`:

1. **Package projects.** Copy `OpenOrClosed.csproj` to `OpenOrClosed.V19.csproj` (the old default
   becomes the older flavour, unchanged), then point `OpenOrClosed.csproj` at 20: its
   `TargetFramework`, Umbraco dependency range, `Version` (`20.0.0`), `Product`,
   `PackageReleaseNotes` and compilation symbol.
2. **`build.proj`.** Repoint the **old** major's `PackageFlavour` row (19) at `V19.csproj` and its
   own test site, and add a row for 20 pointing at `OpenOrClosed.csproj` and the new site.
   Forgetting to repoint the old row makes both rows build 20, and 19 silently stops being packed.
3. **Solutions.** Add `V19.csproj` to `OpenOrClosed.slnx` and `OpenOrClosed.Release.slnx`.
4. **Workflows.** Add `'20'` to the `umbraco-major` matrix in `build.yml` and `release.yml`, and its
   .NET SDK to `setup-dotnet` if it needs a new one.
5. **Tests.** A test project for the new flavour (or move the existing one), compiling the shared
   sources by link and referencing the right package project. Add it to the `Test package` step
   of `release.yml` (the `case` on the matrix major) and to `build.yml`.
6. **Test site.** Repoint the **old** test site at `V19.csproj`. Add a test site for 20, referencing
   `OpenOrClosed.csproj`, on its own ports, and mirror the old site's entries in the root
   `.gitignore`.
7. **Docs.** The tables in this page, the version tables in `README.md` and `README.nuget.md`, the
   `--major` help text in `build.sh` and `build.ps1`, and a change log entry.

Dropping a major is the same list in reverse. `build.yml` runs `Test Client` on the `'17'` leg and
`Test package` on the `'19'` leg only, so move them to a remaining major before dropping theirs, or
they silently stop running.
