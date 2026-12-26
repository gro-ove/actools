#!/bin/bash
# Builds a self-contained release of Content Manager for Linux (no .NET install needed to run it).
# Output: Linux/dist/content-manager/ (run ./content-manager inside it), plus actools-cli next to it.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
linux="$(dirname "$here")"
out="$linux/dist/content-manager"
rid="${RID:-linux-x64}"

rm -rf "$out"
dotnet publish "$linux/AcManager.Avalonia" -c Release -r "$rid" --self-contained true -o "$out" -p:DebugType=none -nologo
dotnet publish "$linux/AcTools.Cli" -c Release -r "$rid" --self-contained true -o "$out" -p:DebugType=none -nologo
# Custom Showroom and CustomPreviewUpdater (Windows, run through Proton): built when a prefix with .NET Framework 4.8 is there to compile
# against; NO_SHOWROOM=1 skips it. The app finds it in windows-tools/ next to itself.
if [ "${NO_SHOWROOM:-}" != "1" ]; then
  if "$here/build-showroom.sh"; then
    mkdir -p "$out/windows-tools"
    cp -r "$linux/dist/windows-tools/CustomShowroom" "$linux/dist/windows-tools/CustomPreviewUpdater" \
      "$linux/dist/windows-tools/TrackMapTool" "$out/windows-tools/"
    find "$out/windows-tools" -name "*.pdb" -delete
  else
    echo "Custom Showroom left out (see above)." >&2
  fi
fi
cp "$here/content-manager.desktop" "$out/"
cp "$here/content-manager-mime.xml" "$out/"
cp "$linux/../AcManager/Assets/Icons/Source/Icon-512.png" "$out/content-manager.png"
echo "Built into $out"
