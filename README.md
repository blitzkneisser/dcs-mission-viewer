# DCS Mission Viewer

A small Windows program that shows what is inside a DCS World mission (`.miz`): units on a map, triggers with their
conditions and actions, zones, routes, payloads, briefing, weather and the embedded scripts. It works without
starting DCS and only reads the file, it never changes it.

![Screenshot](screenshot.png)

(The picture is taken with the chart switched off. With DCS installed, the app shows the charts of your maps behind the units.)

## Install

Download from the [latest release](https://github.com/blitzkneisser/dcs-mission-viewer/releases/latest):

- **`MissionViewer-Setup-<version>.exe`** (recommended): installs for the current user only, no admin rights needed,
  into `%LOCALAPPDATA%\Programs\DCSMissionViewer`, and offers itself to Windows for `.miz` files.
- **`MissionViewer-<version>-portable.zip`**: unzip anywhere and start `MissionViewer.exe`.
- `MissionViewer.exe`: the program alone.

Requires Windows 10/11 (.NET Framework 4.x is part of Windows).

**SmartScreen:** the releases are not code-signed, so Windows may show "Windows protected your PC" on the first start.
Click **More info** > **Run anyway**. The SHA256 of every download is in the release's `manifest.json`
(compare with `Get-FileHash <file>` in PowerShell).

### Open missions by double-click

Windows lets only you decide which program opens a file type. Do this once after the setup:

1. Right-click a `.miz` file > **Open with** > **Choose another app**.
2. Pick **DCS Mission Viewer** and click **Always**.

The start page of the app also has a button that opens the matching page of the Windows settings.

## Usage

Open a mission with **Open...** (Ctrl+O), by dropping it on the window, or from the list of recent missions.
**Reload** (F5) reads it again after you saved it in the Mission Editor and keeps the view.

| Part | What it does |
| --- | --- |
| **Units** | All groups by side and kind. Badges mark player slots and late activation. |
| **Triggers** | Triggers in the order of the mission, with type, event and number of conditions and actions; mission goals below. |
| **Zones** | Trigger zones, and in how many triggers each one is used. |
| **Mission** | Briefing and weather, all files in the mission (scripts, pictures, sounds), airfields with their side. |
| **Search** (Ctrl+F) | Filters the list. For triggers it also searches texts, file names and flags, e.g. `flag=20`. |
| **Map** | Drag to move, wheel to zoom, click to select. Another click at the same place selects the next object there. |
| **Layers** | Switches sides, kinds of units, names, routes, zones, drawings, air defence and detection ranges, chart and grid on and off. |
| **Details** (right) | Everything about the selected object. Orange text is a link. Sections fold with a click and stay that way. A right-click copies a value. |

A double-click in the list also moves the map to the object. Esc goes back to the overview of the mission.

### Map background

The charts come from your own DCS installation (`Mods\terrains\<map>\RasterCharts`) and are read while the app runs;
they are not part of this program. The first time you open a mission on a map, the app makes a small overview picture
of it in its `cache` folder. Without DCS, or for a map you do not own, the units are shown on a plain grid.
If DCS is not found by itself, choose its folder with **Layers** > **DCS folder...**.

### Good to know

- The viewer shows the mission **file**. What scripts create or change during the flight is not in it.
- Ranges are the maximum values of the DCS unit data, without terrain or altitude.
- Units of mods are shown with their type id. They have no ranges.
- Bearings to the bullseye are grid bearings, not magnetic.
- Editing missions is planned, but not part of this version.

## Privacy

The program collects no data. Its only network access is the update check: when **Check for updates on start** is on
(it can be switched off in the title bar) or when you click **Update**, it downloads `manifest.json` and the new
version from the releases on GitHub. Settings, recent files and the log stay in the program folder on your computer.

## Build it yourself

`build.cmd` is all you need, it uses the C# compiler that is part of Windows. Structure, tests and the release steps
are described in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Credits and licence

- MIT License, see [LICENSE](LICENSE).
- The tables of units, weapons and airfields in `data\` are generated with [pydcs](https://github.com/pydcs/dcs) (LGPL-3.0).
- The names of trigger conditions and actions follow the DCS Mission Editor.
- DCS World is a trademark of Eagle Dynamics SA. This is an unofficial project, not affiliated with or endorsed by Eagle Dynamics.
