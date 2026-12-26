# Content Manager for Linux (work in progress)

A native Linux build of Content Manager. The code shared with the Windows version
is compiled in place from the original project folders. Linux-only code lives here.
Assetto Corsa itself still runs through Proton.

## Building

Needs the .NET 10 SDK (on Arch/CachyOS: `sudo pacman -S dotnet-sdk-10.0`).

    dotnet run --project Linux/AcManager.Avalonia

starts the app (settings and logs go to `~/.local/share/AcTools Content Manager`).
The command-line test tool:

    dotnet build Linux/AcTools.Cli
    dotnet run --project Linux/AcTools.Cli -- info
    dotnet run --project Linux/AcTools.Cli -- load
    dotnet run --project Linux/AcTools.Cli -- drive ks_mazda_mx5_cup magione

`load` runs Content Manager’s own content managers and loads all cars and tracks
(settings stay in memory; the log goes to `/tmp/actools-cli-$USER/`).

## How Proton is found

Steam has to be running. These are detected automatically, and each one can be
set with an environment variable:

| What | Detected from | Override |
|---|---|---|
| Steam | `~/.local/share/Steam`, `~/.steam/steam`, Flatpak | `ACTOOLS_STEAM_ROOT` |
| AC folder | `libraryfolders.vdf` + `appmanifest_244210.acf` | `ACTOOLS_AC_ROOT` |
| Prefix | `steamapps/compatdata/244210` | `ACTOOLS_COMPAT_DATA` |
| Proton | Steam's compatibility tool setting for AC, then `Proton-GE-git` | `ACTOOLS_PROTON` (name, folder or script) |

AC's `Documents/Assetto Corsa` folder (race.ini, cfg, replays, results) is read
from inside the prefix. If `dwrite.dll` (Custom Shaders Patch) is in the AC folder,
the game gets started with `WINEDLLOVERRIDES=dwrite=n,b`.

## Layout

- `AcTools/`: Linux build of `../AcTools`. `Platform/` has the Proton launcher,
  prefix paths, Wine process lookup and trash support. `Compat/` has stand-ins
  for missing Windows types.
- `WpfCompat/`: stand-ins for the WPF and WinForms types that non-visual code uses
  (dispatcher, collection views, weak events, colours, keys, image data).
- `FirstFloor.ModernUI/`: the non-visual part of the UI library. Dialogs, prompts,
  toasts, progress and file pickers go through `Platform/IUiHost.cs`, which the
  Linux UI implements; until then a console version is used. Images and BbCode
  text become plain data that the UI renders.
- `AcManager.Tools/`: Content Manager’s logic (content managers, race settings,
  online, installation). Starting AC always goes through Proton here.
- `StringBasedFilter/`, `AcTools.LapTimes/`, `AcTools.GenericMods/`,
  `AcTools.WheelAngles/`: smaller libraries, built unchanged or nearly so.
- `AcManager.Avalonia/`: the app (Avalonia, GPU-rendered through Skia). So far:
  Quick Drive (car, skin, track, layout, time, temperature, weather, track state,
  assists with presets; practice, hotlap, time attack, drift, drag race, race,
  race weekend and track day, with an AI grid from the same car or a CM car filter;
  starts through CM’s `GameWrapper`), content libraries for cars (specs,
  tags, description, skins), tracks (layouts, specs), skins (edit name, driver,
  team, number, country), showrooms and weather, with CM’s filter syntax,
  enable/disable, open folder and “Drive” (tracks and weather also “Update preview”: a race with that track or
  weather in which you take shots with F8, then pick one), and settings pages: Content Manager
  (driver, race start, replays, AC folder), Proton (build, extra environment
  variables, Proton log), AC’s controls (wheel, pedals, buttons, keyboard keys, force feedback, AC’s presets and saved setups), and AC’s video, audio and gameplay settings (written to
  the ini files in the prefix’s Documents/Assetto Corsa/cfg). `Platform/` connects CM’s dialogs and dispatcher to Avalonia.
