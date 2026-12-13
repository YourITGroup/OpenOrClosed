"""Seeds time-zone (#93) test fixtures into the local test site through the Management API.

Run the site first (dotnet run --launch-profile "Umbraco.Web.UI" in OpenOrClosed.TestSite), then:

    python3 seed/seed_time_zones.py          # create everything
    python3 seed/seed_time_zones.py --reset  # delete everything it created, then create it again

Everything it creates is prefixed "TZ" so it is easy to find and remove. See seed/README.md for what
each page covers.
"""
import json, sys, uuid
from auth import SITE, req, token

T = token()
H = {"Authorization": f"Bearer {T}"} if T else {}
API = "/umbraco/management/api/v1"


def call(method, path, body=None, ok=(200, 201)):
    s, h, b = req(method, API + path, body, headers=H)
    if s not in ok:
        sys.exit(f"{method} {path} -> {s}\n{b[:1500]}\nBODY: {json.dumps(body)[:1500]}")
    return json.loads(b) if b and b.strip().startswith(("{", "[")) else None


def nid():
    return str(uuid.uuid4())


# Read before any reset: deleting the template through the API deletes this view file too.
# Creating the template writes the same content back.
TEMPLATE = (SITE / "Views" / "tzLocation.cshtml").read_text(encoding="utf-8-sig")

# ---- reset / guard -----------------------------------------------------------
def reset():
    """Deletes the documents, types, data types and template this script creates (all prefixed TZ)."""
    for item in call("GET", "/tree/document/root?take=500")["items"]:
        if item["variants"][0]["name"].startswith("TZ "):
            call("DELETE", f"/document/{item['id']}")
    # Document types before the element types their block list uses, then the data types.
    types = [i for i in call("GET", "/tree/document-type/root?take=500")["items"] if i["name"].startswith("TZ ")]
    for item in sorted(types, key=lambda i: "Block" in i["name"]):
        if "Block" not in item["name"]:
            call("DELETE", f"/document-type/{item['id']}")
    for item in call("GET", "/tree/data-type/root?take=500")["items"]:
        if item["name"] == "TZ - Block List (branches)":
            call("DELETE", f"/data-type/{item['id']}")
    for item in types:
        if "Block" in item["name"]:
            call("DELETE", f"/document-type/{item['id']}")
    for item in call("GET", "/tree/data-type/root?take=500")["items"]:
        if item["name"].startswith("TZ - "):
            call("DELETE", f"/data-type/{item['id']}")
    for item in call("GET", "/tree/template/root?take=500")["items"]:
        if item["name"] == "TZ Location":
            call("DELETE", f"/template/{item['id']}")
    print("reset: removed existing TZ fixtures")


if "--reset" in sys.argv:
    reset()
elif any(i["name"].startswith("TZ ") for i in call("GET", "/tree/document-type/root?take=500")["items"]):
    sys.exit("TZ fixtures already exist. Run with --reset to recreate them.")

# ---- data types --------------------------------------------------------------
def data_type(name, editor, ui, values):
    i = nid()
    call("POST", "/data-type", {"id": i, "name": name, "editorAlias": editor, "editorUiAlias": ui, "values": values, "parent": None})
    print("data type:", name)
    return i

def hours_values(kind, zone=None, prop=None, extra=None):
    base = {
        "standard": {"showBankHolidays": False, "time_24hr": True, "defaultOpen": "09:00", "defaultClose": "17:00", "showAppointmentOnly": True},
        "special": {"time_24hr": True, "defaultOpen": "09:00", "defaultClose": "17:00", "removeOldDates": True, "showAppointmentOnly": True},
        "weekly": {"time_24hr": True, "defaultOpen": "09:00", "defaultClose": "17:00", "showAppointmentOnly": True},
        "holidays": {"time_24hr": True, "removeExpiredHolidays": False, "showAppointmentOnly": False},
    }[kind]
    base.update(extra or {})
    if zone:
        base["timeZone"] = zone
    if prop:
        base["timeZoneProperty"] = prop
    return [{"alias": k, "value": v} for k, v in base.items()]

ED = {
    "standard": ("OpenOrClosed.StandardHours", "OpenOrClosed.PropertyEditorUi.StandardHours"),
    "special": ("OpenOrClosed.SpecialHours", "OpenOrClosed.PropertyEditorUi.SpecialHours"),
    "weekly": ("OpenOrClosed.WeeklyHours", "OpenOrClosed.PropertyEditorUi.WeeklyHours"),
    "holidays": ("OpenOrClosed.Holidays", "OpenOrClosed.PropertyEditorUi.Holidays"),
}

