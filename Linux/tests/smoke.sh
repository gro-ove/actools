#!/bin/bash
# Smoke test for the Linux port, without a real Assetto Corsa install: builds the projects, makes a tiny fake AC
# folder and Proton prefix in a temporary directory, and checks that CM's code loads content, installs from a
# folder and notices file changes. With a display, it also starts the app in screenshot mode on the fake folder.
# Nothing outside the temporary directory is touched (the app's own settings folder aside: screenshot runs don't save
# selections, and the AC folder override isn't saved).
set -uo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
linux="$(dirname "$here")"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
failures=0
check() { # name, command...
  local name="$1"; shift
  if "$@" >"$tmp/out.txt" 2>&1; then echo "ok    $name"; else echo "FAIL  $name"; sed 's/^/      /' "$tmp/out.txt" | tail -15; failures=$((failures + 1)); fi
}

echo "Building…"
dotnet build "$linux/AcTools.Cli" -nologo -v q -clp:NoSummary >/dev/null || { echo "FAIL  build AcTools.Cli"; exit 1; }
dotnet build "$linux/AcManager.Avalonia" -nologo -v q -clp:NoSummary >/dev/null || { echo "FAIL  build AcManager.Avalonia"; exit 1; }
cli=(dotnet "$linux/AcTools.Cli/bin/Debug/net10.0/actools-cli.dll")

# A fake AC folder: one car, one track, one showroom; and a prefix with AC's documents folder.
ac="$tmp/Fake AC"; compat="$tmp/compat"
mkdir -p "$ac/content/cars/smoke_car/ui" "$ac/content/tracks/smoke_track/ui" "$ac/content/showroom/smoke_room/ui" "$ac/content/weather" "$ac/system/cfg" "$ac/apps"
touch "$ac/acs.exe" "$ac/AssettoCorsa.exe"
echo '{"name":"Smoke Car","brand":"Test","class":"street","year":2020,"specs":{"bhp":"100bhp","weight":"900kg"}}' >"$ac/content/cars/smoke_car/ui/ui_car.json"
echo '{"name":"Smoke Track","country":"Nowhere","length":"1000m"}' >"$ac/content/tracks/smoke_track/ui/ui_track.json"
echo '{"name":"Smoke Room"}' >"$ac/content/showroom/smoke_room/ui/ui_showroom.json"
docs="$compat/pfx/drive_c/users/steamuser/Documents/Assetto Corsa/cfg"; mkdir -p "$docs"
printf '[RACE]\r\nMODEL=smoke_car\r\nTRACK=smoke_track\r\n' >"$docs/race.ini"
export ACTOOLS_AC_ROOT="$ac" ACTOOLS_COMPAT_DATA="$compat"

check "info finds the fake AC folder" bash -c '"$@" info | grep -q "AC root check: ok"' _ "${cli[@]}"
check "CM loads the car and track" bash -c 'out=$("$@" load) && grep -q "Cars: 1 loaded" <<<"$out" && grep -q "Tracks: 1 loaded" <<<"$out"' _ "${cli[@]}"
mkdir -p "$tmp/src/content/cars"; cp -r "$ac/content/cars/smoke_car" "$tmp/src/content/cars/smoke_car_2"
check "installer finds a car in a folder" bash -c '"$@" scan "$0" | grep -q "smoke_car_2"' "$tmp/src" "${cli[@]}"
check "installing it adds the car" bash -c 'src=$0 target=$1; shift; "$@" install "$src" >/dev/null && test -f "$target/content/cars/smoke_car_2/ui/ui_car.json"' "$tmp/src" "$ac" "${cli[@]}"
check "CM notices a car added while running" bash -c 'ac=$0; (sleep 3; cp -r "$ac/content/cars/smoke_car" "$ac/content/cars/Smoke_Car_3") & "$@" watch Smoke_Car_3 12 | grep -q "Appeared: “Smoke Car"; r=$?; rm -rf "$ac/content/cars/Smoke_Car_3"; exit $r' "$ac" "${cli[@]}"
check "CM notices a changed ui_car.json" bash -c 'ACTOOLS_WATCH_SYNTHETIC=1 "$@" watch smoke_car 5 | grep -q "DisplayName: “Synthetic"' _ "${cli[@]}"

if [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]; then
  shot="$tmp/cars.png"
  ACTOOLS_SCREENSHOT="$shot" ACTOOLS_SCREENSHOT_PAGE=cars timeout 60 dotnet "$linux/AcManager.Avalonia/bin/Debug/net10.0/content-manager.dll" >"$tmp/app.txt" 2>&1 &
  app=$!
  for i in $(seq 1 50); do [ -s "$shot" ] && break; sleep 1; done
  kill $app 2>/dev/null; wait $app 2>/dev/null
  check "app starts and draws the cars page" test -s "$shot"
else
  echo "skip  app start (no display)"
fi

echo
[ $failures -eq 0 ] && echo "All checks passed." || echo "$failures check(s) failed."
exit $failures
