# DCS Mission Viewer

A small Windows program that shows what is inside a DCS World mission (`.miz`): units on a map, triggers with their
conditions and actions, zones, routes, payloads, briefing, weather and the embedded scripts. It works without
starting DCS and only reads the file, it never changes it.

![Screenshot](screenshot.png)

(The picture shows the OpenStreetMap background. With DCS installed, the app starts with the DCS charts of your maps.)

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

Click **Link .miz files** at the top of the window. If no program is chosen for `.miz` files yet, that is all. If another
one is, Windows lets only you change it: the Windows settings open, there you click `.miz` and pick **DCS Mission Viewer**.
The button shows **✓ .miz files linked** when it worked.

It also works without the app: right-click a `.miz` file > **Open with** > **Choose another app** > **DCS Mission Viewer** > **Always**.

## Usage

Open a mission with **Open...** (Ctrl+O), by dropping it on the window, or from the list of recent missions.
**Reload** (F5) reads it again after you saved it in the Mission Editor and keeps the view.

| Part | What it does |
| --- | --- |
| **Units** | All groups by side and kind. Badges mark player slots and late activation. |
| **Triggers** | Triggers in the order of the mission, with type, event and number of conditions and actions; mission goals below. |
| **Zones** | Trigger zones, and in how many triggers each one is used. |
| **Mission** | Briefing and weather, all files in the mission (scripts, pictures, sounds), airfields with their side. |
| **Kneeboards** | Kneeboard pages, shown in place of the map: **Mission** lists those in the mission file (for all aircraft or for one type), **Aircraft** your own from `Saved Games\DCS\Kneeboard` for the aircraft in the mission. Wheel zooms, drag moves, arrow keys turn the page. |
| **Search** (Ctrl+F) | Filters the list. For triggers it also searches texts, file names and flags, e.g. `flag=20`. |
| **Map** | Drag to move, wheel to zoom, click to select. Another click at the same place selects the next object there. |
| **Layers** | Background map, light or dark map, and switches for sides, kinds of units, names, routes, zones, drawings, ranges and grid. |
| **Details** (right) | Everything about the selected object. Orange text is a link. Sections fold with a click and stay that way. A right-click copies a value. |

A double-click in the list also moves the map to the object. Esc goes back to the overview of the mission.

### Map background

Four maps to choose from in **Layers**, each one **Full**, **Muted** (pale, so that the units stand out) or **Off** (plain grid):

| Map | Source |
| --- | --- |
| **DCS** | The charts of your own DCS installation |
| **OSM** | [OpenStreetMap](https://www.openstreetmap.org/copyright), © OpenStreetMap contributors |
| **Topo** | [OpenTopoMap](https://opentopomap.org), map data © OpenStreetMap contributors, SRTM, map style © OpenTopoMap (CC-BY-SA) |
| **Satellite** | [EOxCloudless](https://cloudless.eox.at) by EOX IT Services GmbH (contains modified Copernicus Sentinel data 2016), CC BY 4.0 |

**Map mode** is **Dark** (light symbols) or **Light** (dark symbols). OSM, Topo and Satellite need the internet and show
the world of today: roads and towns can differ from the DCS map. Pictures once loaded are kept in the `cache` folder.

The DCS charts come from your own DCS installation (`Mods\terrains\<map>\RasterCharts`) and are read while the app runs;
they are not part of this program. The first time you open a mission on a map, the app makes a small overview picture
of it in its `cache` folder. Without DCS, or for a map you do not own, choose one of the other maps.
If DCS is not found by itself, choose its folder with **Layers** > **DCS folder...**.

### Good to know

- The viewer shows the mission **file**. What scripts create or change during the flight is not in it.
- Ranges are the maximum values of the DCS unit data, without terrain or altitude.
- Units of mods are shown with their type id. They have no ranges.
- Bearings to the bullseye are grid bearings, not magnetic.
- Editing missions is planned, but not part of this version.

## Privacy

The program collects no data. It uses the network for two things only. The update check: when **Check for updates on start** is on
(it can be switched off in the title bar) or when you click **Update**, it downloads `manifest.json` and the new
version from the releases on GitHub. The online maps: only when you choose **OSM**, **Topo** or **Satellite**, the app
loads the map pictures of the area on the screen from their servers, which thus see your IP address and that area. Settings, recent files and the log stay in the program folder on your computer.

## Build it yourself

`build.cmd` is all you need, it uses the C# compiler that is part of Windows. Structure, tests and the release steps
are described in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Support

The app is free. **♥ Support** in the title bar shows two ways to support my work. The money pays for my AI subscriptions, which make
it possible for me to write new tools and missions: [Ko-fi](https://ko-fi.com/blitzkneisser) or
[Buy Me a Coffee](https://buymeacoffee.com/blitzkneisser). The app only opens the page in your browser when you click a button there.

## Credits and licence

- MIT License, see [LICENSE](LICENSE).
- The tables of units, weapons and airfields in `data\` are generated with [pydcs](https://github.com/pydcs/dcs) (LGPL-3.0).
- The names of trigger conditions and actions follow the DCS Mission Editor.
- DCS World is a trademark of Eagle Dynamics SA. This is an unofficial project, not affiliated with or endorsed by Eagle Dynamics.
