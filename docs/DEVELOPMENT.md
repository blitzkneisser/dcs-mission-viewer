# Development

C# 5 and WinForms, built by the `csc.exe` of .NET Framework 4.x that every Windows has. No project file, no packages.
C# 5 means: no `$"..."`, `?.`, `nameof`, `out var` or expression-bodied members.

    build.cmd            MissionViewer.exe
    build.cmd setup      also dist\ with zip, installer (Inno Setup 6) and manifest.json
    tests\test.cmd       tests without a window; with a folder as argument it also reads every .miz in it
    tests\ui.cmd         opens the real window, screenshots in tests\work_ui (needs a desktop)

`sources.rsp` lists the sources, tables and references that build and tests share. A new file in `src\` goes there
(`Dialogs.cs` and `MainForm.cs` are named in `build.cmd` and `tests\ui.cmd`, because the core tests do not need them).

## Structure

| File | Task |
| --- | --- |
| `src\Lua.cs` | Reads Lua tables. No Lua code is ever executed. `LuaTable` keeps all keys in the order of the file. |
| `src\Mission.cs` | Opens the `.miz` (zip) and builds groups, units, zones, triggers, goals, drawings and airfields. Each object keeps its table in `Raw`. |
| `src\Details.cs` | Decides what the panel on the right shows: `Card` > `Section` > `Row`. No drawing. |
| `src\Data.cs` | The tables of `data\` (built into the exe) and the map projection: DCS metres, latitude/longitude, MGRS. |
| `src\Charts.cs` | Finds and draws the raster charts of the DCS installation, in background threads. |
| `src\OnlineMap.cs` | `IBackground`, what the map view needs from a background, and the maps from the internet (`OnlineSource.All`). |
| `src\MapView.cs` | The map: layers, symbols, labels, mouse. `Layer.All()` is the list of switches. |
| `src\Kneeboards.cs` | Finds the kneeboard pages (mission and `Saved Games`) and shows one (`PageView`, takes the place of the map). |
| `src\FileLink.cs` | Links `.miz` files with the app, for the button in the header. |
| `src\Controls.cs` | Theme and self-drawn controls. The first half is the same as in MissionScripting Manager. |
| `src\Support.cs` | Support button and window; the same file in all three apps except for the namespace. |
| `src\Dialogs.cs` | Borderless window (`FramedForm`) and the window for scripts, texts and pictures. |
| `src\MainForm.cs` | Connects everything: lists, selection, settings, recent files, update. |
| `src\Updater.cs` | Settings, search for DCS, log, download, update of the exe. |
| `src\Version.cs` | The version number, only here. |

## Rules

- **The mission is only read.** `Mission` opens the file with read access. Editing, when it comes, needs its own class
  that writes a new file and keeps everything it does not know; `LuaTable` keeps order and unknown keys for that reason.
- Coordinates: DCS x is north, DCS y (in the mission file) or z (in the 3D world) is east. The code calls them `X` and `Z`.
- No file of Eagle Dynamics goes into this repository or into a release: no charts, no pictures, no missions. That is
  also why the screenshot in the README shows OpenStreetMap and not a chart:
  `tests\work_ui\UiTest.exe shot <mission> <group> screenshot.png`.
- Online maps: keep the rules of the servers (credit always visible on the map, own User-Agent, cache of at least 7 days,
  never load more than the screen shows). Check licence and terms before adding a source.
- Colours on the map come from `Of`, `Accent`, `TextColor`, `Rim` and `Edge` in `MapView`, never directly from `Theme`:
  they differ between the dark and the light map.
- No personal paths or data. Everything in English.

## File formats

**`.miz`**: a zip with the Lua tables `mission`, `warehouses`, `options`, `theatre`, and in `l10n\DEFAULT\` the tables
`dictionary` (`DictKey_...` to text) and `mapResource` (`ResKey_...` to file name) beside scripts, sounds and pictures.
The viewer reads triggers from `trigrules` (the readable form of the editor), not from `trig` (generated code).

**Kneeboards**: `KNEEBOARD/IMAGES/` in the `.miz` is for all aircraft, `KNEEBOARD/<type>/IMAGES/` for one type. The player's own
pages lie in `Saved Games\DCS\Kneeboard\<type>\`; only types that occur in the mission are listed. Order: file name.

**Raster charts**: `<DCS>\Mods\terrains\<map>\RasterCharts\` holds `.sup5` index files and zips with 1024 x 1024 DXT5
pictures (`.tif.dds`, north up). In a `.sup5`, the corners of a tile stand 214 bytes before its name as six floats
(x0, 0, z0, x1, 0, z1); the name has its length as a 32-bit number in front. Upper and lower case of the names can
differ between index and zip. The format is not documented, this was found by comparing charts with coastlines.
The folder of a map is found by `['id']` in its `entry.lua`, which is the `theatre` of the mission.

**`data\*.tsv`**: made by `tools\make_data.py`, see the text at its top. Needed again when DCS has new units or maps.

**`settings.ini`** (beside the exe): `DcsPath`, `Layer<Key>`, `BackgroundMap` (dcs, osm, topo, sat),
`BackgroundLevel` (full, muted, off), `MapMode` (dark, light), `Sections`, `Recent1..12`, `Window`, `LeftWidth`,
`RightWidth`, `CheckForUpdates`, `UpdateManifestUrl` (for tests).

## Recipes

- **New layer**: add a line in `Layer.All()`, ask for it with `On("Key")` in `MapView`. Switch and setting come by themselves.
- **New online map**: a line in `OnlineSource.All`, its id in `MainForm.MapIds` and its name in `bgMap`, the credit in the README.
- **New value in the details**: `Section.Add(label, value)` in `Details.cs`; empty values are left out.
- **New kind of object**: class in `Mission.cs`, card in `Details.For`, list in `MainForm.FillList`, `MapView.Hits` and drawing.

## .miz files on double-click

The installer registers the ProgID `DCSMissionViewer.miz`, "Open with" and the app's capabilities under
`HKCU\Software`. `FileLink.Register` makes the same entries for the portable version: change both together. The default
program itself (`UserChoice`) is protected by Windows and is not touched. Without a `UserChoice` the button sets
`Classes\.miz`, otherwise it opens the page of the app in the Windows settings.

## Release

1. Set the version in `src\Version.cs`, write `release-notes\v<version>.md`.
2. Run `tests\test.cmd` and `tests\ui.cmd`; with `ONLINE=1` in the environment the second one also loads the online maps.
3. Commit, tag `v<version>`, push both. The workflow builds, tests and publishes; the app finds the new version
   through `manifest.json` of the latest release.