dt_zone_all = data_type("TZ - Time Zone (all)", "OpenOrClosed.TimeZone", "OpenOrClosed.PropertyEditorUi.TimeZone",
                        [{"alias": "timeZones", "value": {"mode": "all", "timeZones": []}}])
dt_zone_custom = data_type("TZ - Time Zone (custom: Sydney, Perth, London)", "OpenOrClosed.TimeZone", "OpenOrClosed.PropertyEditorUi.TimeZone",
                           [{"alias": "timeZones", "value": {"mode": "custom", "timeZones": ["Australia/Sydney", "Australia/Perth", "Europe/London"]}}])
dt_zone_dropdown = data_type("TZ - Zone Dropdown", "Umbraco.DropDown.Flexible", "Umb.PropertyEditorUi.Dropdown",
                             [{"alias": "multiple", "value": False},
                              {"alias": "items", "value": ["Australia/Sydney", "Europe/London", "America/New_York", "Pacific/Honolulu", "Europe"]}])
dt_textstring = "0cc0eba1-9960-42c9-bf9b-60e150b429ae"

# Property zone "timeZone", falling back to Sydney.
dt = {k: data_type(f"TZ - {k.title()} Hours (property timeZone, fallback Sydney)" if k != "holidays"
                   else "TZ - Holidays (property timeZone, fallback Sydney)",
                   *ED[k], hours_values(k, "Australia/Sydney", "timeZone")) for k in ED}
dt_std_no_fallback = data_type("TZ - Standard Hours (property timeZone, no fallback)", *ED["standard"], hours_values("standard", None, "timeZone"))
dt_std_kolkata = data_type("TZ - Standard Hours (data type zone Asia/Kolkata only)", *ED["standard"], hours_values("standard", "Asia/Kolkata"))
dt_std_dropdown = data_type("TZ - Standard Hours (property zoneDropdown, fallback Sydney)", *ED["standard"], hours_values("standard", "Australia/Sydney", "zoneDropdown"))
dt_std_self = data_type("TZ - Standard Hours (names itself as zone property)", *ED["standard"], hours_values("standard", "Australia/Sydney", "standardHoursSelf"))
dt_std_none = data_type("TZ - Standard Hours (no zone settings)", *ED["standard"], hours_values("standard"))

# ---- element types -----------------------------------------------------------
def prop(alias, name, data_type_id, container, sort, varies=False, description=""):
    return {"id": nid(), "container": {"id": container}, "sortOrder": sort, "alias": alias, "name": name,
            "description": description, "dataType": {"id": data_type_id}, "variesByCulture": varies, "variesBySegment": False,
            "validation": {"mandatory": False, "mandatoryMessage": None, "regEx": None, "regExMessage": None},
            "appearance": {"labelOnTop": False}}

def tab(name, sort):
    return {"id": nid(), "parent": None, "name": name, "type": "Tab", "sortOrder": sort}

def group(name, parent, sort):
    return {"id": nid(), "parent": {"id": parent["id"]}, "name": name, "type": "Group", "sortOrder": sort}

def content_type(alias, name, containers, properties, element=False, varies=False, template=None, icon="icon-time", allowed_root=True):
    i = nid()
    body = {"id": i, "alias": alias, "name": name, "description": None, "icon": icon, "allowedAsRoot": allowed_root and not element,
            "variesByCulture": varies, "variesBySegment": False, "collection": None, "isElement": element, "allowedInLibrary": False,
            "properties": properties, "containers": containers, "allowedDocumentTypes": [], "compositions": [],
            "cleanup": {"preventCleanup": False, "keepAllVersionsNewerThanDays": None, "keepLatestVersionPerDayForDays": None},
            "allowedTemplates": [{"id": template}] if template else [], "defaultTemplate": {"id": template} if template else None,
            "parent": None}
    call("POST", "/document-type", body)
    print("content type:", name)
    return i

t = tab("Content", 0)
el_branch = content_type("tzBranchBlock", "TZ Branch Block (has timeZone)", [t], [
    prop("title", "Title", dt_textstring, t["id"], 0),
    prop("timeZone", "Branch time zone", dt_zone_all, t["id"], 1),
    prop("standardHours", "Standard Hours", dt["standard"], t["id"], 2),
    prop("specialHours", "Special Hours", dt["special"], t["id"], 3),
    prop("weeklyHours", "Weekly Hours", dt["weekly"], t["id"], 4),
    prop("holidays", "Holidays", dt["holidays"], t["id"], 5),
], element=True, icon="icon-store")
t = tab("Content", 0)
el_hours_only = content_type("tzHoursOnlyBlock", "TZ Hours Only Block (no timeZone)", [t], [
    prop("title", "Title", dt_textstring, t["id"], 0),
    prop("standardHours", "Standard Hours (falls back to Sydney, note)", dt["standard"], t["id"], 1),
    prop("standardHoursNoFallback", "Standard Hours (no fallback, warning)", dt_std_no_fallback, t["id"], 2),
], element=True, icon="icon-time")