- `AcTools.Cli/`: test tool (`info`, `cars`, `tracks`, `load`, `update-data`, `controllers`, `controls`, `scan`,
  `install`, `pack`, `proton-command`, `watch`, `car` (clone, change ID, trash; test AC folder only), `image`, `drive`).

Cars, tracks and other content added or removed outside of the app show up by themselves; "Refresh" (Ctrl+R) on the
drive and content pages checks the folders right away if something didn't.

While AC runs, the window shows its progress with a button to close the game; afterwards a results window
lists each session's standings, your laps and the replay (keep, rename, watch).

Content Manager's data pack (countries, driver names, Kunos content lists) is downloaded from CM's server
a few seconds after start and every three days, as on Windows; see Settings → Content Manager.

Checking a build: `Linux/tests/smoke.sh` runs CM's loading, installing and file watching against a small fake AC
folder (no AC install needed) and starts the app once if there's a display.
`Linux/tests/run-tests.sh` runs CM's own unit tests (70 of 81 pass; the script lists the known failures, none of
them Linux bugs).
`Linux/ci/github-linux.yml` is a GitHub Actions workflow with the same checks (copy it to `.github/workflows/` to
use it).

Installing it (optional): `Linux/packaging/build.sh` builds a self-contained release into `Linux/dist/`, and
`Linux/packaging/install.sh` installs it for your user with a menu entry and as the handler of `acmanager://`
links from websites (installs, shared presets, replays, CSP versions, quick races) and of `.cmpreset` and
`.acreplay` files; `install.sh --uninstall` removes it. On Arch, `makepkg -si` in
`Linux/packaging` builds a package instead. Only one window runs at a time: starting it again with an archive
or link hands that to the open window.

AppImage: `Linux/packaging/appimage.sh --build` makes `Linux/dist/Content_Manager-x86_64.AppImage`, a single file that
runs without installing (`chmod +x` it, then start it; `--cli …` runs the command-line tools). It needs
[appimagetool](https://github.com/AppImage/appimagetool) on your PATH; without it the script still makes
`Linux/dist/AppDir`, which runs as is with `Linux/dist/AppDir/AppRun`. Settings stay in your home folder, so a newer
AppImage can replace an older one.

Content lists take Ctrl/Shift-click (or Ctrl+A) to select several items; a panel under the list then offers
CM's batch actions (enable, disable, remove, tags, names, rating, favourites, pack; for cars also fix brand
or class, sort tags, recalculate weight, P/W ratio, recalculate curves, fix specs format, brand badges and logos,
pack/unpack data, re-save model, ambient shadows and previews through Proton). Apply saves the changes straight away.
"Analyze" opens CM's car analyzer: each selected car's common issues, with CM's fixes (and, with "While analyzing,
check some extra cars' details" in settings → content, CM's grades for LODs, triangles and textures). The skins page takes the same multi-selection, with CM's skin actions (names from IDs,
prefixes, priorities, numbers, UI files, pack). Car pages list the car's saved setups by track, with Drive (Quick Drive with that
setup; loading it needs CSP), Edit (the setup's values by tab, with reset to the car's defaults), Show and
Delete (to the bin). The editor also renames a setup or moves it to a track. "New from defaults…" makes a setup
with the car's default values, and "Compare…" shows two setups side by side.

Content → install takes archives (zip, rar, 7z, tar), folders or download links ("Add link…"), also dropped
onto the window. CM's own
installer scans them and shows what it found; nothing is copied until you press Install. 7z archives use the
system's 7-Zip (`7zip` package), as Windows CM does with its 7-Zip plugin. To try installs safely, point
`ACTOOLS_AC_ROOT` at a test folder with `content/cars`, `apps` and an empty `acs.exe` (it applies to that
run only).

The cars and tracks lists have a "Filter by" panel: brands, categories, countries, DLCs, favourites and ratings,
and tags.

