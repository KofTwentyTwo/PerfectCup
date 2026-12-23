#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Archive and export PerfectCup for iOS / iPadOS (TestFlight & App Store Connect).
set -euo pipefail
REPO_ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
RAW_VERSION="${1:-0.5.0}"
BUILD_NUMBER="${2:-1}"

# Apple App Store Connect requires CFBundleShortVersionString (MARKETING_VERSION) to be
# strictly 1-3 period-separated non-negative integers (strip any SemVer prerelease suffix).
MARKETING_VERSION="${RAW_VERSION%%-*}"
if [[ ! "$MARKETING_VERSION" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]]; then
   printf 'Invalid Apple MARKETING_VERSION derived from "%s": "%s"\n' "$RAW_VERSION" "$MARKETING_VERSION" >&2
   exit 1
fi

ICON_FILE="${REPO_ROOT}/ios/Assets.xcassets/AppIcon.appiconset/AppIcon-1024.png"
if [[ -f "$ICON_FILE" ]] && command -v sips >/dev/null 2>&1; then
   has_alpha="$(sips -g hasAlpha "$ICON_FILE" | awk '/hasAlpha:/ {print $2}')"
   if [[ "$has_alpha" != "no" ]]; then
      printf 'AppIcon-1024.png must be opaque (hasAlpha=%s). App Store Connect rejects transparent iOS app icons.\n' "$has_alpha" >&2
      exit 1
   fi
fi

OUT_DIR="${REPO_ROOT}/out/ios"
ARCHIVE_PATH="${OUT_DIR}/PerfectCup-${RAW_VERSION}.xcarchive"
EXPORT_DIR="${OUT_DIR}/export"

mkdir -p "$OUT_DIR" "$EXPORT_DIR"

if [[ -n "${APPLE_TEAM_ID:-}" ]]; then
   DESTINATION="export"
   if [[ "${IOS_UPLOAD_TESTFLIGHT:-0}" == "1" ]]; then
      DESTINATION="upload"
   fi

   # Archive unsigned so headless Apple Silicon hosts without registered iOS dev
   # devices can still proceed to cloud-managed App Store Distribution signing
   # during -exportArchive -allowProvisioningUpdates.
   xcodebuild archive \
      -project "$REPO_ROOT/ios/PerfectCup.xcodeproj" \
      -scheme PerfectCup \
      -configuration Release \
      -destination "generic/platform=iOS" \
      -archivePath "$ARCHIVE_PATH" \
      CODE_SIGNING_ALLOWED=NO \
      MARKETING_VERSION="$MARKETING_VERSION" \
      CURRENT_PROJECT_VERSION="$BUILD_NUMBER" \
      DEVELOPMENT_TEAM="$APPLE_TEAM_ID"

   EXPORT_PLIST="${OUT_DIR}/ExportOptions.plist"
   cat > "$EXPORT_PLIST" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
   <key>method</key>
   <string>app-store-connect</string>
   <key>destination</key>
   <string>${DESTINATION}</string>
   <key>teamID</key>
   <string>${APPLE_TEAM_ID}</string>
   <key>signingStyle</key>
   <string>automatic</string>
   <key>uploadSymbols</key>
   <true/>
   <key>manageAppVersionAndBuildNumber</key>
   <false/>
</dict>
</plist>
PLIST

   xcodebuild -exportArchive \
      -archivePath "$ARCHIVE_PATH" \
      -exportOptionsPlist "$EXPORT_PLIST" \
      -exportPath "$EXPORT_DIR" \
      -allowProvisioningUpdates

   if [[ "$DESTINATION" == "export" ]]; then
      if [[ -f "$EXPORT_DIR/PerfectCup.ipa" ]]; then
         mv "$EXPORT_DIR/PerfectCup.ipa" "$EXPORT_DIR/PerfectCup-${RAW_VERSION}-ios.ipa"
      fi
      if [[ ! -s "$EXPORT_DIR/PerfectCup-${RAW_VERSION}-ios.ipa" ]]; then
         printf 'Expected signed IPA missing or empty in %s\n' "$EXPORT_DIR" >&2
         exit 1
      fi
   fi
   ls -la "$EXPORT_DIR"
else
   xcodebuild archive \
      -project "$REPO_ROOT/ios/PerfectCup.xcodeproj" \
      -scheme PerfectCup \
      -configuration Release \
      -destination "generic/platform=iOS" \
      -archivePath "$ARCHIVE_PATH" \
      MARKETING_VERSION="$MARKETING_VERSION" \
      CURRENT_PROJECT_VERSION="$BUILD_NUMBER" \
      CODE_SIGNING_ALLOWED=NO
   printf 'Built unsigned iOS archive (set APPLE_TEAM_ID for signed TestFlight export): %s\n' "$ARCHIVE_PATH"
fi
