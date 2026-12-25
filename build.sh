#!/bin/bash
# Builds the mod, and a zip for a release.
#
#   KSP="/path/to/Kerbal Space Program" ./build.sh
#
# Needs Mono's C# compiler (mcs), and a KSP 1.12 with FreeIva and Harmony installed to build against.
# The finished mod ends up in build/GameData/FreeBuildIVA, and the zip next to it if "zip" is installed.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

: "${KSP:?Say where KSP is, for example: KSP=\"\$HOME/.local/share/Steam/steamapps/common/Kerbal Space Program\" ./build.sh}"
command -v mcs >/dev/null || { echo "No C# compiler found. Install Mono first (the package is usually called mono-mcs or mono-devel)." >&2; exit 1; }
managed="$KSP/KSP_x64_Data/Managed"
[ -d "$managed" ] || managed="$KSP/KSP_Data/Managed" # Linux version
for needed in "$managed/Assembly-CSharp.dll" "$KSP/GameData/FreeIva/Plugins/FreeIva.dll" "$KSP/GameData/000_Harmony/0Harmony.dll"; do
	[ -f "$needed" ] || { echo "Not found: $needed" >&2; exit 1; }
done

refs=("-r:$KSP/GameData/FreeIva/Plugins/FreeIva.dll" "-r:$KSP/GameData/000_Harmony/0Harmony.dll")
for dll in mscorlib System System.Core Assembly-CSharp Assembly-CSharp-firstpass UnityEngine UnityEngine.CoreModule UnityEngine.AnimationModule UnityEngine.AudioModule \
	UnityEngine.PhysicsModule UnityEngine.UI UnityEngine.UIModule UnityEngine.IMGUIModule UnityEngine.InputLegacyModule UnityEngine.TextRenderingModule; do
	refs+=("-r:$managed/$dll.dll")
done

version="$(sed -n 's/.*const string Version = "\(.*\)";.*/\1/p' Source/OpenDoorways.cs)"
out=build/GameData/FreeBuildIVA
rm -rf build
mkdir -p "$out/Plugins"
mcs -target:library -optimize+ -warn:4 -nowarn:0649,0414 -nostdlib -noconfig "${refs[@]}" -out:"$out/Plugins/FreeBuildIVA.dll" Source/*.cs Source/Builder/*.cs
cp GameData/FreeBuildIVA/*.cfg README.md LICENSE "$out/"
cp -r GameData/FreeBuildIVA/Models "$out/"
echo "Built FreeBuildIVA $version in $out"
if command -v zip >/dev/null; then (cd build && zip -qr "FreeBuildIVA-$version.zip" GameData) && echo "and build/FreeBuildIVA-$version.zip"; fi