dt_blocks = data_type("TZ - Block List (branches)", "Umbraco.BlockList", "Umb.PropertyEditorUi.BlockList", [
    {"alias": "blocks", "value": [
        {"contentElementTypeKey": el_branch, "label": "Branch: {{title}}"},
        {"contentElementTypeKey": el_hours_only, "label": "Hours only: {{title}}"},
    ]},
])

# ---- template ----------------------------------------------------------------
tpl_id = nid()
call("POST", "/template", {"id": tpl_id, "name": "TZ Location", "alias": "tzLocation", "content": TEMPLATE})
print("template: TZ Location")

# ---- document types ----------------------------------------------------------
hours_tab = tab("Hours", 0); hours_group = group("Opening hours", hours_tab, 0)
other_group = group("Other set-ups", hours_tab, 1)
loc_tab = tab("Location", 1); loc_group = group("Location", loc_tab, 0)
blocks_tab = tab("Branches", 2); blocks_group = group("Branches", blocks_tab, 0)
dt_location = content_type("tzLocation", "TZ Location", [hours_tab, hours_group, other_group, loc_tab, loc_group, blocks_tab, blocks_group], [
    prop("standardHours", "Standard Hours", dt["standard"], hours_group["id"], 0),
    prop("specialHours", "Special Hours", dt["special"], hours_group["id"], 1),
    prop("weeklyHours", "Weekly Hours", dt["weekly"], hours_group["id"], 2),
    prop("holidays", "Holidays", dt["holidays"], hours_group["id"], 3),
    prop("standardHoursKolkata", "Standard Hours (data type zone Asia/Kolkata only)", dt_std_kolkata, other_group["id"], 0),
    prop("standardHoursNoZone", "Standard Hours (no zone settings)", dt_std_none, other_group["id"], 1),
    prop("standardHoursSelf", "Standard Hours (names itself as zone property)", dt_std_self, other_group["id"], 2),
    prop("timeZone", "Location time zone", dt_zone_all, loc_group["id"], 0, description="Read by the hours on the Hours tab"),
    prop("timeZoneCustom", "Custom-list time zone (checklist item 6)", dt_zone_custom, loc_group["id"], 1),
    prop("branches", "Branches", dt_blocks, blocks_group["id"], 0),
], template=tpl_id, icon="icon-map-location")

t = tab("Content", 0); g = group("Zone", t, 0)
dt_location_dropdown = content_type("tzLocationDropdown", "TZ Location (Dropdown and Textstring zones)", [t, g], [
    prop("zoneDropdown", "Zone (Dropdown)", dt_zone_dropdown, g["id"], 0),
    prop("standardHoursDropdown", "Standard Hours (zone from the Dropdown)", dt_std_dropdown, g["id"], 1),
    prop("timeZone", "Zone (Textstring - try 'Europe' or junk)", dt_textstring, g["id"], 2),
    prop("standardHours", "Standard Hours (zone from the Textstring)", dt["standard"], g["id"], 3),
], template=tpl_id, icon="icon-map-location")

t = tab("Content", 0); g = group("Zone", t, 0)
dt_location_variant = content_type("tzLocationVariant", "TZ Location (culture-variant zone)", [t, g], [
    prop("timeZone", "Zone (varies by culture - should warn)", dt_zone_all, g["id"], 0, varies=True),
    prop("standardHours", "Standard Hours", dt["standard"], g["id"], 1),
], varies=True, template=tpl_id, icon="icon-map-location")

# ---- values ------------------------------------------------------------------
DAYS = [("Monday", 1), ("Tuesday", 2), ("Wednesday", 3), ("Thursday", 4), ("Friday", 5), ("Saturday", 6), ("Sunday", 0)]

def standard(open_="09:00", close="17:00", late_sunday=True):
    out = []
    for name, num in DAYS:
        if name == "Saturday":
            out.append({"dayoftheweek": name, "day": num, "isOpen": False, "openComment": "", "closedComment": "Closed Saturdays", "hoursOfBusiness": []})
        elif name == "Sunday" and late_sunday:
            out.append({"dayoftheweek": name, "day": num, "isOpen": True, "openComment": "", "closedComment": "",
                        # Standard Hours can't store 24:00 - one unparsable time empties the whole property.
                        "hoursOfBusiness": [{"opensAt": "18:00", "closesAt": "23:30", "comment": "Late", "byAppointmentOnly": False}]})
        else:
            out.append({"dayoftheweek": name, "day": num, "isOpen": True, "openComment": "", "closedComment": "",
                        "hoursOfBusiness": [{"opensAt": open_, "closesAt": close, "comment": "", "byAppointmentOnly": False}]})
    return out

