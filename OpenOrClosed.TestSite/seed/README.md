# Test site seed scripts

These scripts create test data in the local test site through the Management API. They sign in as the unattended admin user, using the credentials in `appsettings.Development.json`. They need Python 3 and nothing else.

## Seeding the Umbraco 19 site

The scripts target `OpenOrClosed.TestSite` (Umbraco 18) by default. Set `OOC_TESTSITE` to the site directory name to seed the Umbraco 19 site instead. It listens on `https://localhost:44379`, which the script reads from the site's `launchSettings.json`; `OOC_TESTSITE_URL` overrides it. Umbraco 19 signs the back office in with a cookie rather than a bearer token; `auth.py` detects that and uses the cookie session. On first run Umbraco 19 also writes a generated `Imaging:HMACSecretKey` into the V19 site's `appsettings.json`; it is a local secret, so don't commit it (`git checkout -- OpenOrClosed.TestSite.V19/appsettings.json`).

```bash
dotnet run --project OpenOrClosed.TestSite.V19 --launch-profile "Umbraco.Web.UI"
OOC_TESTSITE=OpenOrClosed.TestSite.V19 python3 -B OpenOrClosed.TestSite/seed/seed_time_zones.py
```

## Time zones (#93)

1. Start the site:

   ```bash
   cd OpenOrClosed.TestSite
   dotnet run --launch-profile "Umbraco.Web.UI"
   ```

2. Run the seed script:

   ```bash
   python3 -B seed/seed_time_zones.py           # create the fixtures
   python3 -B seed/seed_time_zones.py --reset   # delete them, then create them again
   ```

Everything the script creates is prefixed `TZ`. Every page uses the `TZ Location` template (`Views/tzLocation.cshtml`). The template shows:

- whether the location is open now;
- today's hours, with each time's offset;
- each hours property as JSON, for the page and for every block.

The Delivery API has the same data: `/umbraco/delivery/api/v2/content?filter=contentType:tzLocation`.

| Page | What it covers |
|---|---|
| `/tz-sydney/`, `/tz-london/` | The page's zone picker is on the **Location** tab and the hours are on the **Hours** tab. |
| `/tz-honolulu-today-is-still-12-dec/` | Special Hours and Holidays have dates on either side of "today" in a zone well behind the browser's. Use it to check that removing old dates and marking holidays as expired both use the zone's today. |
| `/tz-zone-property-empty-falls-back-to-sydney/` | The zone property is empty, so the data type zone applies with an "is empty" note. |
| `/tz-blocks-page-london-branch-new-york/` | The page zone is London. It has two blocks:<br>• a block with its own zone picker, set to New York;<br>• a block with no zone property. It falls back to the data type zone with a note. Its second hours property has no fallback, so it shows the warning. |
| `/tz-dropdown-zone-new-york-plus-textstring-europe/` | A Dropdown zone, which stores an array with one item. A Textstring zone holding `Europe`, which is a tz folder name: it is ignored and logged once, and must not throw. |
| `/tz-culture-variant-zone/` | A culture-variant zone property, which shows the variant warning. |

The **Hours** tab of each `TZ Location` page also has these properties:

- `standardHoursKolkata`: the zone comes from the data type only.
- `standardHoursNoZone`: no zone settings. The output must match a site without the feature, so `opensAt` keeps the server offset and there are no zone keys.
- `standardHoursSelf`: its zone setting names itself. It must fall back to the data type zone rather than recurse.

The manual checklist is in `docs/superpowers/plans/2026-12-13-time-zones-checklist.md`.
