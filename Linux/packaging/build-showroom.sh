#!/bin/bash
# Builds CM's Custom Showroom (the Windows DirectX viewer) and CustomPreviewUpdater (car previews with the same
# renderer) from this repository's sources, to run under Proton next to AC. Nothing is downloaded: the libraries come from Libraries/ and packages.zip, and the .NET
# Framework assemblies to compile against come from a prefix that has .NET Framework 4.8 installed (AC's, by default).
#   Output: Linux/dist/windows-tools/{CustomShowroom,CustomPreviewUpdater}/ (32-bit, as CM ships)
#   NETFX=<folder with mscorlib.dll…> picks another .NET Framework 4.x folder.
set -euo pipefail
here="$(cd "$(dirname "$0")" && pwd)"
linux="$(dirname "$here")"
repo="$(dirname "$linux")"
work="$linux/dist/windows-tools-build"

prefix="${STEAM_COMPAT_DATA_PATH:-$HOME/.local/share/Steam/steamapps/compatdata/244210}/pfx"
netfx="${NETFX:-$prefix/drive_c/windows/Microsoft.NET/Framework64/v4.0.30319}"
[ -f "$netfx/mscorlib.dll" ] && [ -f "$netfx/clr.dll" ] || {
  echo "No .NET Framework 4.x in $netfx." >&2
  echo "Install it into AC's prefix (protontricks 244210 dotnet48), or point NETFX at one." >&2
  exit 1
}

mkdir -p "$work"
if [ ! -d "$work/packages" ]; then
  unzip -q -o "$repo/packages.zip" -d "$work"
fi

echo "Compiling resources…"
dotnet run "$linux/windows-tools/ResxToResources.cs" -- \
  "$repo/AcTools/Properties/Resources.resx" "$work/resources/AcTools/Properties.Resources.resources" \
  "$repo/AcTools.Render/Resources.resx" "$work/resources/AcTools.Render/Resources.resources"

# Links to the framework's assemblies, adding the spelling the projects use where Windows' case-insensitivity hid
# a difference (System.XML.dll is referenced as System.Xml).
refs="$work/netfx"
rm -rf "${refs:?}"; mkdir -p "$refs/WPF"
for f in "$netfx"/*.dll; do ln -s "$f" "$refs/"; done
for f in "$netfx"/WPF/*.dll; do ln -s "$f" "$refs/WPF/"; done
[ -e "$refs/System.XML.dll" ] && [ ! -e "$refs/System.Xml.dll" ] && ln -s "$netfx/System.XML.dll" "$refs/System.Xml.dll"

python3 "$linux/windows-tools/gen_projects.py" "$work/projects" "$work/packages" "$refs" "$work/resources"

echo "Building…"
for tool in CustomShowroom CustomPreviewUpdater TrackMapTool; do
  dest="$linux/dist/windows-tools/$tool"
  rm -rf "${dest:?}"
  dotnet build "$work/projects/$tool/$tool.csproj" -c Release -o "$dest" -nologo -v q -p:WarningLevel=0 -clp:ErrorsOnly
  echo "Built $dest"
done
