#!/bin/bash
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

# Attaches macOS release artifacts + SHA256SUMS-macos to an existing Gitea draft release
# (created by the Windows draft job) so the final publish step exposes Windows + Apple
# assets atomically with zero partial-release window.
set -euo pipefail

[[ -n "${TOKEN:-}" ]] || { printf 'Missing TOKEN\n' >&2; exit 1; }
[[ -n "${TAG:-}" ]] || { printf 'Missing TAG\n' >&2; exit 1; }
[[ -n "${GITHUB_SERVER_URL:-}" && -n "${GITHUB_REPOSITORY:-}" ]] || { printf 'Missing GITHUB_SERVER_URL/GITHUB_REPOSITORY\n' >&2; exit 1; }
[[ $# -ge 1 ]] || { printf 'Usage: upload-draft-assets.sh <file1> [file2 ...]\n' >&2; exit 1; }

CHECKSUMS_NAME="${CHECKSUMS:-SHA256SUMS-macos}"
api="${GITHUB_SERVER_URL}/api/v1/repos/${GITHUB_REPOSITORY}"
auth=(-H "Authorization: token ${TOKEN}")

sums="$(mktemp)"
releases_json="$(mktemp)"
trap 'rm -f "$sums" "$releases_json"' EXIT

for f in "$@"; do
   [[ -f "$f" ]] || { printf 'Missing artifact: %s\n' "$f" >&2; exit 1; }
   (cd "$(dirname "$f")" && shasum -a 256 "$(basename "$f")")
done > "$sums"
cat "$sums"

# Look up the draft (or already-published) release matching TAG.
curl -fsS "${auth[@]}" "${api}/releases?limit=50" -o "$releases_json"
release_id="$(python3 -c '
import json, sys
tag = sys.argv[2]
releases = json.load(open(sys.argv[1]))
match = next((r for r in releases if r.get("tag_name") == tag), None)
if match is None:
   sys.exit(1)
print(match["id"])
' "$releases_json" "$TAG")" || {
   printf 'No Gitea release (draft or published) found for tag %s\n' "$TAG" >&2
   exit 1
}

upload_one() {
   local src="$1"
   local name="$2"
   local existing_ids
   existing_ids="$(python3 -c '
import json, sys
tag, name = sys.argv[2], sys.argv[3]
releases = json.load(open(sys.argv[1]))
match = next((r for r in releases if r.get("tag_name") == tag), None) or {}
for asset in match.get("assets") or []:
   if asset.get("name") == name:
      print(asset["id"])
' "$releases_json" "$TAG" "$name")"
   while IFS= read -r old_id; do
      [[ -n "$old_id" ]] || continue
      curl -fsS -X DELETE "${auth[@]}" "${api}/releases/${release_id}/assets/${old_id}"
   done <<< "$existing_ids"
   curl -fsS -o /dev/null "${auth[@]}" -F "attachment=@${src}" "${api}/releases/${release_id}/assets?name=${name}"
   printf 'Attached %s to release %s (id=%s)\n' "$name" "$TAG" "$release_id"
}

for f in "$@"; do
   upload_one "$f" "$(basename "$f")"
done
upload_one "$sums" "$CHECKSUMS_NAME"
