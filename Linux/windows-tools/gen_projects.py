#!/usr/bin/env python3
"""
Makes SDK-style project files for CM's Windows-only tools (Custom Showroom and what it needs), so they can be built on
Linux with the .NET SDK and run under Proton. The original .csproj files (old style, for Visual Studio) stay as they
are: these projects only point at the same sources, libraries and resources.

  gen_projects.py <output dir> <packages dir> <.NET Framework reference dir> <resources dir>

Each original project gets <output dir>/<name>/<name>.csproj, targeting .NET Framework 4.8 32-bit with the original
settings (root namespace, defines, unsafe code). .resx files are compiled to .resources beforehand (by ResxToResources)
into <resources dir> and embedded under the names the original build gives them.
"""
import os
import re
import sys
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape

NS = {"m": "http://schemas.microsoft.com/developer/msbuild/2003"}
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
# Folders under the repository, each with a <folder name>.csproj; the last one is the port's own map tool.
PROJECTS = ["StringBasedFilter", "AcTools", "AcTools.ExtraKn5Utils", "AcTools.Render", "CustomShowroom", "CustomPreviewUpdater",
            "Linux/windows-tools/TrackMapTool"]
# 32-bit, as CM ships: AcTools.AcdEncryption (a prebuilt library) only runs in 32-bit processes.
PLATFORM = "x86"


def text(el, path):
    found = el.find(path, NS)
    return found.text.strip() if found is not None and found.text else None


def settings(tree):
    """Release settings for PLATFORM (x86 groups are named “x86” or “AnyCPU”), falling back to any group."""
    defines, unsafe = None, False
    for group in tree.getroot().findall("m:PropertyGroup", NS):
        cond = group.get("Condition", "")
        if "Release" in cond and (PLATFORM in cond or (PLATFORM == "x86" and "AnyCPU" in cond)):
            defines = text(group, "m:DefineConstants") or defines
            unsafe = (text(group, "m:AllowUnsafeBlocks") or "").lower() == "true" or unsafe
    for group in tree.getroot().findall("m:PropertyGroup", NS):
        unsafe = unsafe or (text(group, "m:AllowUnsafeBlocks") or "").lower() == "true"
    return defines or "TRACE", unsafe


def find_case_insensitive(path):
    """Windows ignores case in paths and some project entries rely on it; finds the file as it's actually spelled."""
    if os.path.exists(path):
        return path
    parts = path.split("/")
    current = "/" if path.startswith("/") else ""
    for part in parts:
        if not part:
            continue
        candidate = os.path.join(current, part)
        if not os.path.exists(candidate) and os.path.isdir(current or "."):
            match = next((x for x in os.listdir(current or ".") if x.lower() == part.lower()), None)
            if match:
                candidate = os.path.join(current, match)
        current = candidate
    return current


def resolve(project_dir, include, packages):
    include = include.replace("$(ActualPlatform)", PLATFORM).replace("$(Platform)", PLATFORM).replace("\\", "/")
    if include.lower().startswith("../packages/"):
        return find_case_insensitive(os.path.join(packages, include[len("../packages/"):]))
    return find_case_insensitive(os.path.normpath(os.path.join(project_dir, include)))


