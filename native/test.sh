#!/usr/bin/env bash
# Tests the parts of the native bridge that run without the model: native/StreamedText.swift, compiled with
# native/tests/main.swift into a program that exits with 1 when a test fails.
#
# Usage: native/test.sh
#
# Like native/build.sh it needs Xcode on macOS. The .NET tests replace the bridge with a scripted one, so they do not
# reach this code.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
out="$(mktemp -d)"
trap 'rm -rf "$out"' EXIT

xcrun swiftc \
  -swift-version 5 \
  -o "$out/streamed-text-tests" \
  "$here/StreamedText.swift" \
  "$here/tests/main.swift"
"$out/streamed-text-tests"
