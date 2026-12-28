#!/bin/zsh
# Builds Build/iOS/MajdataPlayAlpha-unsigned.ipa and the Xcode project Build/iOS/Xcode.
#
# Like MacOS/build.sh it works in a copy of the project, Build/iOS/UnityProject.
# UNITY=<path to Unity.app/Contents/MacOS/Unity> selects the editor, BUNDLE_ID the bundle identifier.
# The IPA has no signature; sign it before installing, for example with Xcode or AltStore.
set -euo pipefail
root="${0:A:h:h}"
out="$root/Build/iOS"
work="$out/UnityProject"
xcode="$out/Xcode"
ipa="$out/MajdataPlayAlpha-unsigned.ipa"
log="$out/unity.log"
bundle_id="${BUNDLE_ID:-net.majdata.majdataplayalpha}"

mkdir -p "$out"
# The first import is long; start from the one of the macOS build if there is one.
if [[ ! -d "$work" && -d "$root/Build/MacOS/UnityProject" ]]; then
    cp -c -R "$root/Build/MacOS/UnityProject" "$work"
fi
source "$root/MacOS/prepare.sh"

# The native libraries of ThirdParty/SkiaForUnity for iOS.
frameworks="$libraries/iOS"
fetch_framework() { # <package> <version> <framework>
    [[ -d "$frameworks/$3" ]] && return
    mkdir -p "$frameworks"
    curl -fsSL "https://api.nuget.org/v3-flatcontainer/$1/$2/$1.$2.nupkg" -o "$out/$1.nupkg"
    unzip -q "$out/$1.nupkg" "runtimes/ios/native/$3/*" -d "$out/$1"
    ditto "$out/$1/runtimes/ios/native/$3" "$frameworks/$3"
    lipo -thin arm64 "$frameworks/$3/${3:r}" -output "$frameworks/$3/${3:r}"
    rm -r "$out/$1" "$out/$1.nupkg"
    cat > "$frameworks/$3.meta" <<META
fileFormatVersion: 2
guid: $(printf %s "$3" | md5)
folderAsset: yes
PluginImporter:
  externalObjects: {}
  serializedVersion: 2
  platformData:
  - first:
      Any: 
    second:
      enabled: 0
      settings: {}
  - first:
      iPhone: iOS
    second:
      enabled: 1
      settings:
        AddToEmbeddedBinaries: true
META
}
fetch_framework skiasharp.nativeassets.ios 3.119.4 libSkiaSharp.framework
fetch_framework harfbuzzsharp.nativeassets.ios 8.3.1.3 libHarfBuzzSharp.framework

nice -n 15 "$unity" -batchmode -quit -projectPath "$work" -buildTarget iOS \
    -executeMethod MajdataPlay.Editor.AlphaMobileRelease.BuildIOS \
    -alphaIOSOutput "$xcode" -alphaIOSIdentifier "$bundle_id" -logFile "$log" >/dev/null || {
    grep -E 'error CS|Shader error|Error building|Exception:|Build failed|An error occurred' "$log" | sort -u | head -40
    echo "Export failed, see $log"
    exit 1
}
if grep -q 'Shader error' "$log"; then
    grep 'Shader error' "$log" | sort -u
    exit 1
fi

export DEVELOPER_DIR="${DEVELOPER_DIR:-/Applications/Xcode.app/Contents/Developer}"
nice -n 15 bash "$root/Tools/Build/build_ios_ipa.sh" "$xcode" "$out" > "$out/build.log" 2>&1 || {
    grep -E 'error:|\*\* ' "$out/xcodebuild.log" | sort -u | head -40
    echo "Xcode build failed, see $out/xcodebuild.log"
    exit 1
}
mv "$out"/MajdataPlayAlpha-alpha.*-unsigned.ipa "$ipa"
add_licences "$out/licences/Payload/MajdataPlayAlpha.app/Licenses" iOS
(cd "$out/licences" && zip -qr "$ipa" Payload)
rm -r "$out/licences"
echo "Built $ipa"
echo "Xcode project: $xcode/Unity-iPhone.xcodeproj"
