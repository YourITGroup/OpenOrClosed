# Time zones — manual checklist

**Status: not yet run.**

Written from `docs/superpowers/specs/2026-12-13-time-zones-design.md`, not from the implementation
plan. Unit and component tests cover the resolver, the converters, the extension methods and the
zone helpers. Everything below needs a real backoffice, or a real clock, which the tests don't have.

## Setup

- A backoffice on Umbraco 17 with the package installed and the client built (`npm run build` in
  `OpenOrClosed/Client`).
- A **Time Zone** data type (`OpenOrClosed.TimeZone`) in `all` mode, and a second one in `custom` mode.
- A document type with a Time Zone property (alias `timeZone`, **invariant**) and one property for
  each of the four hours editors, each data type with **Time zone property** set to `timeZone`.
- A block type holding a hours property and a Time Zone property, for items 7 and 9.
- A site running in UTC, with the Delivery API enabled.

## Checks

- [ ] **1. A Sydney page on a UTC site, just after local midnight.** At 00:30 Sydney time on a Monday
  (13:30 UTC on Sunday), set the page's zone to `Australia/Sydney` and request the page from the
  Delivery API. Standard Hours is dated into Sydney's week (Monday is the new day, not the previous
  Monday), `timeZone` is `Australia/Sydney`, `opensAt` has no offset and `opensAtOffset` carries
  `+11:00` (or `+10:00` outside daylight saving).
- [ ] **2. A zone picker in a different group or tab from the hours.** The zone line above each hours
  editor follows the picker live, before saving, and again when the picker is cleared (it then shows
  the data type zone, or the empty-property note).
- [ ] **3. One data type on a page and in a block that has no zone property.** The block's editor
  shows the data type's zone with the note that the property isn't on this element. With no data
  type zone set, it shows the missing-alias warning instead.
- [ ] **4. Open each of the four editors with a zone configured.** Standard, Special, Weekly Hours
  and Holidays: open a saved document, then navigate away without touching anything. There is no
  "unsaved changes" prompt.
- [ ] **5. A culture-variant zone property.** Make the zone property vary by culture. The editor shows
  the "varies by culture - make it invariant" warning, and the Delivery API uses the data type zone.
- [ ] **6. The Time Zone editor in custom mode, then the allowed list shrinks.** Pick a zone, then
  remove it from the data type's allowed list. The stored value survives: the property still shows
  and saves the old zone, marked as not allowed, and the hours still use it.
- [ ] **7. Special Hours: Remove Old Dates in the zone's today.** Open Special Hours with past-dated
  entries, a zone property, and a zone that puts "today" on a different date from the browser's.
  Exactly the entries before the zone's today are removed, and navigating away gives no "unsaved
  changes" prompt. Do this on a page, and again inside a block edited inline.
- [ ] **8. Holidays: a new holiday's default date.** With a zone configured, add a holiday. The
  modal's default date is the zone's today, not the browser's.
- [ ] **9. Repeat item 4 inside a block**, both inline and in the modal block editor.
