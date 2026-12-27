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

# Editor: the version of the project if it is installed, otherwise the newest Unity 6.
hub=/Applications/Unity/Hub/Editor
version="$(sed -n 's/^m_EditorVersion: //p' "$root/ProjectSettings/ProjectVersion.txt")"
unity="${UNITY:-$hub/$version/Unity.app/Contents/MacOS/Unity}"
[[ -x "$unity" ]] || unity="$(ls -d $hub/6000.*/Unity.app/Contents/MacOS/Unity | sort -V | tail -1)"
echo "Unity: $unity"

mkdir -p "$work/Packages"
rsync -a --delete --exclude '/Assets/Tests*' --exclude MajRenderPipeline/Library/ --exclude /Assets/Plugins/SkiaLibraries --exclude /Assets/Plugins/SkiaLibraries.meta \
    "$root/Assets" "$root/ProjectSettings" "$root/ThirdParty" "$work/"

# Packages: built-in modules that the editor does not have and the Linux toolchains are left out;
# packages from Git are pinned to the commits in packages-lock.json.
/usr/bin/python3 - "$unity" "$root" "$work" <<'PY'
import json, sys
from pathlib import Path
unity, root, work = map(Path, sys.argv[1:])
built_in = {p.name for p in (unity.parents[1] / "Resources/PackageManager/BuiltInPackages").iterdir()}
manifest = json.loads((root / "Packages/manifest.json").read_text())
lock = json.loads((root / "Packages/packages-lock.json").read_text())["dependencies"]
packages = {}
for name, source in manifest["dependencies"].items():
    if name.startswith("com.unity.modules.") and name not in built_in:
        continue
    if name.startswith(("com.unity.toolchain.", "com.unity.sdk.")):
        continue
    if lock.get(name, {}).get("source") == "git":
        source = source.split("#")[0] + "#" + lock[name]["hash"]
    packages[name] = source
manifest["dependencies"] = packages
target, text = work / "Packages/manifest.json", json.dumps(manifest, indent=2)
if not target.exists() or target.read_text() != text:
    target.write_text(text)
PY

# The shader library of the render pipeline is not in this repository.
shaders=Assets/Plugins/MajdataPlay/Rendering/RenderPipelines/MajRenderPipeline/Library
mkdir -p "$work/$shaders"
if [[ -d "$root/$shaders" ]]; then
    rsync -a --delete "$root/$shaders/" "$work/$shaders/"
else
    rsync -a "$root/MacOS/ShaderLibrary/" "$work/$shaders/"
fi

# Neither are the libraries of ThirdParty/SkiaForUnity; they are NuGet packages.
libraries="$work/Assets/Plugins/SkiaLibraries"
mkdir -p "$libraries"
fetch() { # <package> <version> <path in the package>
    local target="$libraries/${3:t}"
    [[ -f "$target" ]] && return
    local cached="$HOME/.nuget/packages/$1/$2/$3"
    if [[ -f "$cached" ]]; then
        cp "$cached" "$target"
    else
        curl -fsSL "https://api.nuget.org/v3-flatcontainer/$1/$2/$1.$2.nupkg" -o "$out/$1.nupkg"
        unzip -p "$out/$1.nupkg" "$3" > "$target"
        rm "$out/$1.nupkg"
    fi
}
fetch skiasharp.nativeassets.macos 3.119.4 runtimes/osx/native/libSkiaSharp.dylib
fetch harfbuzzsharp.nativeassets.macos 8.3.1.3 runtimes/osx/native/libHarfBuzzSharp.dylib
fetch svg.custom 0.5.22.1 lib/netstandard2.0/Svg.Custom.dll
fetch excss 4.2.3 lib/netstandard2.0/ExCSS.dll

# Unity 6000.5 turned the int instance ids into errors, has its own UnityHttpMessageHandler and rejects ref fields
# (RefDisposable is only used by tests).
if [[ "$(printf '%s\n' 6000.5 "${unity:h:h:h:h:t}" | sort -V | head -1)" == 6000.5 ]]; then
    (cd "$work/Assets" && sed -i '' -E \
        -e 's/GetAssetPath\(activeObject\.GetInstanceID\(\)\)/GetAssetPath(activeObject)/' \
        -e 's/GetInstanceID\(\)/GetEntityId().GetHashCode()/' \
        -e 's/\.colliderInstanceID/.colliderEntityId.GetHashCode()/' \
        Plugins/Live2D/Cubism/Editor/CubismUnityEditorUtility.cs \
        Plugins/Live2D/Cubism/Framework/MotionFade/Editor/CubismFadeMotionImporter.cs \
        Plugins/Live2D/Cubism/Framework/Pose/Editor/CubismPoseMotionImporter.cs \
        Scripts/Alpha/NoteSkinLibrary.cs Scripts/Global/DummyTouchPanelRenderer.cs \
        Scripts/IO/ScreenTouchMapper.cs Scripts/Misc/Base/MajComponent.cs
    sed -i '' 's/ UnityHttpMessageHandler/ MajdataPlay.Net.Handlers.UnityHttpMessageHandler/g' \
        Scripts/Scenes/Other/MultiHttpTest.cs)
    # Its Metal player crashes while it creates a multisampled back buffer. MajRenderPipeline always sets the
    # back buffer to one sample and does its own MSAA.
    sed -i '' 's/antiAliasing: 2/antiAliasing: 0/' "$work/ProjectSettings/QualitySettings.asset"
    rm "$work/Assets/Plugins/MajdataPlay/UnsafeKit/RefDisposable.cs" \
        "$work/Assets/Plugins/MajdataPlay/UnsafeKit/RefDisposable.cs.meta"
fi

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
find "$app/Contents/PlugIns" "$app/Contents/Frameworks" \( -name '*.dylib' -o -name '*.bundle' \) -print0 |
    xargs -0 codesign --force --sign - 2>/dev/null
codesign --force --sign - "$app" 2>/dev/null
codesign --verify --deep --strict "$app"
echo "Built $app"
