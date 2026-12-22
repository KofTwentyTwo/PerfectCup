#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Local macOS .app / .dmg assembly and Developer ID verification (mirrors Unda22/tools/mac-package.sh).
set -euo pipefail
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
MAC_DIR="$REPO_ROOT/macos"

fail() { printf '%s\n' "$1" >&2; exit 1; }

inspect() {
   local app=$1
   local expected_id=$2
   local info="$app/Contents/Info.plist"
   local binary="$app/Contents/MacOS/PerfectCup"
   plutil -lint "$info"
   [[ $(plutil -extract CFBundleIdentifier raw "$info") == "$expected_id" ]] || fail "Unexpected app ID"
   [[ $(plutil -extract CFBundleExecutable raw "$info") == PerfectCup ]] || fail "Unexpected executable"
   [[ -x "$binary" ]] || fail "Incomplete app bundle"
   [[ $(lipo -archs "$binary") == arm64 ]] || fail "Expected Apple silicon binary"
   otool -L "$binary" | awk 'NR > 1 && $1 !~ /^\/(System\/Library|usr\/lib)\// {print; bad=1} END {exit bad}'
   codesign --verify --deep --strict --verbose=2 "$app"
   local cs_details
   cs_details=$(codesign -dv --verbose=4 "$app" 2>&1)
   grep -Fxq "Identifier=$expected_id" <<< "$cs_details" || fail "Unexpected codesign Identifier"
   grep -q '^Info\.plist entries=' <<< "$cs_details" || fail "Info.plist is not bound to code signature"
}

case "${1:-}" in
   build)
      [[ $(uname -m) == arm64 ]] || fail "Build on Apple silicon"
      VERSION="${2:-0.4.0}"
      (cd "$MAC_DIR" && swift build -c release --product PerfectCupMac)
      bin="$(cd "$MAC_DIR" && swift build -c release --show-bin-path)"
      mkdir -p "$REPO_ROOT/out"
      out_dir="$(mktemp -d "$REPO_ROOT/out/mac.XXXXXX")"
      app="$out_dir/PerfectCup.app"
      mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
      cp "$bin/PerfectCupMac" "$app/Contents/MacOS/PerfectCup"
      cp "$REPO_ROOT/LICENSE" "$app/Contents/Resources/"
      cp "$MAC_DIR/Resources/Info.plist" "$app/Contents/"
      plutil -replace CFBundleShortVersionString -string "$VERSION" "$app/Contents/Info.plist"
      # Preview builds use a separate identifier unless RELEASE_BUNDLE_ID is set.
      bundle_id="${RELEASE_BUNDLE_ID:-com.kof22.PerfectCup.preview}"
      plutil -replace CFBundleIdentifier -string "$bundle_id" "$app/Contents/Info.plist"
      entitlements="$MAC_DIR/Resources/PerfectCup.entitlements"
      if [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]]; then
         codesign --force --deep --options runtime --timestamp \
            --entitlements "$entitlements" \
            --sign "$DEVELOPER_ID_APPLICATION" \
            "$app"
      else
         codesign --force --deep \
            --entitlements "$entitlements" \
            --sign - \
            "$app"
      fi
      inspect "$app" "$bundle_id"
      printf 'Built macOS bundle: %s\n' "$app"
      ;;
   dmg)
      [[ $# -ge 3 ]] || fail "Usage: mac-package.sh dmg /absolute/PerfectCup.app /absolute/out.dmg"
      app="$2"
      dmg="$3"
      [[ -d "$app" ]] || fail "App bundle not found: $app"
      stage="$(mktemp -d)"
      trap 'rm -rf "$stage"' EXIT
      cp -R "$app" "$stage/PerfectCup.app"
      ln -s /Applications "$stage/Applications"
      hdiutil create -volname "PerfectCup" -srcfolder "$stage" -ov -format UDZO "$dmg"
      if [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]]; then
         codesign --force --timestamp --sign "$DEVELOPER_ID_APPLICATION" "$dmg"
      fi
      if [[ -n "${NOTARYTOOL_PROFILE:-}" ]]; then
         xcrun notarytool submit "$dmg" --keychain-profile "$NOTARYTOOL_PROFILE" --wait
         xcrun stapler staple "$dmg"
      fi
      shasum -a 256 "$dmg"
      ;;
   verify)
      [[ $# == 3 && $2 == /* && -d $2 && -n $3 ]] || fail "Supply absolute app path and expected Team ID"
      inspect "$2" com.kof22.PerfectCup
      codesign --verify --deep --strict --verbose=2 "$2"
      details=$(codesign -dv --verbose=4 "$2" 2>&1)
      grep -Fxq "TeamIdentifier=$3" <<< "$details" || fail "Unexpected signing team"
      grep -q '^Authority=Developer ID Application:' <<< "$details" || fail "Missing Developer ID"
      grep -q 'flags=.*runtime' <<< "$details" || fail "Missing hardened runtime"
      xcrun stapler validate "$2"
      spctl --assess --type execute --verbose=4 "$2"
      shasum -a 256 "$2/Contents/MacOS/PerfectCup"
      ;;
   *)
      fail "Use: build [version] | dmg /abs/PerfectCup.app /abs/out.dmg | verify /abs/PerfectCup.app TEAM_ID"
      ;;
esac
