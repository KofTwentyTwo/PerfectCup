#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Local & CI macOS .app, bundled CLI, .dmg assembly, and Developer ID verification.
set -euo pipefail
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
MAC_DIR="$REPO_ROOT/macos"
ICON_SOURCE="$REPO_ROOT/ios/Assets.xcassets/AppIcon.appiconset/AppIcon-1024.png"

fail() { printf '%s\n' "$1" >&2; exit 1; }

build_icns() {
   local dest_icns=$1
   [[ -f "$ICON_SOURCE" ]] || fail "App icon source not found: $ICON_SOURCE"
   local iconset_dir
   iconset_dir="$(mktemp -d)/AppIcon.iconset"
   mkdir -p "$iconset_dir"
   for sz in 16 32 128 256 512; do
      local sz2=$((sz * 2))
      sips -z "$sz" "$sz" "$ICON_SOURCE" --out "$iconset_dir/icon_${sz}x${sz}.png" >/dev/null
      sips -z "$sz2" "$sz2" "$ICON_SOURCE" --out "$iconset_dir/icon_${sz}x${sz}@2x.png" >/dev/null
   done
   iconutil -c icns "$iconset_dir" -o "$dest_icns"
   rm -rf "$(dirname "$iconset_dir")"
}

sign_cli_binary() {
   local cli_path=$1
   if [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]]; then
      codesign --force --options runtime --timestamp \
         --identifier com.kof22.PerfectCup.cli \
         --sign "$DEVELOPER_ID_APPLICATION" \
         "$cli_path"
   else
      codesign --force \
         --identifier com.kof22.PerfectCup.cli \
         --sign - \
         "$cli_path"
   fi
   codesign --verify --strict --verbose=2 "$cli_path"
}

inspect() {
   local app=$1
   local expected_id=$2
   local info="$app/Contents/Info.plist"
   local binary="$app/Contents/MacOS/PerfectCup"
   local cli_binary="$app/Contents/Helpers/perfectcup"
   plutil -lint "$info"
   [[ $(plutil -extract CFBundleIdentifier raw "$info") == "$expected_id" ]] || fail "Unexpected app ID"
   [[ $(plutil -extract CFBundleExecutable raw "$info") == PerfectCup ]] || fail "Unexpected executable"
   [[ -f "$app/Contents/Resources/AppIcon.icns" ]] || fail "Missing AppIcon.icns in bundle"
   [[ -x "$binary" ]] || fail "Incomplete app bundle: missing PerfectCup"
   [[ -x "$cli_binary" ]] || fail "Incomplete app bundle: missing perfectcup CLI"
   [[ $(lipo -archs "$binary") == arm64 ]] || fail "Expected Apple silicon app binary"
   [[ $(lipo -archs "$cli_binary") == arm64 ]] || fail "Expected Apple silicon CLI binary"
   otool -L "$binary" | awk 'NR > 1 && $1 !~ /^\/(System\/Library|usr\/lib)\// {print; bad=1} END {exit bad}'
   otool -L "$cli_binary" | awk 'NR > 1 && $1 !~ /^\/(System\/Library|usr\/lib)\// {print; bad=1} END {exit bad}'
   codesign --verify --deep --strict --verbose=2 "$app"
   local cs_details
   cs_details=$(codesign -dv --verbose=4 "$app" 2>&1)
   grep -Fxq "Identifier=$expected_id" <<< "$cs_details" || fail "Unexpected codesign Identifier"
   grep -q '^Info\.plist entries=' <<< "$cs_details" || fail "Info.plist is not bound to code signature"
   "$cli_binary" --version >/dev/null || fail "Bundled perfectcup CLI failed --version smoke test"
}