"Edit" on the cars and tracks pages changes a car's or track's data (names, brand, class, country, year, tags,
description, specs, parent car, brand badge and upgrade icon; for tracks also city, geotags and each layout). It
writes ui_car.json / ui_track.json only when you press Save.

Settings → appearance: dark, light or the desktop's theme, accent colour, interface scale, background image.
The search box on the settings strip finds any setting by name and jumps to it.

Settings → in-game (CM's in-game settings: damage display, proximity, session info, ghost, skidmarks, names, pit
menu…), video (custom resolution, PP filter, presets), audio (sound device, presets), apps (layout presets) and
presets per mode (apps, video, audio and controls presets switched by mode: online, hotlap, race…). Settings →
Content Manager also has commands to run before and after a race or replay (through `/bin/sh`), and online and
sharing options.

Drive also has AC's career (series, events, medals, standings) and special events, started the way CM starts them.
Championships made with CM (`.champ` files in the prefix's `Documents/Assetto Corsa/champs`) are under
drive → championships: rounds, standings, your car and Go for the next round; points are saved the way CM saves them.
"New championship" and "Edit championship" open CM's editor: rounds, opponents, rules, points and goal, saved
in CM's files.

Content → server manages dedicated server presets as CM does (the same files in AC's `server/presets`) and runs
them with Kunos' native Linux `acServer`, showing its log.

Presets (video, audio, apps, CSP, race grids), car setups and post-processing filters have a "Share" button that
uploads them to CM's sharing service and copies the link, as CM does; the links open in CM on Windows and Linux.

Quick Drive presets: under Go, pick a saved setup (car, track, mode, conditions, opponents, assists) or "Save as…". The link
under Weather sets time speed, wind, random weather and a specific date (CSP), or fetches the track's real time
and weather. Track state has a "Custom" entry with its own grip values. With Custom Shaders Patch installed, "CSP mode" in
the mode list runs CSP's own modes (traffic, overtake, rally and others), with each mode's rules and settings.
Next to the car and track search boxes, "Filter by" picks brands, categories, countries, DLCs, favourites or tags,
as on the content pages. Opponents' cars can also be "Same group" or one of CM's grid modes ("Grid mode…", from CM's data files, such as
similar P/W ratio), narrowed by the car filter. "Custom grid" under Opponents' cars sets each opponent's car, skin,
name, nationality, AI level, ballast and restrictor; grids
can be saved and loaded as CM's "Race Grids" presets (shared with CM on Windows).

The cars and tracks lists can be sorted (and grouped with headers) by brand, country, class or year. A car's page
shows its variants (parent and children), and ⬆ marks items with an update in CM's registries.

Online: pick all servers, favourites, recent, LAN, hidden or your own lists; ★ and Hide per server, and "Add…"
adds a server by address. The filter takes words or CM's filter syntax (`track:spa & !full`, `country:japan`,
`password`), and the list sorts by players, name, ping, free slots or cars.

Content → pp filters edits AC's post-processing filters. Settings → about shows CM's release notes.

Content → lap times has Recent, By track, By car and Grid views, a "Sources" menu (which lap time sources CM reads) and right-click to remove a lap time.

Content → results keeps every race result (as CM does on Windows), with standings and laps.

Content → drivers & fonts lists driver models and fonts and which cars use them. Track skins (CM's
`skins/cm_skins`) are ticked on the tracks page.

Content → mods enables CM-style generic mods (JSGME, folders in AC/mods).

Content → apps lists Python and Lua apps (enable/disable, load in game, app settings).

Content → updates lists mods with newer versions in CM's registries, and Update installs one through the
install page.

Problems with content (a damaged `ui_car.json`, a missing file) are listed on each item's page with a
"Fix…" button that offers CM's own fixes.

On the cars page, Showroom opens the car in CM's Custom Showroom or in AC's own showroom, and Previews shoots new
previews for every skin with one of CM's Custom Previews presets (it asks before overwriting). On the tracks page,
Map… makes a new map and outline for a layout (from the AI lane or the model), with previews before saving. These
use CM's Windows programs (and a small map tool of the port's), built from this repository and run in AC's Proton
prefix:

