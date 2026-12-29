#!/bin/sh
# Packs a published MatFamily into MatFamily.app, a disk image and a ZIP.
#   scripts/package-macos.sh <publish folder> <osx-arm64|osx-x64> <version> <build number> <output folder>
set -eu
publish="$1"; rid="$2"; version="$3"; build="$4"; out="$5"
root="$(cd "$(dirname "$0")/.." && pwd)"
id="info.schmoldt.matfamily.desktop"
number="$(sed -n 's:.*<MatFamilyMajor>\(.*\)</MatFamilyMajor>.*:\1:p' "$root/Directory.Build.props").$(sed -n 's:.*<MatFamilyMinor>\(.*\)</MatFamilyMinor>.*:\1:p' "$root/Directory.Build.props").$build"
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
app="$work/image/MatFamily.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources" "$work/MatFamily.iconset" "$out"
cp -R "$publish/." "$app/Contents/MacOS/"
# The assembly keeps its name, because the server is called MatFamily as well; what people see is MatFamily.
mv "$app/Contents/MacOS/MatFamilyDesktop" "$app/Contents/MacOS/MatFamily"
chmod +x "$app/Contents/MacOS/MatFamily"

for size in 16 32 128 256 512; do
  sips -z $size $size "$root/branding/matfamily-mac-1024.png" --out "$work/MatFamily.iconset/icon_${size}x${size}.png" > /dev/null
  sips -z $((size * 2)) $((size * 2)) "$root/branding/matfamily-mac-1024.png" --out "$work/MatFamily.iconset/icon_${size}x${size}@2x.png" > /dev/null
done
iconutil -c icns "$work/MatFamily.iconset" -o "$app/Contents/Resources/MatFamily.icns"

cat > "$app/Contents/Info.plist" <<PLIST
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleIdentifier</key><string>$id</string>
  <key>CFBundleName</key><string>MatFamily</string>
  <key>CFBundleDisplayName</key><string>MatFamily</string>
  <key>CFBundleExecutable</key><string>MatFamily</string>
  <key>CFBundleIconFile</key><string>MatFamily</string>
  <key>CFBundlePackageType</key><string>APPL</string>
  <key>CFBundleShortVersionString</key><string>$number</string>
  <key>CFBundleVersion</key><string>$build</string>
  <key>CFBundleGetInfoString</key><string>MatFamily $version</string>
  <key>NSHumanReadableCopyright</key><string>© Matthias Schmoldt</string>
  <key>LSMinimumSystemVersion</key><string>13.0</string>
  <key>LSApplicationCategoryType</key><string>public.app-category.lifestyle</string>
  <key>NSHighResolutionCapable</key><true/>
  <key>CFBundleDevelopmentRegion</key><string>de</string>
  <key>NSLocalNetworkUsageDescription</key><string>MatFamily verbindet sich mit dem MatFamily deiner Familie in deinem Netzwerk.</string>
  <key>NSAppTransportSecurity</key><dict><key>NSAllowsLocalNetworking</key><true/></dict>
</dict>
</plist>
PLIST

# Every .NET program has the same UUID, and macOS remembers its question about the local network by it.
perl "$root/scripts/macho-uuid.pl" "$app/Contents/MacOS/MatFamily" "$id/$rid"
# Without a certificate of Apple: the first start needs a right click and "Open".
codesign --force --deep --sign - "$app"
codesign --verify --deep --strict "$app"
ln -s /Applications "$work/image/Programme"
for attempt in 1 2 3 4 5; do
  hdiutil create -volname MatFamily -srcfolder "$work/image" -ov -format UDZO "$out/MatFamily-macOS-${rid#osx-}.dmg" > /dev/null && break
  [ "$attempt" = 5 ] && exit 1
  sleep $((attempt * 5))
done
cp -R "$app" "$out/"
# For the updates in the app and for MatLauncher.
ditto -c -k --keepParent "$app" "$out/MatFamily-macOS-${rid#osx-}.zip"
ls -l "$out"
