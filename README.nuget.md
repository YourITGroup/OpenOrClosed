# Open or Closed for Umbraco

![Open or Closed Logo](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Logo/OpenOrClosed_logo.png)

Yet another Business Hours package for Umbraco

Adds Property Editors to manage standard and special (read holiday) opening/closing times

The OpenOrClosed nuget package can be used in Core projects to add support for ModelsBuilder generated Content Models.

## Umbraco versions

| Umbraco | Package version |
| -- | -- |
| 17, 18 | `17.x` |
| 19 | `19.x` |

One codebase builds both flavours; see [Supporting Umbraco 17, 18 and 19](https://github.com/umbraco-community/OpenOrClosed/blob/master/docs/multi-version-support.md).

## Property Editors

### Standard Business Hours

Monday through to Sunday and optionally Bank Holidays, set each day Open or Closed with multiple ranges of times time.  Each time range can be flagged with "By Appointment".

![Standard Business Hours: Monday closed, Tuesday with a by-appointment evening, Wednesday with a dinner shift](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/standard-hours.png)

### Special Business Hours

Adds the ability to specify specific dates, with the same set of features for Standard Business Hours.

![Special Business Hours: Christmas Eve, New Year's Eve with a by-appointment dinner, and Australia Day closed](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/special-hours.png)

### Weekly Hours

A recurring Monday-to-Sunday schedule drawn on seven timelines: drag blocks to set the hours, label
them, or mark them by appointment only. **Preset Hours** on the data type offers ready-made blocks,
such as breakfast, lunch and dinner, when you hover a day.

![Weekly Hours: a café's week on seven timelines, with the pointer over Sunday showing the Preset Hours on offer](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/weekly-hours.png)

![Weekly Hours data type settings: default times, by appointment, Preset Hours of breakfast, lunch and dinner, and the time zone](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/weekly-hours-settings.png)

### Holidays

Named date ranges that override the weekly schedule. Each holiday uses the shared **Default holiday
hours**, is closed, or has its own custom hours, and can repeat every year.

Pick a region and its public holidays apply by themselves; switch any off, or give it its own hours.
Holidays can also repeat by a rule (Easter, the last Sunday of the month, every two weeks) or follow
one holiday from any region's list.

![Holidays: default holiday hours of 09:00 to 13:00, Christmas Day closed every year, Boxing Day on the default hours, a summer break, and custom Easter hours](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/holidays.png)

### Time zones

Give a data type a time zone, or point it at a **Time Zone** property on the page, and the hours are
labelled with that zone, "today" follows it, and the models and Delivery API gain the offsets. See
[Time zones](https://github.com/umbraco-community/OpenOrClosed#time-zones) in the full README.

![The Time Zone property editor, searched for "Australia/", listing each zone with its current offset](https://raw.githubusercontent.com/umbraco-community/OpenOrClosed/master/GithubFiles/Screenshots/time-zone.png)

## Telemetry

OpenOrClosed sends an anonymous daily report of which editors and holiday features a site uses. It
follows Umbraco's **Settings › Telemetry data** level, never sends content, names or URLs, and can be
switched off with `PackageTelemetry:Packages:OpenOrClosed:Disabled`. See
[Telemetry](https://github.com/umbraco-community/OpenOrClosed#telemetry) in the full README for every key.

## Change Log

### Version 17.1.2

* **Breaking Change:** Moved business logic back into main OpenOrClosed website - remove references to `OpenOrClosed.Core` and replace with `OpenOrClosed` nuget package where necessary.  Make sure you clean out obj/bin directories and rebuild.
* Fixed issues with static assets not available on Windows dev environments

### Version 17.1.0

**Breaking Change:** Models are now back in the `OpenOrClosed.Core` namespace (and nuget package), leaving the OpenOrClosed nuget package to mainly deliver the UI.

### Version 17

Updated for Umbraco 17

### Version 16.0.0

Completely rebuilt for Umbraco 16

* Better handling of validation
* Using native date and time input fields

### Version 3.0.0

* Now targeting Umbraco 12+
* Better layout of Property Editor UI
* Changed to a Razor Component Library

### Version 2.0.6

UI Improvements and the ability to reverse open/closed status.

### Version 2.0.5

Special thanks to [Lasse Dollis Spilling](https://github.com/lassespilling) for his Comments contribution and cleanup

* Adds comments for each entry in Standard and Special Hours
* Added option to have all hours optional optional, not just closing hours.
* Fixed bug on updating Time pickers
* Cleaned up layout

### Version 2.0.1

* Standard Hours now reflect the current week for the OpensAt and ClosesAt lists

### Version 2.0.0

* Supports Umbraco 10+ only - for Umbraco 8 or 9 install version 1.1.0
* Hours are now optional, allowing for a Days Open/Closed facility without the need to specify times.
* Special Days can now be default to closed when added.
* System.DayOfWeek is now included in the StandardHours View Model, assisting with the ability to render a localised Day.

### Version 1.1.0

* Closed Times can now be made optional by configuration (breaking change)

### Version 1.0.0

* Supports both Umbraco 8 and Umbraco 9

### Version 0.2.2 ***Potential BREAKING Change***

* Changes the Hours from string to DateTime in the View Model to enable better localisation support.

### Version 0.2.1

* Removes the Id property from the View Models since it's no longer populated anyway.

### Version 0.2.0

* Removes the Id property from the editor as it's redundant