def special(dates):
    return [{"date": d, "isOpen": True, "openComment": f"Special {d}", "closedComment": "",
             "hoursOfBusiness": [{"opensAt": "10:00", "closesAt": "14:00", "comment": "", "byAppointmentOnly": False}]} for d in dates]

def weekly():
    return [{"day": d, "ranges": [{"start": "08:00", "end": "17:00", "label": None, "byAppointmentOnly": False}]} for d in (1, 2, 3, 4, 5)] + \
           [{"day": 0, "ranges": [{"start": "18:00", "end": "24:00", "label": "Late", "byAppointmentOnly": False}]}]

def holidays(items):
    return {"defaultHours": [{"start": "10:00", "end": "14:00", "label": None, "byAppointmentOnly": False}],
            "holidays": [{"name": n, "start": s, "end": e, "repeatYearly": False, "hoursMode": "closed", "hours": []} for n, s, e in items]}

# Around "today" 2026-12-13: Honolulu is still on the 12th while Sydney is on the 13th/14th.
SPECIAL_DATES = ["2026-12-11", "2026-12-12", "2026-12-13", "2026-12-14", "2026-12-24"]
HOLIDAYS = [("Ended 11 Dec", "2026-12-10", "2026-12-11"), ("Ends 12 Dec", "2026-12-12", "2026-12-12"),
            ("Ends 13 Dec", "2026-12-13", "2026-12-13"), ("Christmas", "2026-12-25", "2026-12-26")]

def v(alias, value, culture=None):
    return {"alias": alias, "value": value, "culture": culture, "segment": None}

def block(element_type, values):
    k = nid()
    return k, {"key": k, "contentTypeKey": element_type, "values": [dict(v(a, val), editorAlias=ea) for a, val, ea in values]}

def block_list(blocks):
    return {"layout": {"Umbraco.BlockList": [{"contentKey": k} for k, _ in blocks]},
            "contentData": [b for _, b in blocks], "settingsData": [],
            "expose": [{"contentKey": k, "culture": None, "segment": None} for k, _ in blocks]}

def document(name, doc_type, values, culture=None):
    i = nid()
    call("POST", "/document", {"id": i, "parent": None, "documentType": {"id": doc_type}, "template": {"id": tpl_id},
                               "values": values, "variants": [{"culture": culture, "segment": None, "name": name}]})
    call("PUT", f"/document/{i}/publish", {"publishSchedules": [{"culture": culture}]})
    print("document:", name)
    return i

def location_values(zone, branches=None):
    vals = [v("standardHours", standard()), v("specialHours", special(SPECIAL_DATES)), v("weeklyHours", weekly()),
            v("holidays", holidays(HOLIDAYS)), v("standardHoursKolkata", standard()), v("standardHoursNoZone", standard()),
            v("standardHoursSelf", standard())]
    if zone is not None:
        vals.append(v("timeZone", zone))
    if branches is not None:
        vals.append(v("branches", branches))
    return vals

document("TZ Sydney", dt_location, location_values("Australia/Sydney"))
document("TZ London", dt_location, location_values("Europe/London"))
document("TZ Honolulu (today is still 12 Dec)", dt_location, location_values("Pacific/Honolulu"))
document("TZ Zone property empty (falls back to Sydney)", dt_location, location_values(None))

b1 = block(el_branch, [("title", "New York branch", "Umbraco.TextBox"), ("timeZone", "America/New_York", "OpenOrClosed.TimeZone"),
                       ("standardHours", standard(), "OpenOrClosed.StandardHours"), ("specialHours", special(SPECIAL_DATES), "OpenOrClosed.SpecialHours"),
                       ("weeklyHours", weekly(), "OpenOrClosed.WeeklyHours"), ("holidays", holidays(HOLIDAYS), "OpenOrClosed.Holidays")])
b2 = block(el_hours_only, [("title", "No zone property", "Umbraco.TextBox"), ("standardHours", standard(), "OpenOrClosed.StandardHours"),
                           ("standardHoursNoFallback", standard(), "OpenOrClosed.StandardHours")])
document("TZ Blocks (page London, branch New York)", dt_location, location_values("Europe/London", block_list([b1, b2])))

document("TZ Dropdown zone (New York) + Textstring 'Europe'", dt_location_dropdown,
         [v("zoneDropdown", ["America/New_York"]), v("standardHoursDropdown", standard()), v("timeZone", "Europe"), v("standardHours", standard())])

document("TZ Culture-variant zone", dt_location_variant,
         [v("timeZone", "Europe/London", "en-US"), v("standardHours", standard())], culture="en-US")

print("done")
