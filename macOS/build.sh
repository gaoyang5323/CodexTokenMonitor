#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
app="dist/CodexTokenMonitor.app"
bin="$app/Contents/MacOS"
mkdir -p "$bin"
cat > "$app/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<plist version="1.0"><dict>
<key>CFBundleExecutable</key><string>CodexTokenMonitor</string>
<key>CFBundleIdentifier</key><string>io.github.gaoyang5323.CodexTokenMonitor</string>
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
