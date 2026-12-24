#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
app="dist/CodexTokenMonitor.app"
bin="$app/Contents/MacOS"
resources="$app/Contents/Resources"
setdir=dist/Pulse.iconset
mkdir -p "$bin" "$resources" "$setdir"
for size in 16 32 128 256 512; do
    sips -z "$size" "$size" icons/Pulse.png --out "$setdir/icon_${size}x${size}.png" >/dev/null
    sips -z "$((size*2))" "$((size*2))" icons/Pulse.png --out "$setdir/icon_${size}x${size}@2x.png" >/dev/null
done
iconutil -c icns "$setdir" -o "$resources/Pulse.icns"
cp icons/PulseTemplate.png "$resources/"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>CodexTokenMonitor</string>
<key>CFBundleIdentifier</key><string>io.github.gaoyang5323.CodexTokenMonitor</string>
<key>CFBundleIconFile</key><string>Pulse.icns</string>
<key>CFBundleName</key><string>Codex Token Monitor</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>1.3.0</string>
<key>CFBundleVersion</key><string>130</string>
<key>LSMinimumSystemVersion</key><string>13.0</string>
<key>LSUIElement</key><true/>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
PLIST
for arch in arm64 x86_64; do
    xcrun swiftc -swift-version 5 -O -target "$arch-apple-macos13.0" macOS/*.swift -o "dist/monitor-$arch"
done
lipo -create dist/monitor-{arm64,x86_64} -output "$bin/CodexTokenMonitor"
codesign --force --sign - "$app"
codesign --verify --deep --strict "$app"
"$bin/CodexTokenMonitor" --test
ditto -c -k --keepParent "$app" dist/CodexTokenMonitor-macOS-universal.zip