```bash
Linux/packaging/build-showroom.sh
```

They need .NET Framework 4.8 in that prefix, both to build and to run. GE-Proton's fix for AC installs it;
otherwise run `protontricks 244210 dotnet48`. `build.sh` and `appimage.sh` build and include them when they can
(`NO_SHOWROOM=1` leaves them out).

Previews for several cars or skins at once: select them (Ctrl/Shift-click) and pick "Update previews" in the batch
bar. On the skins page, "Livery icon…" makes the small livery.png from CM's livery styles (colours guessed from the
preview), for one skin or all of them, and the batch bar's "Update liveries" does the same for the selected skins.
Cars with a `ui/cm_textures.lua` script (race textures such as LCD temperature or the track map) get them drawn
before each race, as CM does on Windows.

"Paint shop…" on the skins page is CM's paint shop: the car's own rules (or CM's, or ones guessed from the model)
let you change the paint colour, patterns, interior colours, licence plates, numbers, flags and labels, then save
into the skin or as a new one; a new preview is shot with the previews tool. There's no 3D view without DirectX, so
the changed textures are shown flat, and "Custom Showroom" shows the saved car. Car paint only shows on skins whose
body texture leaves room for it (as in CM on Windows).

The online tab lists servers from the Kunos lobby and CM's other lists (filter, details, ping, join), and
`acmanager://race/online/join` links from server websites open the server there.

Content also has replays (watch, rename, delete), lap times from every source CM reads, and AC's screenshots.

Settings → custom shaders patch shows the installed CSP, CM's version list (install or roll back, always
confirmed first) and every CSP module's settings (key bindings, files and plugins included), with presets (CM's
CSP presets, shared with Windows). Its data tab lists CSP's car/track configs, textures, VAO and backgrounds to
fetch; CM also downloads missing CSP data before races, as on Windows.

With the Discord app running, CM shows what you're doing on your Discord profile (the page, then the race with
car and track) and friends can join your online race from there, as on Windows; turn it off in settings → content
manager → Discord.

Content → tools has CM's car analyzer for every car, the KsAnim switch generator, the CSP track patches
optimizer and the tree and UV2 model converters.

Game controllers are read through evdev (`AcManager.Tools/Platform/EvdevJoystickProvider.cs`) and reported
the way AC sees them under Proton, so bindings match the game. `actools-cli controllers 5` shows live values.

Not on Linux yet: Logitech wheel range, the in-race
hotkeys overlay, clicking AC’s Start button automatically, scripted car textures,
and AC Service (SidePassage) starter.

## Prebuilt libraries

`AcManager.Internal`, `AcTools.AcdEncryption` and `Steamworks.NET` in `../Libraries`
are marked “32-bit required”. .NET on Linux is 64-bit only, so the build copies
them to `Linux/obj/anycpu-libs/` with that flag cleared (what `CorFlags /32BITREQ-`
does, see `Directory.Build.targets`). The originals aren’t changed. Steamworks.NET
also needs a native `libsteam_api.so` before Steam features work.

Shared sources mark Linux code paths with `#if LINUX`. The Windows build doesn't
define that symbol, so nothing changes for it.

Settings → content manager → "Apps in AC" fills in Sidekick, RaceEssentials, Camber Extravaganza and Odometer by
Stereo before each race (when those apps are installed). "Quick switches" there adds a Switches button by the tabs
with a few AC settings at hand. Settings → controls also has the H-shifter, gamepad buttons, AC's system commands,
CSP's commands and Fanatec's display options.

In Drive, right-click a car or track (or press the Menu key) to favourite or rate it. AI strength and aggression can each
take a range: turn on "Use a range (±)" in the ⋮ menu next to the slider, then drag both handles; the same menu sets
how the values are spread. "Handpicked" under Opponents' cars lets you choose
the opponents' cars yourself, with a priority for each.