def main():
    out, packages, refs, resources = (os.path.abspath(x) for x in sys.argv[1:5])
    for entry in PROJECTS:
        name = os.path.basename(entry)
        project_dir = os.path.join(ROOT, entry)
        tree = ET.parse(os.path.join(project_dir, name + ".csproj"))
        root = tree.getroot()
        root_ns = text(root, ".//m:RootNamespace") or name
        assembly = text(root, ".//m:AssemblyName") or name
        output_type = text(root, ".//m:OutputType") or "Library"
        defines, unsafe = settings(tree)

        items = []
        for c in root.findall(".//m:Compile", NS):
            inc = c.get("Include")
            items.append(f'    <Compile Include="{escape(resolve(project_dir, inc, packages))}" Link="{escape(inc)}" />')
        for r in root.findall(".//m:EmbeddedResource", NS):
            inc = r.get("Include").replace("\\", "/")
            base = os.path.splitext(inc)[0].replace("/", ".")
            logical = f"{root_ns}.{base}.resources"
            if inc.endswith(".resx"):
                src = os.path.join(resources, name, base + ".resources")
            else:
                src = resolve(project_dir, inc, packages)
                if not inc.endswith(".resources"):
                    logical = f"{root_ns}.{inc.replace('/', '.')}"
            items.append(f'    <EmbeddedResource Include="{escape(src)}" LogicalName="{escape(logical)}" />')
        for kind in ("Content", "None"):
            for n in root.findall(f".//m:{kind}", NS):
                copy = text(n, "m:CopyToOutputDirectory")
                if copy and copy != "Never":
                    inc = n.get("Include")
                    items.append(f'    <None Include="{escape(resolve(project_dir, inc, packages))}" Link="{escape(inc)}" '
                                 f'CopyToOutputDirectory="PreserveNewest" />')
        for ref in root.findall(".//m:Reference", NS):
            inc = ref.get("Include")
            hint = text(ref, "m:HintPath")
            short = inc.split(",")[0].replace("$(ActualPlatform)", PLATFORM)
            if hint:
                path = resolve(project_dir, hint, packages)
                short = os.path.splitext(os.path.basename(path))[0]  # some entries are misnamed (Kn5Tools listed as AcdEncryption)
                items.append(f'    <Reference Include="{escape(short)}"><HintPath>{escape(path)}</HintPath></Reference>')
                # Native companions (SlimDX, Magick.NET, NVTT): everything next to a library in Libraries/ goes along.
                folder = os.path.dirname(path)
                if "/Libraries/" in folder:
                    for f in sorted(os.listdir(folder)):
                        full = os.path.join(folder, f)
                        if os.path.isfile(full) and f.lower().endswith((".dll", ".so")) and full != path:
                            items.append(f'    <None Include="{escape(full)}" Link="{escape(f)}" CopyToOutputDirectory="PreserveNewest" />')
            else:
                items.append(f'    <Reference Include="{escape(short)}" />')
        for p in root.findall(".//m:ProjectReference", NS):
            other = os.path.splitext(os.path.basename(p.get("Include").replace("\\", "/")))[0]
            items.append(f'    <ProjectReference Include="../{other}/{other}.csproj" />')

        content = f"""<Project Sdk="Microsoft.NET.Sdk">
  <!-- Generated by Linux/windows-tools/gen_projects.py from {name}/{name}.csproj: don't edit, regenerate. -->
  <PropertyGroup>
    <TargetFramework>net48</TargetFramework>
    <PlatformTarget>{PLATFORM}</PlatformTarget>
    <OutputType>{output_type}</OutputType>
    <AssemblyName>{assembly}</AssemblyName>
    <RootNamespace>{root_ns}</RootNamespace>
    <DefineConstants>{escape(defines)}</DefineConstants>
    <AllowUnsafeBlocks>{str(unsafe).lower()}</AllowUnsafeBlocks>
    <LangVersion>7.3</LangVersion>
    <EnableDefaultItems>false</EnableDefaultItems>
    <GenerateAssemblyInfo>false</GenerateAssemblyInfo>
    <Nullable>disable</Nullable>
    <ImplicitUsings>disable</ImplicitUsings>
    <AutomaticallyUseReferenceAssemblyPackages>false</AutomaticallyUseReferenceAssemblyPackages>
    <FrameworkPathOverride>{escape(refs)}</FrameworkPathOverride>
    <AssemblySearchPaths>{escape(refs)};{escape(refs)}/WPF;$(AssemblySearchPaths)</AssemblySearchPaths>
    <DisableImplicitNuGetFallbackFolder>true</DisableImplicitNuGetFallbackFolder>
    <NoWarn>$(NoWarn);CS0618;CS0612;CS1591;CS0162;CS0168;CS0219;CS0414;CS0649;CS0169;CS0067;MSB3270;MSB3277;NU1702</NoWarn>
    <ApplicationManifest>{escape(os.path.join(project_dir, "App.manifest")) if os.path.exists(os.path.join(project_dir, "App.manifest")) else ""}</ApplicationManifest>
    <AppendTargetFrameworkToOutputPath>false</AppendTargetFrameworkToOutputPath>
  </PropertyGroup>
  <ItemGroup>
{chr(10).join(items)}
  </ItemGroup>
</Project>
"""
        os.makedirs(os.path.join(out, name), exist_ok=True)
        with open(os.path.join(out, name, name + ".csproj"), "w") as f:
            f.write(content)
        print(f"{name}: {len(items)} items")


if __name__ == "__main__":
    main()
