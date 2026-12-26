#!/bin/bash
# Installs a release built by build.sh for the current user only (nothing outside your home folder):
#   ~/.local/opt/content-manager/   the app
#   ~/.local/bin/content-manager    a link to start it
#   menu entry and icon, and Content Manager as the handler of acmanager:// links (from websites).
# Archives aren't made to open with Content Manager by default; it only offers itself in "Open with".
# Remove with: install.sh --uninstall
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
src="${1:-$(dirname "$here")/dist/content-manager}"
opt="$HOME/.local/opt/content-manager"
apps="$HOME/.local/share/applications"
icons="$HOME/.local/share/icons/hicolor/512x512/apps"
mime="$HOME/.local/share/mime"

if [ "${1:-}" = "--uninstall" ]; then
  rm -rf "$opt" "$HOME/.local/bin/content-manager" "$apps/content-manager.desktop" "$icons/content-manager.png" "$mime/packages/content-manager-mime.xml"
  update-mime-database "$mime" 2>/dev/null || true
  update-desktop-database "$apps" 2>/dev/null || true
  echo "Removed. Settings stay in ~/.local/share/AcTools Content Manager."
  exit 0
fi

[ -x "$src/content-manager" ] || { echo "No build in $src: run build.sh first." >&2; exit 1; }
mkdir -p "$opt" "$HOME/.local/bin" "$apps" "$icons"
rm -rf "$opt"; cp -r "$src" "$opt"
ln -sf "$opt/content-manager" "$HOME/.local/bin/content-manager"
ln -sf "$opt/actools-cli" "$HOME/.local/bin/actools-cli"
sed "s|^Exec=.*|Exec=$opt/content-manager %U|" "$src/content-manager.desktop" > "$apps/content-manager.desktop"
cp "$src/content-manager.png" "$icons/content-manager.png"
# CM presets (.cmpreset) and replays (.acreplay) open with Content Manager, as on Windows.
if [ -f "$src/content-manager-mime.xml" ]; then
  mkdir -p "$mime/packages"; cp "$src/content-manager-mime.xml" "$mime/packages/"
  update-mime-database "$mime" 2>/dev/null || true
fi
update-desktop-database "$apps" 2>/dev/null || true
xdg-mime default content-manager.desktop x-scheme-handler/acmanager 2>/dev/null || true
xdg-mime default content-manager.desktop application/x-cm-preset application/x-acreplay 2>/dev/null || true
echo "Installed into $opt (start it from the menu or with content-manager)."