case "${1:-}" in
   build)
      [[ $(uname -m) == arm64 ]] || fail "Build on Apple silicon"
      VERSION="${2:-0.5.1}"
      if [[ "${REQUIRE_DEVELOPER_ID:-0}" == "1" && -z "${DEVELOPER_ID_APPLICATION:-}" ]]; then
         fail "REQUIRE_DEVELOPER_ID=1 is set, but DEVELOPER_ID_APPLICATION is empty."
      fi
      (cd "$MAC_DIR" && swift build -c release --product PerfectCupMac && swift build -c release --product perfectcup)
      bin="$(cd "$MAC_DIR" && swift build -c release --show-bin-path)"
      mkdir -p "$REPO_ROOT/out"
      out_dir="$(mktemp -d "$REPO_ROOT/out/mac.XXXXXX")"
      app="$out_dir/PerfectCup.app"
      mkdir -p "$app/Contents/MacOS" "$app/Contents/Helpers" "$app/Contents/Resources"
      cp "$bin/PerfectCupMac" "$app/Contents/MacOS/PerfectCup"
      chmod +x "$app/Contents/MacOS/PerfectCup"
      # Sign the CLI outside the .app bundle so it never binds PerfectCup.app's Info.plist
      # or com.apple.security.app-sandbox entitlement, then place it in Contents/Helpers/.
      cli_stage="$(mktemp -d)"
      cp "$bin/perfectcup" "$cli_stage/perfectcup"
      chmod +x "$cli_stage/perfectcup"
      sign_cli_binary "$cli_stage/perfectcup"
      "$cli_stage/perfectcup" --version >/dev/null || fail "Standalone perfectcup CLI failed --version smoke test"
      cp -p "$cli_stage/perfectcup" "$app/Contents/Helpers/perfectcup"
      rm -rf "$cli_stage"
      cp "$REPO_ROOT/LICENSE" "$app/Contents/Resources/"
      build_icns "$app/Contents/Resources/AppIcon.icns"
      cp "$MAC_DIR/Resources/Info.plist" "$app/Contents/"
      plutil -replace CFBundleShortVersionString -string "$VERSION" "$app/Contents/Info.plist"
      # Preview builds use a separate identifier unless RELEASE_BUNDLE_ID is set.
      bundle_id="${RELEASE_BUNDLE_ID:-com.kof22.PerfectCup.preview}"
      plutil -replace CFBundleIdentifier -string "$bundle_id" "$app/Contents/Info.plist"
      entitlements="$MAC_DIR/Resources/PerfectCup.entitlements"
      # Sign the outer .app bundle without --deep so Contents/Helpers/perfectcup retains its
      # standalone non-sandboxed signature while still being sealed into CodeResources.
      if [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]]; then
         codesign --force --options runtime --timestamp \
            --entitlements "$entitlements" \
            --sign "$DEVELOPER_ID_APPLICATION" \
            "$app"
      else
         codesign --force \
            --entitlements "$entitlements" \
            --sign - \
            "$app"
      fi
      inspect "$app" "$bundle_id"
      if [[ -n "${PRINT_APP_PATH_FILE:-}" ]]; then
         printf '%s\n' "$app" > "$PRINT_APP_PATH_FILE"
      fi
      printf 'Built macOS bundle: %s\n' "$app"
      ;;
   cli-archive)
      [[ $# -ge 3 ]] || fail "Usage: mac-package.sh cli-archive /absolute/PerfectCup.app /absolute/out.tar.gz"
      app="$2"
      archive="$3"
      cli_bin="$app/Contents/Helpers/perfectcup"
      [[ -x "$cli_bin" ]] || fail "CLI binary not found in bundle: $cli_bin"
      stage="$(mktemp -d)"
      trap 'rm -rf "$stage"' EXIT
      cp "$cli_bin" "$stage/perfectcup"
      chmod +x "$stage/perfectcup"
      sign_cli_binary "$stage/perfectcup"
      "$stage/perfectcup" --version
      "$stage/perfectcup" status --simulated >/dev/null
      cp "$REPO_ROOT/LICENSE" "$stage/LICENSE"
      tar -czf "$archive" -C "$stage" perfectcup LICENSE
      shasum -a 256 "$archive"
      ;;
   dmg)
      [[ $# -ge 3 ]] || fail "Usage: mac-package.sh dmg /absolute/PerfectCup.app /absolute/out.dmg"
      app="$2"
      dmg="$3"
      [[ -d "$app" ]] || fail "App bundle not found: $app"
      if [[ "${REQUIRE_DEVELOPER_ID:-0}" == "1" ]]; then
         [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]] || fail "REQUIRE_DEVELOPER_ID=1 requires DEVELOPER_ID_APPLICATION."
         [[ -n "${NOTARYTOOL_PROFILE:-}" ]] || fail "REQUIRE_DEVELOPER_ID=1 requires NOTARYTOOL_PROFILE."
      fi
      stage="$(mktemp -d)"
      trap 'rm -rf "$stage"' EXIT
      cp -R "$app" "$stage/PerfectCup.app"
      ln -s /Applications "$stage/Applications"
      hdiutil create -volname "PerfectCup" -srcfolder "$stage" -ov -format UDZO "$dmg"
      if [[ -n "${DEVELOPER_ID_APPLICATION:-}" ]]; then
         codesign --force --timestamp --sign "$DEVELOPER_ID_APPLICATION" "$dmg"
         codesign --verify --strict --verbose=2 "$dmg"
      fi
      if [[ -n "${NOTARYTOOL_PROFILE:-}" ]]; then
         xcrun notarytool submit "$dmg" --keychain-profile "$NOTARYTOOL_PROFILE" --wait
         xcrun stapler staple "$dmg"
         xcrun stapler validate "$dmg"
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
      shasum -a 256 "$2/Contents/MacOS/PerfectCup" "$2/Contents/Helpers/perfectcup"
      ;;
   *)
      fail "Use: build [version] | cli-archive /abs/PerfectCup.app /abs/out.tar.gz | dmg /abs/PerfectCup.app /abs/out.dmg | verify /abs/PerfectCup.app TEAM_ID"
      ;;
esac
