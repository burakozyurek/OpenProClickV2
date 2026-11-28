#!/usr/bin/env bash
set -euo pipefail

APP_NAME="OpenProClickV2"
APP_BUNDLE="${APP_NAME}.app"
MACOS_DIR="${APP_BUNDLE}/Contents/MacOS"
RES_DIR="${APP_BUNDLE}/Contents/Resources"
MODE="${1:-universal}" # "arm64", "x86_64", or "universal" (default)

rm -rf "${APP_BUNDLE}"
mkdir -p "${MACOS_DIR}" "${RES_DIR}"

if [[ "${MODE}" == "arm64" ]]; then
  clang -O2 -target arm64-apple-macosx13.0 -c razer_usb.c -o razer_usb_arm64.o
  swiftc -O -target arm64-apple-macosx13.0 \
    -import-objc-header razer_usb.h \
    razer_usb_arm64.o OpenProClickV2.swift \
    -framework Cocoa -framework IOKit -framework CoreGraphics -framework UniformTypeIdentifiers \
    -o "${MACOS_DIR}/${APP_NAME}"
  rm -f razer_usb_arm64.o
elif [[ "${MODE}" == "x86_64" ]]; then
  clang -O2 -target x86_64-apple-macosx13.0 -c razer_usb.c -o razer_usb_x86_64.o
  swiftc -O -target x86_64-apple-macosx13.0 \
    -import-objc-header razer_usb.h \
    razer_usb_x86_64.o OpenProClickV2.swift \
    -framework Cocoa -framework IOKit -framework CoreGraphics -framework UniformTypeIdentifiers \
    -o "${MACOS_DIR}/${APP_NAME}"
  rm -f razer_usb_x86_64.o
else
  clang -O2 -target arm64-apple-macosx13.0 -c razer_usb.c -o razer_usb_arm64.o
  swiftc -O -target arm64-apple-macosx13.0 \
    -import-objc-header razer_usb.h \
    razer_usb_arm64.o OpenProClickV2.swift \
    -framework Cocoa -framework IOKit -framework CoreGraphics -framework UniformTypeIdentifiers \
    -o "${MACOS_DIR}/${APP_NAME}_arm64"

  clang -O2 -target x86_64-apple-macosx13.0 -c razer_usb.c -o razer_usb_x86_64.o
  swiftc -O -target x86_64-apple-macosx13.0 \
    -import-objc-header razer_usb.h \
    razer_usb_x86_64.o OpenProClickV2.swift \
    -framework Cocoa -framework IOKit -framework CoreGraphics -framework UniformTypeIdentifiers \
    -o "${MACOS_DIR}/${APP_NAME}_x86_64"

  lipo -create -output "${MACOS_DIR}/${APP_NAME}" \
    "${MACOS_DIR}/${APP_NAME}_arm64" \
    "${MACOS_DIR}/${APP_NAME}_x86_64"
  rm -f "${MACOS_DIR}/${APP_NAME}_arm64" "${MACOS_DIR}/${APP_NAME}_x86_64" razer_usb_arm64.o razer_usb_x86_64.o
fi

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
    <string>1.1.0</string>
    <key>CFBundleShortVersionString</key>
    <string>1.1.0</string>
    <key>LSMinimumSystemVersion</key>
    <string>13.0</string>
    <key>LSUIElement</key>
    <true/>
    <key>NSHighResolutionCapable</key>
    <true/>
</dict>
</plist>
EOF

codesign --force --deep --sign - "${APP_BUNDLE}" >/dev/null 2>&1 || true
echo "Built ${APP_BUNDLE} (${MODE})"
