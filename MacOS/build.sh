#!/bin/zsh
# Builds Build/MacOS/MajdataPlayAlpha.app (arm64, ad-hoc signed).
#
# The player is built from a working copy in Build/MacOS/UnityProject, so an editor other than the one
# in ProjectVersion.txt can be used without changing the tracked project.
# UNITY=<path to Unity.app/Contents/MacOS/Unity> selects the editor.
set -euo pipefail
root="${0:A:h:h}"
out="$root/Build/MacOS"
work="$out/UnityProject"
app="$out/MajdataPlayAlpha.app"
log="$out/unity.log"

source "$root/MacOS/prepare.sh"
fetch skiasharp.nativeassets.macos 3.119.4 runtimes/osx/native/libSkiaSharp.dylib
fetch harfbuzzsharp.nativeassets.macos 8.3.1.3 runtimes/osx/native/libHarfBuzzSharp.dylib

nice -n 15 "$unity" -batchmode -projectPath "$work" -buildTarget StandaloneOSX \
    -executeMethod MajdataPlay.Editor.CustomBuild.BuildRelease -macOSArchitecture ARM64 \
    -customBuildPath "$work/Build/MajdataPlayAlpha.app" -logFile "$log" >/dev/null || {
    grep -E 'error CS|Shader error|Error building|Exception:|Build failed|An error occurred' "$log" | sort -u | head -40
    echo "Build failed, see $log"
    exit 1
}

if grep -q 'Shader error' "$log"; then
    grep 'Shader error' "$log" | sort -u
    exit 1
fi

rsync -a --delete "$work/Build/MajdataPlayAlpha.app/" "$app/"
add_licences "$app/Contents/Resources/Licenses" macOS/arm64
find "$app/Contents/PlugIns" "$app/Contents/Frameworks" \( -name '*.dylib' -o -name '*.bundle' \) -print0 |
    xargs -0 codesign --force --sign - 2>/dev/null
codesign --force --sign - "$app" 2>/dev/null
codesign --verify --deep --strict "$app"
echo "Built $app"
