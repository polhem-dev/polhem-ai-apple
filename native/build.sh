#!/usr/bin/env bash
# Builds the native bridge, native/AppleIntelligenceBridge.swift with native/StreamedText.swift, into the dynamic
# library that Polhem.AI.Apple loads on macOS.
#
# Usage: native/build.sh <output directory>
#
# The build of src/Polhem.AI.Apple runs this on macOS whenever a Swift source is newer than the library, so it does
# not need to be run by hand. It needs Xcode 27 or later: the bridge classifies errors with `LanguageModelError`, which
# the macOS 27 SDK introduced, and still runs on macOS 26 through availability checks.
#
# The library targets an older macOS than FoundationModels needs, with the framework weakly linked, so it loads on any
# macOS that .NET supports and reports the model as unavailable where the framework is missing. Only arm64 is built:
# Apple Intelligence does not run on Intel Macs, and the .NET side does not load the library there.
set -euo pipefail

if [[ $# -ne 1 ]]; then
  echo "Usage: $0 <output directory>" >&2
  exit 2
fi

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="$1"
mkdir -p "$out"

xcrun swiftc \
  -emit-library \
  -module-name PolhemAppleIntelligence \
  -swift-version 5 \
  -O \
  -target arm64-apple-macos14.0 \
  -Xlinker -weak_framework -Xlinker FoundationModels \
  -Xlinker -install_name -Xlinker @rpath/libPolhemAppleIntelligence.dylib \
  -o "$out/libPolhemAppleIntelligence.dylib" \
  "$here/AppleIntelligenceBridge.swift" \
  "$here/StreamedText.swift"
