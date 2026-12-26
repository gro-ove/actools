#!/bin/bash
# Packs the release from build.sh into an AppImage: one file that runs on most Linux distributions without installing.
#   Output: Linux/dist/Content_Manager-<arch>.AppImage
#   Needs appimagetool (https://github.com/AppImage/appimagetool) on PATH, or APPIMAGETOOL=/path/to/it.
#   Without it, the AppDir is still made in Linux/dist/AppDir and can be packed later.
# Run build.sh first (or pass --build to do it here).
#
# Inside the AppImage:
#   Content_Manager.AppImage            starts Content Manager
#   Content_Manager.AppImage --cli …    runs actools-cli (the command-line tools) instead
# Settings and content live where they always do (~/.local/share/AcTools Content Manager, the Proton prefix),
# so the AppImage can be replaced by a newer one without losing anything.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
linux="$(dirname "$here")"
src="$linux/dist/content-manager"
appdir="$linux/dist/AppDir"
arch="${ARCH:-x86_64}"
out="$linux/dist/Content_Manager-$arch.AppImage"

if [ "${1:-}" = "--build" ]; then "$here/build.sh"; fi
[ -x "$src/content-manager" ] || { echo "No build in $src: run build.sh first (or appimage.sh --build)." >&2; exit 1; }

rm -rf "${appdir:?}"
mkdir -p "$appdir/usr/lib" "$appdir/usr/share/applications" "$appdir/usr/share/icons/hicolor/512x512/apps"
cp -r "$src" "$appdir/usr/lib/content-manager"

cat > "$appdir/AppRun" <<'EOF'
#!/bin/bash
# Starts Content Manager from inside the AppImage; "--cli" runs the command-line tools instead.
here="$(dirname "$(readlink -f "$0")")"
app="$here/usr/lib/content-manager"
if [ "${1:-}" = "--cli" ]; then
  shift
  exec "$app/actools-cli" "$@"
fi
exec "$app/content-manager" "$@"
EOF
chmod +x "$appdir/AppRun"

# The desktop entry and icon at the top level are what AppImage tools and desktop integrators read.
sed 's|^Exec=.*|Exec=content-manager %U|' "$src/content-manager.desktop" > "$appdir/content-manager.desktop"
cp "$appdir/content-manager.desktop" "$appdir/usr/share/applications/"
cp "$src/content-manager.png" "$appdir/content-manager.png"
cp "$src/content-manager.png" "$appdir/usr/share/icons/hicolor/512x512/apps/"
ln -sf content-manager.png "$appdir/.DirIcon"
# Readable (and, where executable, runnable) by everyone: AppImages are often run by other users than the packager.
chmod -R a+rX "$appdir"
find "$appdir" -type f -perm -u+x -exec chmod a+x {} +

tool="${APPIMAGETOOL:-$(command -v appimagetool || command -v appimagetool-x86_64.AppImage || true)}"
if [ -z "$tool" ]; then
  echo "AppDir ready in $appdir (it runs as is: $appdir/AppRun)."
  echo "To make the .AppImage, install appimagetool and run this again, or: ARCH=$arch appimagetool \"$appdir\" \"$out\""
  exit 0
fi
ARCH="$arch" "$tool" --no-appstream "$appdir" "$out"
echo "Built $out"
