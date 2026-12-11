#!/usr/bin/env bash
# Builds the native bridge, native/AppleIntelligenceBridge.swift with native/StreamedText.swift, into what
# Polhem.AI.Apple loads:
#
#   <output>/libPolhemAppleIntelligence.dylib                          macOS
#   <output>/ios/libPolhemAppleIntelligence.framework                  iPhone and iPad
#   <output>/iossimulator/libPolhemAppleIntelligence.framework         the iOS simulator
#
# Usage: native/build.sh <output directory>
#
# The build of src/Polhem.AI.Apple runs this on macOS whenever a Swift source is newer than the library, so it does
# not need to be run by hand. It needs Xcode 27 or later: the bridge classifies errors with `LanguageModelError`, which
# the macOS 27 and iOS 27 SDKs introduced, and still runs on macOS 26 and iOS 26 through availability checks.
#
# Each build targets an older system than FoundationModels needs, with the framework weakly linked, so it loads on any
# system that .NET supports and reports the model as unavailable where the framework is missing. On macOS only arm64
# is built: Apple Intelligence does not run on Intel Macs, and the .NET side does not load the library there. iOS takes
# the bridge as a framework, because an app may embed a dynamic library only that way. The simulator framework also
# has an x86_64 slice, so that an app built for the simulator on an Intel Mac still links; the .NET side does not
# load it there.
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <output directory>" >&2
  exit 2
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="$1"
mkdir -p "$out"

name=libPolhemAppleIntelligence
sources=("$here/AppleIntelligenceBridge.swift" "$here/StreamedText.swift")
# The lowest iOS that .NET for iOS supports; the bridge checks for iOS 26 itself.
ios_minimum=15.0

# compile <sdk> <target> <install name> <output file>
compile() {
  xcrun --sdk "$1" swiftc \
    -emit-library \
    -module-name PolhemAppleIntelligence \
    -swift-version 5 \
    -O \
    -target "$2" \
    -Xlinker -weak_framework -Xlinker FoundationModels \
    -Xlinker -install_name -Xlinker "$3" \
    -o "$4" \
    "${sources[@]}"
}

# framework <directory> <platform name> <slices...>
framework() {
  local dir="$1/$name.framework"
  local platform="$2"
  shift 2
  rm -rf "$dir"
  mkdir -p "$dir"
  if [[ $# -eq 1 ]]; then
    cp "$1" "$dir/$name"
  else
    xcrun lipo -create "$@" -output "$dir/$name"
  fi
  cat > "$dir/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleDevelopmentRegion</key>
  <string>en</string>
  <key>CFBundleExecutable</key>
  <string>$name</string>
  <key>CFBundleIdentifier</key>
  <string>dev.polhem.ai.apple</string>
  <key>CFBundleInfoDictionaryVersion</key>
  <string>6.0</string>
  <key>CFBundleName</key>
  <string>$name</string>
  <key>CFBundlePackageType</key>
  <string>FMWK</string>
  <key>CFBundleShortVersionString</key>
  <string>1.0</string>
  <key>CFBundleVersion</key>
  <string>1</string>
  <key>CFBundleSupportedPlatforms</key>
  <array>
    <string>$platform</string>
  </array>
  <key>MinimumOSVersion</key>
  <string>$ios_minimum</string>
</dict>
</plist>
PLIST
}

compile macosx arm64-apple-macos14.0 "@rpath/$name.dylib" "$out/$name.dylib"

scratch="$(mktemp -d)"
trap 'rm -rf "$scratch"' EXIT
framework_name="@rpath/$name.framework/$name"

compile iphoneos "arm64-apple-ios$ios_minimum" "$framework_name" "$scratch/ios-arm64"
framework "$out/ios" iPhoneOS "$scratch/ios-arm64"

compile iphonesimulator "arm64-apple-ios$ios_minimum-simulator" "$framework_name" "$scratch/sim-arm64"
compile iphonesimulator "x86_64-apple-ios$ios_minimum-simulator" "$framework_name" "$scratch/sim-x86_64"
framework "$out/iossimulator" iPhoneSimulator "$scratch/sim-arm64" "$scratch/sim-x86_64"
