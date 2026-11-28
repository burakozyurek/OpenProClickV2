#!/usr/bin/env bash
set -euo pipefail

APP_NAME="OpenProClickV2"
APP_BUNDLE="${APP_NAME}.app"
MACOS_DIR="${APP_BUNDLE}/Contents/MacOS"
RES_DIR="${APP_BUNDLE}/Contents/Resources"

rm -rf "${APP_BUNDLE}"
mkdir -p "${MACOS_DIR}" "${RES_DIR}"

swiftc -O -target arm64-apple-macosx13.0 \
  -framework Cocoa -framework IOKit \
  -o "${MACOS_DIR}/${APP_NAME}" \
  OpenProClickV2.swift

cat > "${APP_BUNDLE}/Contents/Info.plist" << 'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
    <key>CFBundleExecutable</key>
    <string>OpenProClickV2</string>
    <key>CFBundleIdentifier</key>
    <string>com.burakozyurek.openproclickv2</string>
    <key>CFBundleName</key>
    <string>OpenProClickV2</string>
    <key>CFBundleVersion</key>
    <string>1.0.0</string>
    <key>CFBundleShortVersionString</key>
    <string>1.0.0</string>
    <key>LSUIElement</key>
    <true/>
</dict>
</plist>
EOF

echo "Built ${APP_BUNDLE} (Apple Silicon arm64)"
