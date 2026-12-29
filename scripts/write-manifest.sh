#!/bin/sh
# Writes matfamily-update.json for the packages in a folder: MatFamily itself and MatLauncher find new versions by it.
#   scripts/write-manifest.sh <folder> <version> <channel> <build number>
set -eu
cd "$1"
sum() { sha256sum "$1" | cut -d' ' -f1; }
for file in MatFamilySetup.exe MatFamily-macOS-arm64.zip MatFamily-macOS-x64.zip MatFamily-macOS-arm64.dmg MatFamily-macOS-x64.dmg MatFamily-linux-x64.tar.gz; do [ -s "$file" ] || { echo "$file is missing" >&2; exit 1; }; done
cat > matfamily-update.json <<JSON
{
  "version": "$2",
  "channel": "$3",
  "buildNumber": $4,
  "setup": "MatFamilySetup.exe",
  "sha256": "$(sum MatFamilySetup.exe)",
  "publishedAt": "$(date -u +%Y-%m-%dT%H:%M:%SZ)",
  "packages": {
    "win-x64": { "file": "MatFamilySetup.exe", "sha256": "$(sum MatFamilySetup.exe)" },
    "osx-arm64": { "file": "MatFamily-macOS-arm64.zip", "sha256": "$(sum MatFamily-macOS-arm64.zip)" },
    "osx-x64": { "file": "MatFamily-macOS-x64.zip", "sha256": "$(sum MatFamily-macOS-x64.zip)" },
    "linux-x64": { "file": "MatFamily-linux-x64.tar.gz", "sha256": "$(sum MatFamily-linux-x64.tar.gz)" }
  }
}
JSON
jq -e . matfamily-update.json
