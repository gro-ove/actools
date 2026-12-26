# Content Manager for Linux — status and plan

The Linux port runs Content Manager's own logic natively on .NET 10, starts Assetto Corsa through
Proton, and replaces the slow WPF interface with a new Avalonia one. This file lists what is done
and everything that is still missing compared with Content Manager on Windows.

Effort marks: **S** = an afternoon, **M** = a few days, **L** = a week or more, **XL** = a project of its own.

---

## 1. How the port is built (for reference)

- **Shared sources.** SDK-style .NET 10 projects under `Linux/` compile the original Windows
  sources in place. Linux-specific code paths are marked `#if LINUX`; the Windows build doesn't
  define that symbol, so nothing changes for it.
- **WpfCompat.** Stand-ins for the WPF and WinForms types that non-visual code touches
  (dispatcher, commands, collection views, bitmaps as data carriers, message boxes).
- **UI host.** CM's dialogs, prompts, file pickers, notifications and progress dialogs go through
  `IUiHost` (`UiHost.Current`): a console host for the CLI, an Avalonia host for the app.
- **Proton launcher.** `ProtonStarter` runs `proton waitforexitandrun acs.exe` with Steam's
  compatibility variables, using AC's own prefix (`compatdata/244210`).
- **Prebuilt 32-bit-flagged DLLs.** `AcManager.Internal`, `AcTools.AcdEncryption` and
  `Steamworks.NET` are copied with the 32-bit-required flag cleared (`Directory.Build.targets`).
- **Assembly versions.** Linux libraries get the same versions as their Windows projects, so the
  prebuilt DLLs bind to them.

---

## 2. Already implemented

### Core and platform
- [x] .NET 10 builds of AcTools, AcManager.Tools, FirstFloor.ModernUI (non-visual part),
      StringBasedFilter, AcTools.LapTimes, AcTools.GenericMods, AcTools.WheelAngles
- [x] Proton/Steam discovery: Steam root, libraries, AC folder, prefix, Proton builds,
      Steam's per-game Proton mapping; `ACTOOLS_*` environment overrides
- [x] Launching through Proton, including CSP's `dwrite.dll` override, waiting for exit, reading results
- [x] Paths: forward slashes on Linux, AC's Documents folder inside the prefix
- [x] Data decryption (`data.acd`) through the prebuilt AcdEncryption
- [x] Start-up sequence (`LinuxBootstrap`): storage, logging, values/cache/auth storage, limited
      storage spaces, data provider, Steam ID, AC root, CUP client, managers
- [x] Display modes from KDE (`kscreen-doctor`) or `xrandr`, replacing Windows' EnumDisplaySettings
- [x] Installed RAM detection (replay size recommendation)
- [x] Open folder / show file (xdg-open, FileManager1 over D-Bus), open links (xdg-open)
- [x] Images: Magick.NET for DDS/TGA and other formats Skia can't read
- [x] Sounds through `paplay`/`aplay`/`canberra-gtk-play`
- [x] Settings and logs in `~/.local/share/AcTools Content Manager`
- [x] Magick.NET 15.1.2 (was 14.7.0 with known advisories); TGA files decode (format taken from the extension)
- [x] CM data pack (F1): CM's own `DataUpdater` checks a few seconds after start and every 3 days, unpacks into
      `Data/`; status and "Check now" in Content Manager settings; opponent names, countries, Kunos lists and
      showroom preview links now come from it (`update-data` in the CLI tests the download)
- [x] Stray evdev draft (`EvdevDirectInput.cs.tmp.*`) moved out of the source tree; its code was reused for F2
- [x] Game controllers (F2): evdev backend for CM's DirectInput code, reporting devices the way AC sees them under
      Proton (Wine's product GUIDs, axes in Wine's SDL slot order, buttons in key-code order, hats as POVs).
      Checked with a G29: AC's own bindings (steer 0, clutch 1, throttle 2, brake 3, paddles 4/5) match.
      CLI: `controllers [seconds]` shows live values, `controls` shows how controls.ini maps onto devices
- [x] ini files keep Windows line breaks when CM rewrites them on Linux
- [x] Keyboard bindings survive saving (CM checked keys with user32's MapVirtualKey; now a managed lookup on
      Linux), key state comes from the app window's key events
- [x] Saved controllers matched by product GUID on Linux (Wine's instance GUIDs can't be reproduced); the saved
      instance GUID and the per-device file in `cfg/controllers/` are kept instead of adding new ones
- [x] Controller definitions found on Linux's case-sensitive file system (device names like “Logitech G29”)
- [x] Archive paths use `/` inside CM's installers on Linux (CM turned them into `\`, which on Linux is part of a
      file name), legacy code pages registered (zip file names in code page 437), CM's new-file hook
      subscribed (it only feeds NTFS compression on Windows)
- [x] `ACTOOLS_AC_ROOT` wins over the saved AC folder for that run only, without replacing the saved folder
- [x] Car file changes are noticed on Linux: CM's watcher checked which changes matter against Windows paths
      (`ui\ui_car.json`, `skins\…`), so edits inside car folders (a fix, a skin, an edit in another program) never
      reloaded the car. Checked with `actools-cli watch` and in the app (tracks, showrooms and weather were fine)
- [x] New content shows up without a restart: CM's watcher lowercased paths, so with capitals anywhere in AC's path
      (`…/share/Steam/…`) new cars, tracks and others were ignored (test folders had no capitals, which hid it). New
      content is also read again once its folder has been quiet for 2 s, as Linux can miss files written right after
      a folder is made. Lists change in place (selection and scroll position stay) and re-sort on a new name; late images appear.
      Checked in the sandbox: quick and slow copies, IDs with capitals, removal, Quick Drive; smoke test extended
- [x] **Refresh** button on drive and content pages (Ctrl+R): compares the folders with the lists (cars, tracks,
      showrooms, weather, skins, apps, replays, filters, fonts, driver models) and tells what was added or removed. For when watching
      doesn't work (system watch limit, network drives; checked with the limit used up). 0.7 s with 393 cars and 166 tracks
- [x] Steam ID found on Linux (from Steam's `config/loginusers.vdf`; CM used the registry)

### Content errors (CM's SolutionsFactory)
- [x] "Fix…" next to each problem listed on content pages: CM's own fixes for it (restore a damaged JSON file,
      create a missing one, find a renamed file, set a name from the ID, make a car independent of a missing
      parent, set a standard brand badge…). Checked in the sandbox: a broken `ui_car.json` was restored and the
      car reloaded with the warning gone
- [x] "Change parent", "Change brand's badge" and "Change upgrade icon" fixes open the Linux car editor, which has
      those fields (shared code, `#if LINUX`). Checked in the test AC folder with a badge moved aside (restored)
- [x] The fixes that need CM's renderers (`Platform/LinuxSolutions.cs`, called from the `#if LINUX` branches): missing
      skin preview → "Generate new preview" (previews tool, last preset; other skins' previews kept); missing livery →
      "Generate livery", "Generate random livery", "Setup livery" (the editor); missing track map → the map editor;
      missing outline → "Create outline" (from the track's map, CM's default settings) or the editor; missing track
      preview → "Use existing screenshot" (a picker from AC's screenshots folder, then scaled and cut to the middle
      at 355×200; CM opens its crop dialog). Checked in the sandbox with `ACTOOLS_FIX_TEST`: outline, livery and preview
      fixes each cleared their error; the crop gives 355×200. Not done: CM's "Set up preview" (preset choice: use
      "Previews" on the cars page) and "Create and set a new preview" for tracks (starts AC to take a screenshot)

### Packaging and links (F7, F8)
- [x] `Linux/packaging/build.sh`: self-contained release in `Linux/dist/content-manager/` (app and CLI, no .NET
      needed to run; checked: the published app and CLI start)
- [x] `content-manager.desktop` (menu entry, CM's own icon, handler for `acmanager://` and archives),
      `install.sh` (installs for the current user only, into `~/.local`, sets the `acmanager://` handler;
      `--uninstall`), `PKGBUILD` (Arch package built from the repository)
- [x] One instance at a time: a second start passes its arguments to the open window over a Unix socket
      (`$XDG_RUNTIME_DIR`) and exits; a socket left by a crashed instance is replaced
- [x] Arguments: archives and folders go to the installer; `acmanager://install?url=…` (CM's install links
      from websites, with `car=`), `acmanager://launch`; other `acmanager://` links show a "not on Linux yet" note
- [x] `acmanager://race/online/join?ip=…&httpPort=…` opens the server in the online tab (joining stays a click)
- [x] `acmanager://cup/registry?url=…` asks, then adds the registry to CM's CUP list, as on Windows (checked with
      a test link and test data: the handler runs and asks; the question wasn't answered)
- [x] `acmanager://shared?id=…` and `.cmpreset` files opened with CM: CM's question (apply, save or both, "just go"
      for Quick Drive) and the same folders to save to. Handled: post-processing filters, car setups (and "save as
      generic"), controls and FFB presets, video/audio/apps presets, CSP settings, assists, Quick Drive presets
      (CM's format: applying sets car, track, mode, time, temperature, wind, weather, date and assists; mode details
      aren't read), race grids, weather (unpacked into content/weather), track states, custom showroom/previews,
      LOD and baked-shadow presets (saved for CM on Windows), results. Real Head Motion and user championships get a
      note. Checked with local preset files in test data (`ACTOOLS_SHARED_CHOICE=Save|Apply|…`): a CM Quick Drive
      preset applied and saved, a video preset and a race grid saved. Loading by id from CM's service not tried
- [x] `acmanager://csp/install?version=…` (a build, `latest` or `recommended`) and `csp/preview` (CM's file servers
      only), as in CM: asks, installs through the CSP page's installer and turns CSP on. `acmanager://replay?url=…`
      downloads (zipped unless `uncompressed`) and plays the replay; `.acreplay` files opened with CM play too.
      `ACTOOLS_LINK_TEST=1` follows links without installing or starting anything: the manifest lookup found
      `recommended` = 0.2.11 (build 3465), a preview link from another server was refused. Installing not tried
- [x] Desktop integration: `.cmpreset` and `.acreplay` MIME types (`packaging/content-manager-mime.xml`), installed by
      install.sh and the PKGBUILD, with Content Manager as their handler
- [x] `acmanager://race/quick?preset…` (CM's Quick Drive preset, inline as `presetData`, a `presetFile` or plain;
      `loadPreset` only shows it) and `race/config?config…` (a prepared race.ini), both with optional `assists…`, as
      in CM: they start AC without asking, like on Windows. Checked as a dry run: the Celica preset came up in
      Hotlap at Magione, the race.ini named the Lister at Magione
- [x] `acmanager://race/online?ip=…&httpPort=…` opens the server in the online tab (CM joins at once with the
      link's car; here joining stays a click, as for `race/online/join`)
- [ ] Remaining links: `race/csp`, `race/raceu`, `live`, `lobby`, `rsr`, `importwebsite`,
      `loadgooglespreadsheetslocale` (each belongs to a service the port doesn't have yet)

### Command-line tool (`Linux/AcTools.Cli`)
- [x] `cars`, `drive <car> <track>`, `load [--verbose]` (content load test, video settings and
      layout storage checks), `image <file> [width]` (decode test)
- [x] `scan <source>` (what CM would install, nothing installed), `install <source>` (use with
      `ACTOOLS_AC_ROOT` pointing at a test copy of AC), `pack <car> <file.zip>` (CM's packer)

### Avalonia app (`Linux/AcManager.Avalonia`)
- [x] Main window: drive / content / settings, loading screen, notifications, progress overlay
      for CM's waiting dialogs, title-bar progress
- [x] CM dialogs as Avalonia windows: messages (with "don't ask again"), errors, prompts,
      file and folder pickers
- [x] Async image control with a size-limited cache
- [x] WPF-style command re-query after input
- [x] **Quick Drive**
  - [x] Car and track lists with CM's filter syntax, previews, skins, layouts
  - [x] Time, temperature (road temperature as CM calculates it), weather, track state
  - [x] Assists panel on CM's own assists code (saved as `qdassists`) with four presets
  - [x] Practice, Hotlap, Race, Track day
  - [x] Weekend (practice and qualifying lengths, then the race), Time attack, Drift (start in pits or on the
        line), Drag race (one opponent, matches, warning when the layout isn't tagged “drag”); same defaults as CM
  - [x] AI grid: count (limited by pit boxes), same car or a CM car filter, strength with spread,
        aggression, laps, starting position, distinct skins, driver names (fallback list),
        warning when a layout has no AI line
  - [x] Result line: best lap, laps, finishing position
- [x] **Race UI** (F6, CM's `IGameUi`): overlay while AC starts and runs (progress, CSP data sub-progress,
      Cancel / Close the game), then a results window: standings per session, your laps with sectors, cuts and
      tyres, best laps highlighted, replay name / keep / watch (CM's ReplayHelper); "No results" note with CM's
      log analysis when the game closed early
- [x] **Content**
  - [x] Cars: list, specs, tags, description, errors, skins, Drive, open folder, enable/disable, reload
  - [x] Tracks: list, layouts with outlines, specs, tags, description, errors, same actions
  - [x] Skins: per car, large previews, edit name/driver/team/number/country and save
  - [x] Showrooms: details, ambient sound toggle, actions
  - [x] Weather: type, ranges, clouds and fog values, actions
  - [x] Batch actions (CM's BatchAction classes) on cars, tracks, showrooms and weather: Ctrl/Shift-click or
        Ctrl+A to select several, then enable, disable, remove (to the bin), add tag, replace names, rating,
        favourites, pack (with CM's pack options); options are built from each action's own properties and saved
        by CM; selection kept after enabling/disabling
  - [x] Replays (CM's ReplaysManager): newest first, CM's filter, car preview and track outline, recorded date,
        size, driver, cars, time of day, weather, quality; rename, watch (CM's replay start through Proton), open
        folder, delete to the bin, batch actions
  - [x] Lap times (CM's LapTimesManager): every source CM reads (CM's own storage, AC's personalbest.ini,
        Sidekick, Race Essentials), newest first, filter by car or track; new best laps are saved after each
        race again (the listener wasn't started on Linux before)
  - [x] Screenshots: AC's `screens` folder, newest first, view (system viewer), delete to the bin, updates live
  - [x] Install (CM's ContentInstallation): drop archives or folders on the window or pick them; CM scans them
        and lists what it found (new or update, with CM's update options: update over existing files, clean
        install…); nothing is installed until Install is pressed; archive passwords; zip/rar/tar through
        SharpCompress, 7z (solid) through the system's `7z`/`7zz`/`7za` in place of CM's 7-Zip plugin
- [x] **Settings**
  - [x] Controls (CM's ControlsSettings): input method, detected controllers, wheel and pedal axes with live
        values (steering degrees, filter, speed sensitivity, invert), gear/car/view buttons with wheel and
        keyboard bindings (assign by moving/pressing, clear), force feedback (gain, filter, minimum force,
        kerb/road/slip/ABS effects, invert, enhanced understeer)
  - [x] Content Manager: driver, race start options, replays, AC folder
  - [x] Proton: build, extra environment variables, Proton log, detected paths
  - [x] AC video, audio, gameplay/system/force-feedback extras
  - [x] Custom Shaders Patch (CM's PatchUpdater/PatchHelper/PatchSettingsModel): installed version and state,
        CM's version list (recommended, tested, latest preview, all on request) with Install (confirmed first) for
        updating or rolling back, auto-update mode and period, "download missing data before a race" (CSP's
        car/track configs, VAO, textures before each race, as on Windows); settings for every CSP module with
        switches, sliders, choices and text, reset to defaults
- [x] Debug switches: `ACTOOLS_SCREENSHOT`, `ACTOOLS_SCREENSHOT_PAGE` (cars, tracks, skins, showrooms, weather,
      settings-cm/appearance/proton/controls/video/audio/gameplay/ingame/cameras/csp/csp-config (`ACTOOLS_CSP_PAGE=<file.ini>`), race, mode-<name>, race-running, race-result, install, replays, laptimes, screenshots, online, updates, apps (`ACTOOLS_SCREENSHOT_SUBPAGE=lua`), genericmods (`ACTOOLS_GENERICMOD_TEST=<mod>` toggles a mod, test AC folder only), driverfonts (`ACTOOLS_SCREENSHOT_SUBPAGE=fonts`, `ACTOOLS_USINGS_SCAN=1`), raceresults (`ACTOOLS_SCREENSHOT_SUBPAGE=<n>` picks a result; `XDG_DATA_HOME` gives a test data folder), `ACTOOLS_FILTERBY=<tab>` (opens the Filter by panel), `ACTOOLS_FILTER=<filter>` (filters cars/tracks; not saved), `ACTOOLS_TRACKSKIN_TEST=<skin id>` (toggles a track skin, test AC folder only), `ACTOOLS_EDIT=1` (opens the car or track editor), `ACTOOLS_CAREDIT_TEST=<car id>` / `ACTOOLS_TRACKEDIT_TEST=<track id>` (save a test edit, test AC folder only), `ACTOOLS_PRESET_SAVE_TEST=<name>` (apps page: saves an app preset; use a test data folder), `ACTOOLS_COMMAND_TEST=<command>`, `ACTOOLS_SETTINGS_SEARCH=<text>` (with a settings page; `ACTOOLS_SETTINGS_SEARCH_GO=1` jumps to the first match), settings-appearance (`ACTOOLS_THEME`, `ACTOOLS_ACCENT`, `ACTOOLS_SCALE`, `ACTOOLS_BACKGROUND`: a look for that run, not saved), settings-about), `ACTOOLS_SORT=<mode>` (sorts lists without saving), `ACTOOLS_FIX_TEST=<n>` (lists the fixes for the
  first problem shown; with `ACTOOLS_AC_ROOT` set, runs fix n),
      `ACTOOLS_SCREENSHOT_SCROLL=end`, `ACTOOLS_SCREENSHOT_DELAY` (ms), `ACTOOLS_INSTALL_TEST` (source scanned on
      the install page, never confirmed), `ACTOOLS_SELECT_ALL=1` (selects the whole list; with `ACTOOLS_AC_ROOT`
      set, `ACTOOLS_BATCH_TEST=<action class>` applies that batch action),
      `ACTOOLS_RACE_INI_DUMP`, `ACTOOLS_RACE_RESULT` (a race_out.json for the race-result page),
      ppfilters (`ACTOOLS_PPFILTER_TEST=<comment>` saves the selected filter; test AC folder only),
      `ACTOOLS_LAPTIMES_VIEW=<Recent|By track|By car|Grid>`, `ACTOOLS_REPLAY_FOLDER_TEST=<folder>` (moves the
      selected replay; sandbox prefix only), `ACTOOLS_QDPRESET_TEST=<name>` / `ACTOOLS_QDPRESET_LOAD=<name>`
      (Quick Drive presets; test data folder), `ACTOOLS_UNITS_TEST=1` (°C+°F and 12-hour time; test data folder),
      settings-presetspermode (`ACTOOLS_PPM_TEST=1`), `ACTOOLS_COMPAT_DATA=<folder>` (a sandbox Proton prefix),
      online (`ACTOOLS_ONLINE_LIST=<favourites|recent|lan|hidden|…>`, `ACTOOLS_ONLINE_FAV_TEST=1`,
      `ACTOOLS_ONLINE_ADD_TEST=<ip:port>`; test data folder), `ACTOOLS_SCREENSHOT_SUBPAGE=extended|real` (Quick
      Drive's conditions panel; "real" looks up real conditions), settings-about (`…SUBPAGE=releasenotes`),
      `ACTOOLS_SETUPS_EXPAND=1` (car page's setups list open), `ACTOOLS_SETUP_DRIVE=<car id>` (Quick Drive with
      that car's first saved setup), drive `…SUBPAGE=trackstate` (Custom track state values), `ACTOOLS_DATE_TEST=
      yyyy-mm-dd` (with `…SUBPAGE=extended`: sets a specific date; test data folder), page `mode-csp` with
      `ACTOOLS_CSP_MODE=<mode id>` (test data folder), `…SUBPAGE=cspsettings` (the CSP mode's settings), `…SUBPAGE=grid`
      (custom grid editor; `ACTOOLS_GRID_TEST=1` fills a test grid; test data folder), `ACTOOLS_A11Y_DUMP=1` (lists
      inputs without a readable name for screen readers)
- [x] Progress screenshots kept in `Linux/progress-screenshots/` (ignored by git)

---

## 3. Foundations still missing

These block or degrade many features, so they come first.

| # | Item | Why it matters | Approach | Effort |
|---|------|----------------|----------|--------|
| F3 | **Windows build check** — *skipped: can't be done on this Linux machine; needs a Windows box or CI* | Shared files were changed under `#if LINUX`; the Windows build hasn't been compiled since | Build on Windows (or CI) and fix anything the guards broke | S–M |
| F5 | **Steamworks native library** | Steam features (achievements, workshop, some IDs) need `libsteam_api.so` next to the app | Ship or locate it from Steam's runtime; check Steamworks.NET's Linux loading | S–M |
| F7b | **Flatpak** (optional) | Sandboxed install from Flathub | Needs access to Steam's folders and Proton; after the port settles | M |
| F9b | **Commit the work** | Everything since the start of the port is uncommitted | Commit in logical pieces (left for the user) | S |

---

## 4. Drive

### Quick Drive modes
- [x] **CSP new modes**: "CSP mode" in Quick Drive's modes, then which one (traffic, overtake, rally…, found by
      CM's NewRaceModeData in extension/lua/new-modes). The manifest's rules apply as in CM's QuickDrive_Custom
      (base session, fixed AI level/limit, laps, start, penalties, speed limit, forced weather/date/wind,
      `__CM_CUSTOM_MODE`), and a warning shows when the car or track doesn't fit the mode. Fixed in shared code
      (`#if LINUX`): the modes folder path had a Windows backslash. Checked with ACTOOLS_RACE_INI_DUMP (overtake,
      rally); not started in game
- [x] **CSP mode settings**: "Mode settings…" under the mode opens its settings.ini in the config editor (the
      CSP settings page's); values are kept under CM's own key and written to
      `cfg/extension/state/lua/new_modes/<id>__settings.ini` at Go, as CM does (modes without settings leave that
      file alone). Shown with Traffic (`…SUBPAGE=cspsettings`); the write at Go isn't tried
- [x] **Race grid editor** ("Custom grid" in Opponents' cars, "Edit grid…"): one row per opponent with car, skin,
      driver name, AI level, aggression, ballast and restrictor (blank: picked at Go or from the sliders); add the
      selected car or every car a CM filter matches, reorder, duplicate, remove. Saved, and kept in Quick Drive
      presets. Checked with ACTOOLS_RACE_INI_DUMP (cars, skins, names, AI 92, ballast 30, restrictor 10)
- [x] **Saved grids**: "Saved grids" in the grid editor uses CM's "Race Grids" presets in CM's format (mode
      "custom": cars, skins, names, nationalities, AI level/aggression with −1 for unset, ballast, restrictor), so
      grids move between this build and CM on Windows. CM's random modes (same group, filtered, manual) load as
      their candidate cars once each, with a note; cars not installed are left out with a note. Checked with test
      data: saved, reloaded, and two hand-written CM presets (`ACTOOLS_GRID_PRESET_SAVE=<name>`,
      `ACTOOLS_GRID_PRESET_LOAD=<name>` with `…SUBPAGE=grid`). Not opened in CM on Windows
- [x] Race grid: opponents from "same group" (the car's parent and siblings) and from CM's grid modes
      (Data/Grid Types: filters and Lua scripts run in CM's own Lua environment, e.g. "Similar P/W ratio"), with the
      car filter narrowing them as in CM; the mode is kept in Quick Drive presets. Nationality per row in the custom
      grid (suggestions from CM's names data). Checked with `ACTOOLS_QD_OPPONENTS=<source>[:<mode id>]` (pool listed)
      and the race.ini dump; a script error shows the script's message.
- [x] Race grid: "Handpicked" opponents (CM's manual candidates): "Edit candidates…" picks cars (filter, Filter by,
      double-click, Add all shown), each with a priority 1–10 (adding a car again raises it, as CM); opponents are drawn
      with CM's GoodShuffle, so the whole pool is used before a car repeats (also fixes generated opponents always
      taking the first cars of a large pool). Saved in presets. `ACTOOLS_CANDIDATES=<filter>|<filter>…`.
- [x] AI strength range (CM's two-handled slider, shown "90±5%"): opponents spread evenly from strongest to weakest,
      with CM's options (weakest at the front, by power/weight, randomness). Replaces the old fixed −3…+1 jitter; the
      starting range copies it. Saved in presets. `ACTOOLS_AI_RANGE=<min>-<max>[:rev][:pw][:rnd=x][:n=count]`
      (checked in race.ini: 85–95 over 5 → 95 93 90 87 85, reversed 85…95).
- [x] AppImage packaging: `packaging/appimage.sh [--build]` makes the AppDir (AppRun with `--cli` for actools-cli,
      desktop entry, icon) and packs it with appimagetool when present. Checked: the app runs from a read-only copy of
      the AppDir (as when mounted) and `--cli` works. Packed with the user's appimagetool: `dist/Content_Manager-x86_64.AppImage`
      (66 MB, no permission warnings); the AppImage itself starts the app (393 cars listed) and `--cli info` finds Steam,
      AC, the prefix and Proton.
- [x] Drive's skin picker wraps onto more rows and scrolls past three (cars like Kart 125 have 18 skins; the single
      row clipped them). `ACTOOLS_QD_CAR=<car id>` picks a car for screenshots.
- [x] Right-click a car or track in Drive (or Menu key) to favourite or rate it; the details show the same marks
      (CM's Ratings.data). `ACTOOLS_RATE_MENU=1`.
- [x] Large previews (Drive, cars, tracks, skins, showrooms, weather, replays, online) show the whole image instead of
      cropping it on big windows. `ACTOOLS_SCREENSHOT_SIZE=<w>x<h>` for screenshots.
- [x] AI aggression range, as CM's (two handles, "30±20%", calmest at the front, randomness). Both ranges have a
      "Use a range (±)" switch in their ⋮ menu: off, a single slider and one value for every opponent (the lower value
      is kept for when it's turned back on). Strength's range starts on (it replaced the old spread), aggression's off.
      Checked in race.ini: off → 95 for all; aggression 10–50 over 5 → 50 40 30 20 10, reversed 10…50.
      `ACTOOLS_AI_RANGE=…[:off][:aggr=<min>-<max>[,rev]]`.
- [x] **Quick Drive presets** (under Go: pick a saved setup to load it, or "Save as…"): car, skin, track and
      layout, mode and its options, conditions, opponents, assists. Checked with test data: a saved preset, edited
      and loaded, gave a race.ini with its track, car, laps and opponents (`ACTOOLS_QDPRESET_TEST=<name>` saves,
      `ACTOOLS_QDPRESET_LOAD=<name>` loads). "Presets per mode" is in settings
- [x] **Real conditions**: "Use real time and weather" (in the weather link's panel) sets the track's local
      time, its weather now (mapped to an installed weather), temperature and wind, through CM's own
      `RealConditionsHelper` and services. Checked with Magione: local time, "light rain, 13 °C" and wind filled in
- [x] **Extended conditions**: a link under Weather opens time speed (0–60×), wind (speed range, direction or
      random direction) and random weather (picked at Go); saved with Quick Drive presets. Checked with
      ACTOOLS_RACE_INI_DUMP: TIME_MULT and [WIND] as set
- [x] **Specific date** (conditions panel; CM's `__CM_DATE`, used by CSP) and a **custom track state** ("Custom"
      in Track state, with "Edit values": grip at start, grip kept, randomness, laps per 1%; no PRESET, as CM's
      editor). Both saved and kept in Quick Drive presets. Checked with ACTOOLS_RACE_INI_DUMP (date also after a
      restart)
- [x] **Car setups**: "Drive" on a saved setup (car page) opens Quick Drive with the car, the setup's track and
      "Setup: name (✕)" under the skins; Go passes it as CSP's `_EXT_SETUP_FILENAME`, as a path AC sees under
      Proton (`C:\users\steamuser\Documents\…`, `ProtonEnvironment.ToWindowsPath`). Needs CSP in game (not
      tried in game). Checked with ACTOOLS_SETUP_DRIVE + ACTOOLS_RACE_INI_DUMP
- [x] **Ghost car** (hotlap), **jump-start penalty** choice (race, weekend), **penalties** toggle; the ideal
      line is in Assists. Checked with ACTOOLS_RACE_INI_DUMP. Fixed setup is left to AC's default (CM sets it
      only for special events)
- [x] **Randomise** car/track: Random buttons by the filters, picking from what the filter shows (not click-tested)
- [ ] **Live race info**: lap/position from shared memory while AC runs (needs the Wine shared-memory
      bridge, see §10). **M**

### Content updates (CM's CupClient)
- [x] "updates" tab under content: installed cars, tracks, showrooms, apps and filters with a newer version in
      CM's registries (21 found in the check), with the changelog and author; Update goes through CM's installer
      (confirmed on the install page; manual-only updates open their page), "Skip this version", the mod's page

### Online (CM's OnlineManager and ServerEntry)
- [x] Server list from the Kunos lobby and the third-party lists CM knows (9000 servers loaded in the check),
      filter by server, track, car or country, hide empty/full, installed content only, most drivers first
- [x] Details fetched from the server when selected: drivers, ping, time left, time of day, sessions, cars (missing
      ones marked), who's connected, password; Join (CM's join code, starts AC through Proton; disabled while
      content is missing)
- [x] Steam ID read from Steam's own `config/loginusers.vdf` on Linux (CM looked it up through the registry; the
      online lists need it)

### Other drive sections
- [x] **Online lists**: a picker beside the filter shows all servers, Favourites, Recent, LAN, Hidden or lists of
      your own (CM's "Online servers" text files, shared format); ★ and Hide on a server; "Add…" scans an address
      (ip:port, ranges, several) and adds what it finds to favourites or the list shown. Checked with test data:
      favouriting and adding 103.15.236.243:27771 wrote CM's `Favourites.txt`; the real folder stayed empty. The
      LAN list (a local network scan, as CM's LAN tab) wasn't tried
- [x] **Online filter and sorting**: CM's server filter syntax (`track:`, `car:`, `country:`, `drivers>5`, `full`,
      `password`, `booking`, `& | !`…, CM's ServerEntryTester) when the text uses it, plain words as before; sort by
      players, name, ping, free slots or cars. Checked: "country:australia & !full" by free slots gave 242 of 9000
      (`ACTOOLS_ONLINE_FILTER`, `ACTOOLS_ONLINE_SORT`, not saved). `drivers` counts drivers from each server's
      details, as in CM
- [x] Online details: the server's description, conditions (weather, temperatures, wind, grip) and rules (ABS/TC,
      stability, clutch, blankets, fuel/tyre/damage rates, tyres out, contacts) from CM's extended information.
      Checked on a live public server (`ACTOOLS_ONLINE_SELECT_EXTENDED=1`).
- [x] Quick Drive: "Filter by" next to the car and track search boxes (the content pages' panel: brands,
      categories, countries, DLCs, ratings with favourites, tags); Random picks from what the filter shows.
      Screenshots with `ACTOOLS_FILTERBY=cars:brands` / `tracks:ratings`.
- [ ] **Online, remaining**: third-party lists as separate entries, booking, downloading missing content from
      links servers give. **M**
- [x] **Kunos career** (drive → career): series in AC's order with progress and locks, description, medals and
      goal (single events) or standings (championships), events with the place taken and Go (CM's own
      `GoCommand`, so progress is recorded as on Windows). Shown with the real data; AC's launcherdata and cfg
      unchanged. Go wasn't clicked (it starts AC)
- [x] **Special events** (drive → special events): filter, preview, conditions, the place targets, difficulty (AI
      level), best place, Go (CM's `GoCommand`, not clicked). Shown with the real data, files unchanged
- [x] User championships (drive → championships): CM's `.champ` files in the prefix's Documents/Assetto Corsa/champs,
      rounds with conditions and the place taken, standings, the player's car, Go for the next round (the same start
      properties as CM, with Quick Drive's assists) and Reset. Points and places come from CM's shared handler and go to
      AC's launcherdata/filestore/champs.ini. Checked in the sandbox prefix with a test championship: race.ini dump
      (`ACTOOLS_CHAMP_INI_DUMP`, `ACTOOLS_CHAMP=<id>`) and a made-up race result through CM's Finished handler
      (`ACTOOLS_CHAMP_FAKE_FINISH=1,0,2`: P2, 8 points, standings right). AC was not started.
- [x] **User championships, editing**: "New championship" (CM's default file) and "Edit championship": name,
      description, difficulty, cars on track, time speed, coherent time, your car and skin, opponents (car, skin,
      name, AI level and aggression; "fill with the player's car"), practice/qualifying, penalties, jump start,
      points per place, best-lap and pole points, goal, and rounds (track layout, laps, weather, time, temperature,
      track state, description; reorder, remove). CM's UserChampionshipObject saves it, in CM's files. Checked in the
      test prefix: created, filled (3 drivers, 2 rounds), saved and reopened with the same values; removed after
- [ ] **User championships, remaining**: CM's generated grid (filters, AI level spread) as opposed to a fixed list;
      real conditions for rounds; preview image and crop; sharing championships. **M**
- [ ] **Grid finder**, **RSR**, **SRS**, **World Sim Series**, **RaceU**, **user live service** —
      third-party services; check which still exist before porting. **M each**
- [x] **Race results** history (content → results): the app now saves each result like CM does on Windows
      (RaceResultsStorage, Progress/Sessions, with the race.ini); the page lists them with the results window's
      standings and laps. Checked with copies of AC's last two results in a test data folder (XDG_DATA_HOME)

---

## 5. Content

- [x] **Filter-by panels** (cars and tracks, "Filter by" next to the filter box): brands (with badges), the data
      pack's categories, countries, DLCs (plus base game and mods), favourites and ratings, tags, each with its
      count; picking one puts CM's filter for it in the filter box. Counts checked against the filtered lists
- [x] **Sorting** for lists, next to the item count: cars by name, brand, year, power, weight or newest; tracks by
      name, country, length, year or newest; showrooms and weather by name or newest; replays newest, name or size
- [x] Fixed: the "Filter by" button had no button look (an Avalonia subclass needs `StyleKeyOverride` to get
      its base control's theme)
- [x] Grouping in lists: sorting cars by brand, country, class or year, or tracks by country or year, shows a
      header above each group (the header sits inside the first item, so it highlights with it)
- [x] **Car batch actions** from CM's cars list: fix brand, fix car class, sort & clean tags, recalculate weight,
      update P/W ratio, update brand badge, update car's logo, unpack / pack car data (same options and saved
      values). Apply now saves what it changed (CM leaves that to a prompt on closing), and closing the window asks
      about unsaved changes as CM does (that prompt not tried). Fix brand, weight and P/W checked on the test AC's cars
- [x] **Skin batch actions** (skins page, Ctrl/Shift-click): CM's common set plus set name from ID, add prefix or
      postfix, reset priorities, remove numbers, remove / create UI files, pack. "Set name from ID" checked on a
      test AC car (saved, then restored)
- [x] **Render batch actions** (`ViewModels/LinuxRenderBatchActions.cs`): "Update previews" for cars (every skin of
      the selected cars in one run of CustomPreviewUpdater) and for skins (the tool shoots whole cars, so the other
      skins' previews are kept aside and put back), with a preset choice; "Update liveries" (CM's: the style, shape and
      number style last used in the livery icon editor, "Random shape" on by default). Checked in the sandbox: 17
      previews of 2 cars in 24 s (`progress-screenshots/*batch-previews*`), liveries for 2 skins
- [x] **Batch actions, the rest** (cars page): "Recalculate curves" and "Fix specs format" (CM's car page code,
      same stored options; checked on 5 sandbox cars, ui_car.json restored); "Update ambient shadows" (CM's renderer
      in TrackMapTool's new `shadows` mode, through Proton, with CM's last-used shadow params; old files to the trash;
      4 of 5 sandbox cars; the RSS fails as in CM, its model is protected); "Re-save car model" (4 models re-saved
      byte for byte, still readable); "Analyze" (the car analyzer, below). Linux keeps .NET Framework's number
      formatting (G15/G7) in the shared ToInvariantString and ini writing, so values like "4.6 kg/hp" aren't saved
      as "4.6000000000000005"
- [x] **Car analyzer** ("Analyze" batch action, `Controls/CarAnalyzerView.cs`): CM's content repairs
      (AcManager.ContentRepair and the UI-side repairs, compiled as they are) list each car's issues with CM's text
      and fixes (the first data fix asks once, as in CM; hide; reload; folder; replace sound with a car picker). With
      "While analyzing, check some extra cars' details" (settings → content; CM's developer option): CM's A–F grades
      for triangles, COCKPIT_HR/LR, LODs, texture memory, skin size and data similar to other cars. Checked in the
      sandbox: weight and HEADER/VERSION issues found, HEADER/VERSION fixed (data.acd repacked, restored after),
      ratings for 3 cars. `ACTOOLS_ANALYZER_TEST=list|fix=<issue>[;donor=<car>][;loss=<0…0.95>][;ratings]` after
      `ACTOOLS_BATCH_TEST=Analyze`
- [x] **Delete** (to trash) with confirmation; **rename / change ID**; **clone** (list item menus, CM's own code;
      CLI `car clone|rename|delete` for checks). Clone and change ID checked in the test AC folder
- [x] **Editing car data** ("Edit" on the cars page): name, brand, class, country (suggestions from installed cars),
      year, tags, description, specs, author/version/website, parent car (variants listed), brand badge (CM's badge
      library or a PNG) and upgrade icon (drawn from a label like "S1", or a PNG). Writes ui_car.json through CM's
      own SaveAsync; Cancel reloads. Checked in the sandbox (year, tags, parent, upgrade icon saved; diffed)
- [x] **Editing track data** ("Edit" on the tracks page): name, country, city, year, tags, geotags (kept as typed),
      description, specs, credits; multi-layout tracks get a layout picker (each layout has its own ui_track.json,
      Save writes all). Checked in the sandbox; opening it on real tracks left every ui_track.json unchanged
- [x] **Car variants view**: under the car's name, its family (parent and variants, with upgrade icons); click one
      to select it (the filter is cleared if it hides it). Lists now select the first match when the filter hides
      the selected item, as CM does
- [x] **Ratings and favourites** on the car and track pages (CM's own Ratings.data, so the same as on Windows;
      filter with `fav+`, `rating>3`). Shown, not clicked here (no input automation)
- [x] Notes on items (cars and tracks; CM's Progress/Notes.data, saved when the box loses focus)
- [x] **Track skins** (tracks page): CM's skins from skins/cm_skins with tick boxes; CM links the chosen skins'
      files into skins/default by priority. Linux versions of FileUtils.GetMountPoint/GetFileSiblingHardLinks
      (stat-based, in LinuxFileOperations). Checked in the test AC folder: two skins by priority, removing one;
      viewing real tracks changes nothing
- [x] **Car setups** (local): a "saved setups" panel on the car page, grouped by track ("generic" for any
      track), with Show and Delete (to the bin). Shown with the real Ferrari 458 setup; setups folder unchanged
- [-] **Remote setups**: CM has no remote source left (`CarSetupsRemoteSource` only has `None`; the setup
      market it used is gone), so there's nothing to port
- [x] **Setup editor**: "Edit" on a saved setup opens its values in tabs (the car's setup.ini items via CM's
      CarSetupEntry: names, ranges, steps, defaults with reset; gear ratios as lists with the top speed each
      gives; tyres). Save writes the file, Cancel drops the edits. Items that share a name get their corner
      ("Bump, front right"). Checked in the test AC folder and sandbox prefix: pressure 30, fuel 35 and a damper
      at 7 clicks saved as such; Cancel left the file unchanged; real setups unchanged
      (`ACTOOLS_SETUP_EDIT=<setup>`, `ACTOOLS_SETUP_EDIT_SET="KEY=value;…"`, `ACTOOLS_SETUP_EDIT_CANCEL=1`, `ACTOOLS_SETUP_EDIT_RENAME=name@track`)
- [x] Setup editor: name and track (applied on Save; CM renames or moves the file). Checked in the sandbox prefix:
      `generic/linux_edit_test.ini` became `linux_skin_test/linux_renamed.ini` (`ACTOOLS_SETUP_EDIT_RENAME=name@track`)
- [x] Setups: "New from defaults…" (every item at CM's default, the car's default tyres, AC's file format; opens in the
      editor) and "Compare…" (two setups side by side, differences highlighted). Checked in the sandbox prefix
      (`ACTOOLS_SETUP_NEW=<name>`, `ACTOOLS_SETUP_COMPARE="a|b"`: 2 differences found, as made).
- [x] Units in setup values: CM's ControlsStrings/AppStrings lookups from shared code had no resources on Linux
      ("Common_PsiPostfix" showed); registered (Platform/SharedStrings.cs), with ToolsStrings for content names.
- [x] **Replays, categories**: a folder box beside the name (existing folders suggested; empty is the main folder)
      moves the replay with CM's own rename; "Folder" sort groups the list by folder. Checked in the sandbox prefix
      (a copy moved into `replay/Bathurst`); real replays unchanged
- [-] Replays: editing the weather or time is commented out in CM itself (`ReplayObject.ReplaceWeather`);
      uploading goes with "Sharing" (§8)
- [x] **PP filters** (content → pp filters): list (the one in use marked), the ini in a text editor (Save or
      Ctrl+S), Use (picks it in video settings), clone, enable/disable, delete to the bin. CM's "Test" starts AC
      and is left out. Checked with the test AC folder: a save added one line and left the rest byte-identical;
      real filters unchanged (`ACTOOLS_PPFILTER_TEST=<comment>`)
- [x] **Python apps** and **Lua apps** (content → apps): lists, details, enable/disable (CM moves the folder),
      "load in the game" for Python apps (AC's cfg/python.ini), Python apps' own settings files with the CSP
      settings editor. Checked on the real apps folder with the test prefix: app settings files unchanged
- [x] **Driver models**, **fonts** lists (content → drivers & fonts): enable/disable, font bitmaps, CM's
      "which cars use it" scan (read-only)
- [x] **Generic mods** (content → mods): CM's JSGME-style mods from AC/mods with the shared GenericModsEnabler
      (JSGME.ini, backups in !BACKUP, install logs, hard links via LinuxFileOperations, conflict warning, details
      with description and files). Checked in the test AC folder: enabling hard-linked files and backed up the
      replaced one, disabling restored it and removed the added file
- [x] **Server presets** (dedicated server management, see §8)
- [x] **Install from links**: "Add link…" on the install page hands http(s) links to CM's installer, which
      downloads through its loaders (direct, Google Drive, Mega, Dropbox, OneDrive, Yandex Disk…) and shows them in
      the same list with progress, then the usual confirm step. Not tried: downloading a test file needs your OK
- [ ] **Downloads, remaining**: try a real download per loader (Google Drive, Mega…) on Linux. **S**
- [x] **Error fixing**: CM's fixes for content errors (see "Content errors" above), and ContentRepair (CM's car
      repair tool) through the car analyzer
- [x] **Car previews**: "Previews" on the cars page shoots new previews for every skin with one of CM's Custom
      Previews presets (CM's CustomPreviewUpdater under Proton; see §9)
- [x] **Track and weather previews** ("Update preview" and "…" on the tracks and weather pages; CM's
      TrackPreviewsCreator and weather page flow): CM's how-to once (same stored key), a race with the current Quick
      Drive settings but that layout or weather (the Quick Drive choices are put back afterwards), then the new
      screenshots side by side to pick one; "…" uses an existing image. Tracks get preview.png at 355×200, weather
      preview.jpg at 1022×575; the old preview goes to the trash. Checked without AC (the race replaced by a race.ini
      dump, a sample image as the shot): right track and weather in race.ini, previews written, sandbox restored.
      `ACTOOLS_PREVIEW_SHOT_TEST=track:<id>[/<layout>]:<image>|weather:<id>:<image>` (only with `ACTOOLS_AC_ROOT`).
      Not done: track skins' previews (CSP track skins)
- [x] **Drag & drop** archives and folders onto the window (goes to the installer)

---

## 6. Settings still missing

### AC settings
- [x] **Controls, settings**: steering scale and debouncing, FFB centre boost and skip steps, gamepad (stick,
      speed, gamma, filter, speed sensitivity, dead zone, rumble), keyboard and mouse steering, system-button
      options (settings → controls). Opening the page left the sandbox and real cfg unchanged
- [x] **Controls presets**: a Preset row on the controls page lists AC's presets and saved setups
      (`cfg/controllers/presets`, `savedsetups`); picking one loads it (CM's LoadPreset), "Save as…" saves the
      current controls as a saved setup, and the current preset shows with "(changed)". Checked in the sandbox
      prefix (loaded "Logitech G27 900 (no H shifter)", saved "Linux test"); sandbox restored, real cfg unchanged
      (`ACTOOLS_CONTROLS_PRESET_LOAD=<file name>`, `ACTOOLS_CONTROLS_PRESET_SAVE=<name>`). Right after saving it
      already reads "(changed)": probably the page writing values back once the preset applies; harmless, to look at
- [x] Controls: brake balance, turbo, TC, ABS, engine brake and MGU-K buttons; H-shifter (device and a button per
      gear); gamepad buttons (with keyboard keys); AC's system commands (button, modifier, keyboard); CSP's commands;
      Fanatec display options. The G29 is detected (8 axes, 25 buttons) and the saved bindings map to it
      (`ACTOOLS_INPUT_MONITOR=<seconds>` logs devices, moving axes, pressed buttons and the assigned pedals).
      Hands-on check with the user's G29 (sandbox prefix): steering followed lock to lock (raw 0–65535 → 0.04–0.99
      sampled; 0.52 centred), throttle, brake and clutch each 0–1, paddles, △ and L2 registered (the monitor samples
      twice a second, so short presses can be missed; a raw read saw every press).
- [ ] **Controls, remaining**: a hands-on check of Assign with the G29 (clicking Assign, then a button or the
      H-shifter, needs the user at the page); force feedback can only be felt in AC; Logitech wheel range
      (Logitech's SDK is Windows-only: Oversteer or `ltwheelconf` on Linux). **S**
- [x] **Camera settings** (settings → cameras): onboard (FOV, horizon lock, glancing, shaking, G-forces), other
      cameras, both chase cameras, orbit. Opened on the test prefix; cfg files unchanged
- [x] **Apps / Python**: per-app "load in the game" switch and each app's own settings files (content → apps),
      plus CM's app layout presets (which apps are on and where their windows sit; CM's Presets/In-Game Apps,
      shared with Windows). Saving checked with test data; loading a preset rewrites python.ini and forms.ini,
      as on Windows (not tried on the real files). CM's presets were not set up on Linux before: now they are
- [x] **Damage displayer**, **proximity indicator**, **session info**, **pit menu**, **ghost**, **skidmarks**,
      **driver names**, **messages**, **mouse hider** (settings → in-game; AC's system/cfg files, ranges as in CM).
      Opening it left a copy of the real files unchanged. AC's own launcher settings are left out (the launcher
      isn't used on Linux)
- [x] **Video extras**: custom resolution, triple buffering, post-processing filter (system/cfg/ppfilters),
      graphics.ini (skybox reflections, mip LOD bias). Oculus/OpenVR are in the camera mode list; the Oculus-only
      options (pixels per display, mirror texture) are left out
- [x] **Audio device** selection (settings → audio): PulseAudio/PipeWire outputs by the names Wine gives them
      (sink descriptions), plus skid sound threshold. Not tried in a race: AC's pick needs a check by ear
- [x] **Presets per mode** (settings → presets per mode): rules "when <mode> → apps / video / audio / controls
      preset", in CM's own storage, applied by CM's ModeSpecificPresetsHelper at race start (already in the Linux
      race start) and reverted after. Video and audio pages got "Save as…" preset bars. Rule editing checked with
      test data (`ACTOOLS_PPM_TEST=1`); not tried in a real race
- [x] **FFB post-processing** (settings → controls: gamma or LUT, ff_post_process.ini) and **system options**
      (settings → gameplay: no teleport after the race, auto-flip; AC's system/cfg/options.ini). Opening the pages
      leaves fresh copies of the real files byte-for-byte unchanged

### CM settings
- [x] **Appearance** (settings → appearance): dark, light or the desktop's theme, accent colour (CM's presets or
      any #RRGGBB), interface scale 70–200% (text and controls together), background image with opacity. Checked
      with ACTOOLS_THEME / ACTOOLS_ACCENT / ACTOOLS_SCALE / ACTOOLS_BACKGROUND (these don't save)
- [x] **Content** settings (settings → content manager → Content): trash confirmation, car name clean-up and year,
      spec fixes, brand badges, Kunos marks, loading threads, temporary files, CUP registries
- [x] **Drive commands**: before/after a race or replay (settings → content manager → Commands), run with
      `/bin/sh -c` on Linux (shared runner, `#if LINUX`; CM's variables like {car}). Checked with
      `ACTOOLS_COMMAND_TEST=<command>`: ran in AC's documents folder
- [x] Drive extras: apps in AC (settings → content manager → Apps in AC): Camber Extravaganza, Sidekick (tyres,
      brakes, odometer import/export), RaceEssentials, Odometer by Stereo, filled by CM's shared code before each race.
      Checked with fake app folders in the sandbox AC (`ACTOOLS_APPS_TEST=<car>`): all three databases written as CM
      writes them. Quick switches: a "Switches" button by the tabs (CM's switch ids and list, chosen in settings),
      `ACTOOLS_QUICK_SWITCHES=1`.
- [-] RHM (Real Head Motion): CM drives RHM's Windows program through window handles; not on Linux (see decisions).
- [x] **Online** and **sharing** settings (settings → content manager): server list source, refresh, caching
      server, names clean-up, passwords, missing content, pinging, LAN ports; sharing name and options
- [x] **Units** (CM's locale page): temperature in °C, °F or both, and 12-hour time, in settings → appearance and
      used by Quick Drive (shared settings with CM on Windows). Checked with test data (`ACTOOLS_UNITS_TEST=1`)
- [-] **Translations**: the Linux interface is written in English in its own code, so CM's translation packs
      (LocaleUpdater, AppStrings) don't apply to it; CM's shared strings (ToolsStrings) stay English too
- [-] **Debug/dev page**: on Windows it only holds developer test buttons; the Linux equivalents are the
      `ACTOOLS_*` switches listed below
- [-] **Live** services, **plugins**, **web blocks**, **integrated** (Steam/Discord): left out for now. Live
      services and web blocks are web pages inside CM (no embedded browser in the Linux app); CM's plugins are
      Windows binaries (CefSharp and similar); Steam/Discord integrations aren't wired up on Linux
- [x] **Search across settings**: a search box on the settings strip matches labels, section titles, toggles and
      hints on every settings page (fov, ffb, fps and similar short forms too), and jumps to the row and highlights it.
      Pages not opened yet are built first, as opening them would; checked in the sandbox prefix (cfg unchanged)
- [-] **Locale** support (ToolsStrings translations, LocaleUpdater): see "Translations" above

---

## 7. Custom Shaders Patch (CSP)

- [x] **Detection and version** (PatchHelper) shown on the CSP page
- [x] **CSP settings presets**: a presets bar on CSP's settings page (CM's "Custom Shaders Patch Presets" .ini
      files, shared with CM on Windows; CM's own PatchSettingsModel saves and applies them). Checked: saved a
      preset (version 1 format, non-default values only); loading an edited one wrote `REJOIN=1` into the sandbox
      prefix's `cfg/extension/new_behaviour.ini`; real AC's `extension/config` unchanged; sandbox restored after
      (`ACTOOLS_CSP_PRESET_SAVE=<name>`, `ACTOOLS_CSP_PRESET_LOAD=<name>`)
- [x] **CSP settings, values**: key bindings are edited as in CM ("Assign" waits for a key, Escape cancels,
      "Clear"; stored as Windows virtual key codes), file and folder values get CM's picker ("…"; the folder picker
      shim now has a dialog behind it, which CM's other folder settings use too), plugin values a choice of plugins
      with open folder and pack. The same editors serve Python apps' settings. Checked with a sandbox app: F9 saved
      as 120; plugins and file values shown (`ACTOOLS_KEY_ASSIGN_TEST=<key>` on the apps page, test AC folder only).
      CM shows no per-module preview images, so there's nothing to port there
- [ ] **CSP settings, live**: CM's in-race settings popup (CSP asks CM to show it while AC runs; `IS_LIVE__`). Needs
      AC running to try. **M**
- [x] **CSP data** (settings → custom shaders patch → data, `Views/CspDataPage.cs`): CM's six lists (cars
      configs, cars textures, cars VAO, tracks configs, tracks VAO, backgrounds) from CM's server through CM's own
      updaters: entries for installed content with version, installed version, size, author, date, features and
      notes; install / update / reinstall each, "Fetch N entries", the missing-content list, open folder and "Fetch
      automatically". Races already fetched missing data before (GameWrapper). Checked: lists load for the sandbox
      (2 car configs, 1 track config). Installing not tried here (it downloads; see Decisions).
      `ACTOOLS_SCREENSHOT_PAGE=settings-csp-data` with `ACTOOLS_CSP_DATA_LIST=0…5`
- [-] **Track outline in race**: CM on Windows has it switched off too (commented out in `GameWrapper.cs`), so
      the Linux build leaves it out
- [ ] **Check CSP under Proton**: dwrite override is set; confirm CSP features (lights, rain) work. **S**

---

## 8. Online and servers

- [ ] **Steam auth/ticket** for online servers (SteamTicketProvider, Steamworks). Needs F5. **M**
- [x] **Server presets** (content → server): CM's ServerPresetObject in AC/server/presets (the same files as CM on
      Windows). New, delete (to the bin), save; tabs as CM: main (name, passwords, lobby and CM lobby, loop and
      pickup modes, locked entry list, welcome message, track layout with its pit count, ports, packets per second,
      threads, max players, CSP requirement), entry list (car, skin, driver, team, GUID, ballast, restrictor; clone,
      remove, randomize skins), rules (assists, realism, jump start, collisions, voting), sessions (booking,
      practice, qualifying with limit, race by laps or time with extra lap, wait, joining, reversed grid, pit
      window), conditions (time, time speed, several weathers with temperatures and wind, dynamic track) and the
      log. Run, stop and restart start Kunos' native Linux `acServer` (made executable if needed) after CM prepares
      the server's content data. `#if LINUX` in shared code: the native executable, `ss`/`kill` for busy ports
      (CM uses netstat/taskkill), the Windows-only wrapper mode falls back to a direct start,
      ChildProcessTracker (no job objects: running servers are killed when CM exits) and
      ProcessExtension.HasExitedSafe. Checked in the test AC: a preset created and saved in CM's format,
      then run with both lobbies off and a password: acServer loaded the preset, track checksums and entry
      list, started TCP/HTTP listeners; stopped cleanly with no process or port left
- [ ] **Server presets, remaining**: CM's details/wrapper extras (description, content links), plugins list and
      CM's live-conditions plugin settings UI, FTP upload, packing a server for another machine, legal tyres,
      server setups, saved drivers list. **M**
- [x] **Discord rich presence**: CM's AcManager.DiscordRpc through Discord's Unix socket (`discord-ipc-N` in
      `$XDG_RUNTIME_DIR`, its Flatpak/Snap folders or the temp folder; `#if LINUX` in DiscordConnection.cs). As CM:
      "Preparing to race" on the drive/online pages, the race with car, track and session while AC runs (online:
      session, time left, players, a join button), join requests asked in a dialog, and joining a friend's
      race from Discord opens the server in the online tab. On/off in settings → content manager → Discord (CM's
      setting, on by default). Checked against the running Discord app once (by accident, a few seconds: handshake,
      subscriptions and the Quick Drive activity accepted) and against a stand-in socket
      (`ACTOOLS_DISCORD_IPC_DIR`): presence, then a join invitation opening the online tab. Test runs
      (`ACTOOLS_SCREENSHOT`) leave the real Discord alone. Discord's `discord-<id>://` launch link (starting CM
      from an invitation while it's closed) isn't registered
- [x] **Sharing** through CM's sharing service (CM's SharingUiHelper: name, custom ID and a last check as set in
      settings → sharing, then the link copied and shown): "Share" on video, audio, apps, CSP and race grid presets,
      car setups (with car and track, as CM) and post-processing filters. The links open in CM on Windows and Linux
      (`acmanager://shared`). Checked as a dry run (`ACTOOLS_SHARE_TEST=1`: the page's first Share button, stopping
      before the upload): the video preset came out in CM's format. Nothing was uploaded: try one share yourself.
      Not yet: Quick Drive presets (the Linux format differs from CM's), weather, assists

---

## 9. Rendering and previews (Windows-only DirectX code)

`AcTools.Render`, `CustomShowroom`, `PreviewUpdater`, `CustomPreviewUpdater`, `CustomTracksBakery`
and the Kn5 render tools use DirectX 11 through SlimDX. They can't be compiled for Linux as is.

| Option | Notes | Effort |
|--------|-------|--------|
| Run the Windows `CustomShowroom.exe`/preview tools **under Proton/Wine** | Least work; DXVK translates DirectX; the Linux app passes arguments and reads outputs | M |
| Use **AC's own showroom** (`acShowroom.exe` through Proton) | Already how "Kunos showroom" previews work on Windows; needs input automation, which was removed | M |
| Port the renderer to **Vulkan/OpenGL** (e.g. Silk.NET, Veldrid) | Real native viewer; large rewrite | XL |

- [x] **Showroom viewer, AC's own**: "Showroom" on the cars page opens the car and skin in AC's showroom
      (`acShowroom.exe` through Proton, with CM's own `Showroom.Start`: it writes `cfg/showroom.ini` as on Windows)
- [x] **CM's Windows render tools, built here**: `packaging/build-showroom.sh` builds Custom Showroom and
      CustomPreviewUpdater from this repository's own sources (no downloads) as 32-bit .NET Framework 4.8 programs,
      as CM ships them (AcTools.AcdEncryption is x86-only). It compiles against the .NET 4.8 already in AC's Proton
      prefix (`windows-tools/gen_projects.py` turns the old projects into SDK-style ones; `ResxToResources.cs` makes
      the .resources). Output: `dist/windows-tools/`. `build.sh`/`appimage.sh` include them (`NO_SHOWROOM=1` skips);
      the AppImage is 74 MB with them. They run in AC's prefix, so they need .NET Framework 4.8 there (GE-Proton's
      fix for AC installs it; otherwise `protontricks 244210 dotnet48`); the app says so when it's missing.
- [x] **Custom Showroom** (CM's DirectX viewer): first item of the "Showroom" menu on the cars page; runs through
      Proton (DXVK) with the car's main kn5. Checked in a copy of the prefix: Abarth 500 rendered at 60 FPS (HDR,
      shadows, 17 skins, Magick.NET skin editing available), from the dev build and from inside the AppImage; the car
      folder's checksums were unchanged. The window says "Lite Showroom" in Dark mode too: CM's own title for both.
      `ACTOOLS_CUSTOM_SHOWROOM_TEST=<car id>`, `ACTOOLS_CUSTOM_SHOWROOM=<exe>` to use another build.
- [x] **Car preview generation**: "Previews" on the cars page lists CM's Custom Previews presets (built-in from CM's
      data, plus ones saved in CM on Windows), asks, then runs CustomPreviewUpdater for all the car's skins and reloads
      the pictures. Checked on a sandbox car: 2 skins in 6 s with "Dynamic" (`progress-screenshots/*previews*`).
      `ACTOOLS_PREVIEWS_TEST=<preset>` (only with `ACTOOLS_AC_ROOT`), `ACTOOLS_PREVIEW_UPDATER=<exe>`.
      Several cars or skins at once: the batch bar (§5). Still open: editing presets (CM edits them in Custom
      Showroom's previews window, which isn't wired up). **S**
- [x] **Paint shop**: "Paint shop…" on the skins page (`Controls/PaintShopEditor.cs`). CM's rule code
      (`AcManager/PaintShop/*.cs`) is compiled as is (one `#if !LINUX` around the Magick plugin check), so rules come
      from the same places: the car's `ui/cm_paintshop.json` (with its `ui/cm_paintshop/` files or `.zip`), CM's
      "Paint Shop" data, CM's server, or a guess from the model. Every item type has CM's controls: car paint (colour,
      flakes, colour replacements, pattern, reflection/gloss/specular), patterns (palette colours, decals), colours
      (picker or allowed values), tinted windows, replacements, licence plates (CM's Lua styles, inputs, preview
      mode, compression); number, flag (country) and labels (pilot…) for the skin; turning an item on turns off others
      that replace the same textures. The textures are drawn by `PaintShop/LinuxPaintShopRenderer.cs`, a CPU port
      (Magick.NET) of CM's DirectX compositing and `SpecialPaintShop.fx` (colour, flakes, tint and tint masks, maps,
      patterns with overlays/underlays/AO, colourful patterns, channel mapping, desaturate/normalize, mask
      thresholds, flags, decals, numbers and labels), and saved as DDS with CM's format choices (DXT1/DXT5 via
      Magick, uncompressed formats and HDR float by its own writer). Saving into the skin puts the replaced
      textures in the bin; "Save as a new skin" starts from the model's textures as CM does, then makes the livery
      icon; both write `cm_skin.json` (read back next time, same format as CM's) and shoot a new preview with the
      previews tool (other skins' previews are kept). No 3D view (that's DirectX): the changed textures are shown
      flat, and "Custom Showroom" shows the saved car. Checked in the sandbox: Viper (car paint, colours, US plate,
      save into the skin, 6 files to the bin), Celica (new purple skin with plate and preview), Abarth (guessed rules,
      CM's server had none), Lister Storm (pattern with flag, number and label). Real cars' checksums unchanged.
      `progress-screenshots/*paintshop*`. Fixed on the way: plate backgrounds weren't found (CM lowercases paths),
      and WPF colours now go to JSON as "#AARRGGBB" like on Windows.
      `ACTOOLS_PAINTSHOP_TEST=<car>:<skin>[:enable=<item>][:color=<RRGGBB>][:number=<n>][:flag=<country>][:texture=<name>][:save|:savenew=<id>|:close]`
      (skins page; saving only with `ACTOOLS_AC_ROOT`). **XL**
- [x] **Brand badge / upgrade icon / livery icon editors**: brand badge (library or file) and upgrade icon (label or
      file) are in the car editor. "Livery icon…" on the skins page (`Controls/LiveryIconEditor.cs`) builds CM's own
      livery pieces (`Data/Livery/{Styles,Shapes,Numbers}/*.xaml`, WPF XAML) as Avalonia controls: style, shape,
      number style, number and colours (guessed from the skin's preview with a port of CM's colour guess, or picked
      from CM's palette), random shape, save, and "Save for all skins…" (asks; each skin gets its own colours and
      number). Colours come from the skin's paint texture when the car has paint shop rules (CM's guess, checked on
      the Celica: #C68305, the texture's average), else from the preview. Replaced livery.png files go to the bin. Checked in the sandbox on the Formula RSS 3 (15 skins,
      `progress-screenshots/*livery*`); the real car's checksums were unchanged. Not done: XAML features CM's pieces don't use (only the subset they use is read).
      `ACTOOLS_LIVERY_TEST=<car>:<skin>[:<style>:<shape>][:save|:saveall]` (skins page, saving only with
      `ACTOOLS_AC_ROOT`)
- [x] **Track map / outline generation**: "Map…" on the tracks page opens an editor: a new map from the AI lane
      (lane width) or from the track model (road meshes by name; starts from the track's surfaces marked as valid track,
      as CM does), then an outline from it (rotation, scale, offsets, line width, CM's defaults); both are previewed
      and saved separately (the replaced files go to the bin). Rendering uses CM's own TrackMapRenderer and
      TrackOutlineRenderer through `windows-tools/TrackMapTool` (new, small; built with the other tools and run under
      Proton). Checked: Magione from the AI lane matches Kunos's map (344×860 against 343×862) and from the model
      (339×858, with pit lane); saving in a sandbox copy replaced map.png, data/map.ini and ui/outline.png and put the
      old ones in the bin; the real track's checksums were unchanged. `ACTOOLS_TRACK_MAP_TEST=<track>:<rotation>[:save]`
      (save only with `ACTOOLS_AC_ROOT`). Not done: CM's per-track saving of outline settings, dimmed other layouts
      (the tool takes them: `extra=`), and picking surfaces from a list
- [x] **Scripted car textures** (`ui/cm_textures.lua`, CM's race textures: LCD temperature, weather icon, track
      map…): run before a race as on Windows, with CM's MoonSharp script context; the drawing (CM's WPF/DirectWrite
      canvas) is redone with Magick.NET (`AcManager.Tools/Platform/CmTexturesScriptCanvas.cs`): bitmap fonts, system
      fonts through fontconfig, images, the track map, weather icons, CM's margins/alignment/stretch/rotation. Checked
      on a sandbox copy of the Formula RSS 3 at Magione: LCD.dds matches the layout of CM's own render
      (`progress-screenshots/*race-textures*`); the real car's checksums were unchanged.
      `ACTOOLS_RACE_TEXTURES_TEST=<car>:<track>:<weather>` (only with `ACTOOLS_AC_ROOT`)

---

## 10. Tools and miscellaneous

- [x] **Content tools** (content → tools, as CM's page): car analyzer for every car; **KsAnim switch generator**
      (frames of node names from the car's model, the .ksanim and the suggested CSP config); **CSP track patches
      optimizer** (duplicate textures taken out of models CSP configs insert, marked ".cleaned"; also looks in CSP's
      current `config/tracks/loaded`; no BC7 re-encoding, which needs CM's Windows plugin); **tree** and **UV2 model
      converters** (CM's AcTools.ExtraKn5Utils, now built for Linux: watched conversions, redone when the FBX
      changes). Checked: a 3-node, 2-frame .ksanim from the Lister's model; the optimizer found nothing in a copy of
      ks_drag's lights (CSP ships it cleaned already) and cleaned a test insert (a copy of a Magione model: 5.6 MB →
      4 KB, still loads; test files removed). Tree/UV2 converters not tried (no FBX at hand). Switches:
      `ACTOOLS_CONTENT_TOOL=<name>`, `ACTOOLS_KSANIM_TEST`, `ACTOOLS_CSP_OPTIMIZER_TEST=scan|all`, `ACTOOLS_TREE_TEST`,
      `ACTOOLS_UV2_TEST`
- [ ] **Content tools, remaining**: LOD generator (CM's 1,400-line dialog around Blender/MeshLab/MeshOptimizer, which
      exist on Linux: feasible, large), BC7 upgrader (CM's `bc7.exe` plugin, a download; could run under Proton),
      files compressor (NTFS compression, nothing to do on Linux), tyres tools (FANN plugin). Batch previews updater:
      covered by the "Update previews" batch action (no per-skin choice yet). **M–L**
- [x] **Lap time sources** ("Sources" on content → lap times: each source on/off, where new lap times are saved)
      and **removing entries** (right-click a lap time, with a confirmation). Removing not tried on real lap times
- [x] **Lap times views**: Recent, By track and By car (best lap per car/track, gap to the fastest) and CM's
      grid (tracks × cars, the fastest per track in accent). The "Old AC database" (LevelDb) source isn't built on
      Windows either. `ACTOOLS_LAPTIMES_VIEW=<view>` picks one for screenshots without saving it
- [ ] **Player stats**: most used cars/tracks, top speed, distance. Needs AC's shared memory, which stays
      inside Proton for now (same bridge as live race info, §4). **M**
- [x] **CUP, remaining**: registries are checked 1.5 s after start, as CM does; the car and track lists show ⬆ on
      items with an update, and the selected one shows "v… available" with Install update, Ignore and Report.
      Shown with the real registries (16 ASR Formula 1991 cars have v1.1). Install/Ignore/Report weren't clicked
      (Report goes to the registry's server; Install uses the update page's flow, already checked).
- [ ] **Workshop** (CM workshop upload/browse). **L**
- [ ] **App updater** for the Linux build (or leave updates to the package manager). **S–M**
- [x] **About page** (settings → about): version, .NET, the folders in use (data, this session's log, AC, Steam,
      prefix, AC's documents) with Show buttons, Proton build, links
- [x] **Release notes** (settings → about → "Show release notes"): CM's changelog, newest expanded. CM's library
      fails to parse its own date under some locales (en-AU), so it's loaded with the invariant culture. Note: the
      newest upstream release is 0.8.2913, newer than the 0.8.2870 sources this port is built from
- [-] CM's "important tips": written for Windows (paths in AppData, Custom Showroom, paint shop…), so left out
- [ ] **Telemetry / shared memory readers** (AcTelemetryListener, SharedMemory) under Proton:
      AC's shared memory lives inside Wine; needs a small bridge (e.g. a Wine-side helper that
      copies the mapping to a Linux file or socket). **M–L**
- [ ] **Hotkeys during race** (ExtraHotkeysRaceHelper overlay, removed on Linux). **M**
- [ ] **Auto-clicking AC's start button** (AcMousePretender, removed on Linux; only needed when
      AC's launcher is used). **S** (likely unnecessary)
- [ ] **AC Service starter** (SidePassage, Windows-only by design). Won't do.
- [ ] **Logitech wheel range** (LogitechSteeringWheel SDK is Windows-only); use `ltwheelconf`
      or the kernel's `hid-logitech` sysfs range instead. **M**

---

## 11. Interface polish

- [x] Scroll the selected item into view on start-up (cars, tracks, showrooms, weather, replays)
- [x] Ctrl+F focuses the filter box of the page on screen
- [x] F5 reloads the selected item, Enter opens the selected car or track in Quick Drive (doesn't start AC)
- [x] Right-click menu on list items (cars, tracks, showrooms, weather, replays): open folder, copy ID/name/path,
      enable/disable, reload (CM's own commands; built, not clicked here: no input automation on this Wayland session)
- [x] Light theme and accent colour choice (settings → appearance)
- [x] Remember window size, maximized state and (outside Wayland, which doesn't report it) position, in
      `Linux Window.txt` in the data folder (CM's settings storage loads after the window opens). Not tried here:
      it needs the window closed by hand
- [x] Larger text option: interface scale in settings → appearance. (Mixed-scale monitors not checked: one monitor here.)
- [x] Accessibility: names for screen readers. Symbol-only buttons (✕ ↑ ↓ + ★) take their tooltip as their name;
      settings and editor form inputs are named by their row label; search boxes by their placeholder; Quick Drive,
      skin and race grid inputs have their own names (`Skin, entry 2`). `ACTOOLS_A11Y_DUMP=1` lists visible inputs a
      screen reader would read without words: none on any page checked (content pages, Quick Drive, grid editor, CM's
      settings pages). The rating stars and favourite heart are buttons now (Tab, Enter/Space; read as
      "Favourite (on)", "Rated 3 of 5"), same look
- [ ] Accessibility, remaining: a check with Orca (AT-SPI) on a real desktop. **S**

---

## 12. Testing and quality

- [x] CM's existing unit tests run on Linux: `Linux/tests/run-tests.sh` (projects in `Linux/tests/*.Tests`, sources
      compiled in place). 70 of 81 pass; the 11 failures are known and not Linux bugs (the author's own files and
      test data missing from the repository, path tests expecting `\`, a month-first locale, a `rules.txt`/`Rules.txt`
      case mismatch in a test). WPF/WinForms-only tests, downloads and the notepad test are left out
- [x] **Found by the tests: encrypted values never saved on Linux.** CM's StringCipher uses 256-bit-block Rijndael,
      which .NET (Core) lacks, so remembered server passwords, archive passwords, the Mega login, CMOR auth, server
      preset FTP passwords and servers' private content links all failed quietly. Linux now uses BouncyCastle's
      Rijndael for the same format (`#if LINUX`; package `BouncyCastle.Cryptography`). Round-trip test passes; not
      compared with bytes from Windows CM (no Windows or Mono here)
- [x] CI workflow for the Linux build: `Linux/ci/github-linux.yml` (app and CLI build, unit tests reported only,
      smoke test under Xvfb, release build uploaded). Kept out of `.github/workflows` so it doesn't run on the
      upstream repository; copy it there to use it. Its steps were run here (Release builds, smoke test: all passed);
      the workflow itself hasn't run on GitHub
- [ ] CI for the Windows solution (needs a Windows runner; see F3). **M**
- [x] Smoke test, `Linux/tests/smoke.sh`: builds, makes a fake AC folder and prefix in a temporary directory, and
      checks detection, loading, scanning, installing, the content watcher, and (with a display) that the app draws
      the cars page. Needs no AC install; passes here
- [ ] Test on other desktops (GNOME/Wayland, X11) and other Proton builds (Valve's Proton,
      Proton Experimental). **S**
- [ ] Test with a fresh prefix and a non-default Steam library location. **S**

---

## Decisions to review

- **A dedicated server ran briefly while testing:** the test AC got a copy of your `server/acServer`, and a test
  preset ran for about 8 seconds on ports 9600/8081, with both lobbies off and a password, so it wasn't announced
  anywhere. Running a public server (lobby on) wasn't tried: it needs forwarded ports.
- **Championship opponents are a fixed list:** saving from the Linux editor clears CM's generated-grid settings
  (raceGridData), so CM shows the opponents as a custom grid afterwards. Editing a championship that used CM's
  grid generator therefore turns its grid into the list it last generated.
- **Sharing not tried for real:** uploading publishes the preset, so no share was made while testing. Share
  something small once and open the link to check.
- **Discord tested on your account:** one test run connected to your running Discord before test runs were kept
  away from it, so your status showed "Preparing to race – Quick Drive" for a few seconds. Test runs now never
  touch the real Discord.
- **CSP track patches optimizer looks in `config/tracks/loaded`:** CM only scans `extension/config/tracks` and
  `cars/kunos`, but current CSP keeps downloaded track configs and their inserted models in `tracks/loaded`, where
  CM's scan finds nothing. The Linux tool scans that folder too. Optimizing changes CSP's files (CSP's own data
  updates may bring the full ones back), as in CM.
- **Links that start AC:** `acmanager://race/quick` and `race/config` start the race without asking, as CM does on
  Windows (websites' "drive" buttons rely on that). Ask first if you'd rather have a question there.
- **Shared Quick Drive presets:** CM's Quick Drive preset format is saved as it is (for CM on Windows) and converted
  when applied; mode details (race laps, AI levels, which CM keeps per mode page) aren't carried over.
- **Setup values written as AC stores them:** the Linux setup editor saves the inverse of CM's own load conversion
  (camber in 0.1° units, click items as clicks). CM on Windows saves the shown number unchanged
  (`CarSetupValues.OnEntryChanged`), which looks like a CM bug for camber and click items; the shared code is left
  alone. Worth a look in AC: a damper set to 7 clicks here should show 7 clicks in the game's setup screen.
- **CI workflow location:** it's in `Linux/ci/`, not `.github/workflows/`, because `origin` is the upstream
  repository. Move it if you want it to run on your fork.
- **Encryption check against Windows:** the Linux StringCipher should produce the same bytes as Windows CM (same
  algorithm, BouncyCastle instead of RijndaelManaged), but that couldn't be compared here. A remembered server
  password or a server's private content link working is the practical check.
- **Downloads not tried:** links on the install page go to CM's own loaders, but no download was started while
  testing (downloading files needs your go-ahead). Try one small mod link from each site you use.
- **CSP modes:** as CM, Go rewrites the mode's `cfg/extension/state/lua/new_modes/<id>__settings.ini` from the
  settings kept in CM (only values that differ from defaults; the file is deleted when all are default). Unlike
  CM, a mode without a settings.ini leaves that file alone.
- **Track skins:** ticking a skin on a real track changes its skins/default folder (as CM does on Windows); only
  tried in the test AC folder. Hard links outside the track's skins folder can't be listed on Linux; they're
  counted, so such files are deleted rather than sent to the trash.
- **Screenshots** draw popups inside the window (Avalonia's overlay popups), only when ACTOOLS_SCREENSHOT is set.
- **Race results** are saved from now on (none from before: the Linux app didn't record them). CM's limit setting
  (Drive → race results limit) removes the oldest.
- **Appearance** settings are the Linux app's own (Values.data, "Linux.Appearance.*"); CM on Windows keeps its
  themes in a different form, so the two don't share them. Default stays dark with CM's orange.
- **Car and track editors** change the object at once and only write on Save (Cancel reloads from disk); they were
  tried in the test AC folder only, never saved on real content. Geotags are kept as typed: CM's own
  degrees-minutes display rounds the minutes (shared Windows code, left alone), so the editor shows decimals.
- **Settings search** builds every settings page the first time it runs, as opening each tab would (building alone
  changed no files). Showing the controls page with a test AC folder once rewrote controls.ini without its trailing
  `; key name` comments (same values); with the real AC folder nothing changed. Worth a look if comments matter.
- **Sound device:** the list assumes Wine names devices after PulseAudio/PipeWire sink descriptions (winepulse does);
  if AC ignores a pick, "System Default" still works. Not tried in a race.
- **Quick Drive presets** are kept in their own folder (Presets/Quick Drive (Linux)): CM's Windows presets follow
  its WPF view models' format, so the two aren't mixed. Reading Windows Quick Drive presets could come later.
- **CM's settings file changed once during a test** (21 Dec, first run after midnight, lap times page with the real
  data): the next runs and the same steps with test data changed nothing, so it was most likely CM's own timed
  state (such as the three-day data check), not a setting. Values.data is compressed, so the key couldn't be named.
- **Real conditions are a one-off lookup** (a button), not CM's live "Real conditions" mode that keeps updating
  while the page is open. Like CM, it sends the track's coordinates to the weather and time-zone services.
- **Move to trash** needs a file system with a trash: on a tmpfs (like the test folder in /tmp) nothing is deleted and
  the app says so. Not tried on the real AC folder.
- **Generic mods:** the page doesn't create AC/mods on its own (same as CM); a "Create mods folder" button does.
  Hard links are used by default (CM's setting). Not tried on the real AC folder; the conflict dialog wasn't
  click-tested. **Apps:** the "load in the game" checkbox writes AC's cfg/python.ini; enable/disable moves the app
  folder; neither was clicked on the real prefix.

Choices made while working unattended; change them if they don't suit you.

- **F9:** the stray `EvdevDirectInput.cs.tmp.*` turned out to be an earlier draft of an evdev joystick
  backend (459 lines). It was moved out of the source tree, not deleted, and is used as a starting point for F2.
- **F1:** the data pack is installed the way Windows CM does it: the whole `Data/` folder in CM's settings
  folder is replaced by each new pack (your own files belong in `Data (User)/`, which isn't touched).
- **Quick Drive modes:** CM's `CarCustomDataHelper` / `CarExtendedPhysicsHelper` (applied by Windows Quick Drive)
  aren't added yet: they only matter for cars given custom data or extended physics in CM, which the Linux app
  can't set yet. Add them together with car editing (§5).
- **F2:** CM's controller definitions describe each device's axes in the Windows driver's layout (a G29's
  brake on slot 5). Under Proton they take slots in order (brake on 3), so on Linux CM shows the axes a device
  has, with plain names; button and POV names still come from the definitions.
- **F2:** opening the controls settings makes CM save AC's control files, as on Windows. A test showed CM
  rewrites `ff_post_process.ini` on load (same content plus a trailing blank line, as Windows CM writes it);
  the file was put back from a backup after the test.
- **Controls test incident:** the first test of the controls page ran against your real cfg folder and CM
  saved `controls.ini` with every keyboard key cleared, the wheel renamed and a new file in `cfg/controllers/`.
  Your files were restored from the backup taken just before (identical again, checked with diff), and the
  three causes were fixed (see "Already implemented"). Settings pages are now tested against a sandbox copy of
  the prefix (`ACTOOLS_COMPAT_DATA`). Opening the controls page now only adds the trailing blank line Windows CM
  writes too.
- **Installation test:** tested with a renamed copy of the Nissan Micra Cup packed as zip, 7z and a folder,
  installed only into a sandbox AC folder (`ACTOOLS_AC_ROOT`), plus an update over it; every result matched the
  source. Your AC folder wasn't installed into. One sandbox app run saved the sandbox as CM's AC folder (CM saves
  the folder it starts with); it was put back to your Steam AC folder straight away and the override no longer
  saves (see "Already implemented"). Worth a look: Settings → Content Manager → AC folder should show your Steam
  folder.
- **Batch actions:** "Compress" (NTFS compression) is left out on Linux. Enable/disable was tested on three
  copies of the test car in the sandbox AC folder; packing was tested with the CLI on the Micra Cup (read only,
  zip written to the scratchpad; it re-scans as the same car). Remove, tags, names, ratings and favourites
  weren't run (they'd change real content or your CM ratings); they're CM's own code, unchanged.
- **Lap times:** CM now records best laps after each race on Linux, as Windows CM does: into its own storage
  and into AC's `personalbest.ini` (CM's "New AC storage" source has "add entries automatically" on by
  default). Nothing was written during testing (personalbest.ini checked identical). Watch, rename and delete
  on the replays page weren't pressed (they'd start AC or change your replays).
- **Online:** joining wasn't tried (it starts AC). Kunos servers check your Steam ticket inside AC itself, which
  works under Proton as with the original launcher. CM's own Steam-based features (F5) still need the Steamworks
  library. The online tab sits next to drive/content/settings rather than inside "drive" as on Windows.
- **Remembered selections:** earlier test runs on the test AC folder saved a car that isn't in your real list as
  the selected one, so the cars page now opens on the first car of the list (Lamborghini Gallardo SL Step3 after a
  power-sorted check) rather than the one you last picked. Test and screenshot runs no longer save the selection;
  pick your car once and it sticks again.
- **Content error fixes:** CM's fix list is compiled from the original `AcManager/Tools/AcErrors/SolutionsFactory.cs`
  (with its strings, `AppStrings.resx`); the fixes that need WPF dialogs or DirectX renderers are behind
  `#if !LINUX`, so Windows is unchanged. No fix was run on real content.
- **App version:** the Linux app had no version stamp (CM sent an empty version to its API). It now carries the
  version of the Windows build it was ported from, 0.8.2870.40271 (from `AcManager/Properties/AssemblyInfo.cs`),
  since CM checks it for data and presets. Change it in `AcManager.Avalonia.csproj` if you'd rather number the
  port separately.
- **Content updates:** no update was installed in the check (it would change real cars). The first one to try
  should be a mod you don't mind reinstalling; the install page shows what it will replace before you confirm.
- **Showroom:** the Showroom button wasn't clicked here, since it starts part of AC. `actools-cli proton-command
  acShowroom.exe` shows the exact command it runs (the same Proton setup as the game). It uses CM's defaults
  (FOV 30, your current video filter, the watermark left alone).
- **CSP data installs untested:** the data tab's Install buttons run CM's own PatchDataEntry.InstallAsync, which
  downloads from CM's server into AC's extension/config; no download was made while testing. Try one entry.
- **Weather previews keep the screenshot:** CM's weather "Update preview" deletes the screenshot it used (and the
  file picked with "…"), through ImageUtils.ApplyPreview. The Linux version keeps it, as CM's track previews do.
- **Car analyzer, tyres:** the repairs that offer "Replace tyres" (obsolete tyres) say it isn't available on Linux:
  CM's tyres dialog takes tyres from other cars with the neural tyres generator, which needs the FANN plugin, a
  Windows-only native library. Fixing tyres by hand, or in CM on Windows, is suggested instead. Revisit with the
  tyres tools (§10).
- **Protected models:** some paid cars (the sandbox's RSS Formula 3 V6) have kn5 files the shared reader can't read
  past the textures ("Unexpected end"). CM on Windows fails the same way (its analyzer says "It might be due to
  encryption"), so ambient shadows, model checks and re-saving skip them with an error, as in CM.
- **Paint shop:** ported in full (see §9), with these choices: (1) no 3D preview: each changed texture is shown
  flat at up to 1024 px (saving renders at full size), and the car is seen in Custom Showroom after saving; (2)
  flags and decals are placed by their centre, which is how `lister_storm`'s rules line up; (3) fonts are found with
  fontconfig (`fc-match`), so "Arial" becomes its metric twin (Liberation Sans) unless Arial is installed; (4) DXT
  compression is Magick's, not DirectX's, so files differ slightly from CM's on Windows. Things that behave as on
  Windows but may surprise: rules that name a missing file (the Lister's `./plaque.png`) draw without it, guessed
  rules can pick a texture the body doesn't use (the Abarth's `metal_detail.dds`), car paint shows only where the
  skin's diffuse is transparent (the Viper's skins are painted in `body.png`, so its colour doesn't show), and a
  plate style named in rules but not in the plate styles folder ("USA") falls back to the first style (Canada).
- **Livery icons:** CM's livery pieces are WPF XAML; there's no runtime XAML reader for Avalonia offline, so the
  editor reads the subset CM's pieces use (Grid, Rectangle, Ellipse, Path, Image, TextBlock, outlined text, drop
  shadow, the bindings). A piece from elsewhere using other XAML would draw incompletely. "Segoe Condensed" (CM's
  own font) becomes Fira Sans / DejaVu Sans Condensed.
- **Custom Showroom and previews (Proton):** as you asked, CM's Windows tools run under Proton. I build them from
  this repository rather than downloading CM, and against the .NET 4.8 already in AC's prefix (so building needs that
  prefix). They're 32-bit, as CM ships them. Not checked on your real cars: previews were shot only in a sandbox copy,
  since "Previews" overwrites each skin's preview.jpg (it asks first). Custom Showroom only reads the car.
- **Track maps:** CM draws maps in its WPF window; that window isn't available, so I added a small Windows tool
  (`Linux/windows-tools/TrackMapTool`) that calls CM's same renderers and saves the files. The editor shows previews
  instead of CM's live view. Outline rotation is in degrees in the editor (CM shows degrees too).
- **Packaging:** `install.sh` wasn't run here, since it adds a menu entry and makes CM the `acmanager://`
  handler on your desktop. Run `Linux/packaging/build.sh` and then `Linux/packaging/install.sh` when you want
  it. It doesn't make CM the default app for archives; CM is only listed under "Open with". The PKGBUILD's
  licence field says "custom" (CM's licence terms need checking before publishing to the AUR).
- **7-Zip:** on Linux CM uses the system's 7-Zip whenever it's installed (it is here), for every non-zip
  archive, the way Windows CM does with its 7-Zip plugin enabled. Without it, SharpCompress is used, which
  can't read solid 7z archives (an old .NET Framework build from `Libs/`; updating it to the NuGet package is an
  option).
- **Controls:** keyboard keys can be assigned only while CM's window has focus (Linux has no global key state for
  apps); that's also where CM shows pressed keys.
- **F6 / CSP:** CSP support is now started at launch (PatchUpdater), so CM downloads missing CSP data before a
  race again, as on Windows; the `#if LINUX` null check in GameWrapper stays as a guard.
- **CSP auto-update:** CM's default is "auto-update to recommended", but a version CM didn't install itself counts
  as manually picked and is never replaced ("Manually picked version prevents auto-update"), which is what the
  page shows for your v0.3.1 preview. Nothing changes unless you press Install (with a confirmation) or "unlock".
  Checked: your `extension/` folder, `dwrite.dll` and cfg files were identical before and after opening both
  CSP tabs (settings opened against a sandbox copy of the prefix). Editing values wasn't exercised: it is CM's
  own config code writing `Documents/Assetto Corsa/cfg/extension/*.ini`.
- **F1:** "Download showroom previews" stays on (CM's default). CM then saves `preview.jpg` into showroom
  folders that lack one when the showrooms page shows them. Switch it off in settings if you don't want that.
  A downloaded preview appears after the page is reopened (the image doesn't refresh itself yet).

---
- **User championships:** championships set to real conditions start with each round's own time, weather and
  temperature on Linux for now (CM fetches live weather for them on Windows); the page says so. Reset asks first,
  as in CM.
- **RHM:** Real Head Motion integration is left out on Linux: CM starts RHM's Windows program and shows/hides its
  window through Windows window handles. It could run under the same Proton prefix later.
- **Quick switches:** the preset lists among CM's switches (UI, audio, video, controls, CSP presets) aren't in the
  Linux switches yet; the presets are on their settings pages.

## 13. Suggested order

1. **F9, F4, F3**: clean up, update Magick.NET, check the Windows build.
2. **F1**: data pack, so countries, names and lists are complete.
3. **F6 + Quick Drive Weekend, Drift, Drag, Time Attack**: fill out Drive.
4. **F2 + Controls settings**: wheels and gamepads.
5. ~~**Content installation** and batch actions~~ (done).
6. ~~**CSP detection, install and settings**~~ (done).
7. ~~**Replays, screenshots, lap times**~~ (done); player stats wait for the shared-memory bridge.
8. ~~**F7 + F8**: packaging and `acmanager://` links~~ (done; the other link types come with their features).
9. ~~**Online server browser**~~ (done: list, details, join, join links).
10. ~~**Showroom and previews via Proton**~~ (done: AC's showroom, Custom Showroom, car previews, track maps and outlines).
11. Remaining tools, server presets, workshop.
