#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "${SCRIPT_DIR}"

APP_NAME="OpenProClickV2"
APP_BUNDLE="${APP_NAME}.app"
MACOS_DIR="${APP_BUNDLE}/Contents/MacOS"
RES_DIR="${APP_BUNDLE}/Contents/Resources"
ICON_SRC_DIR="../assets/icons"
MODE="${1:-universal}" # "arm64", "x86_64", or "universal"
OUT_DMG="${2:-}"       # Optional path to also package a .dmg installer

rm -rf "${APP_BUNDLE}"
mkdir -p "${MACOS_DIR}" "${RES_DIR}"

if [[ -d "${ICON_SRC_DIR}" ]] && command -v iconutil >/dev/null 2>&1; then
  ICONSET_DIR="AppIcon.iconset"
  rm -rf "${ICONSET_DIR}" && mkdir -p "${ICONSET_DIR}"
  for spec in "16:16x16" "32:16x16@2x" "32:32x32" "64:32x32@2x" "128:128x128" "256:128x128@2x" "256:256x256" "512:256x256@2x" "512:512x512" "1024:512x512@2x"; do
    cp "${ICON_SRC_DIR}/icon-${spec%%:*}.png" "${ICONSET_DIR}/icon_${spec##*:}.png"
  done
  iconutil -c icns "${ICONSET_DIR}" -o "${RES_DIR}/AppIcon.icns"
  rm -rf "${ICONSET_DIR}"
fi

compile_arch() {
  local arch="$1" out="$2"
  clang -O2 -target "${arch}-apple-macosx13.0" -c razer_usb.c -o "razer_usb_${arch}.o"
  swiftc -O -target "${arch}-apple-macosx13.0" -import-objc-header razer_usb.h \
    "razer_usb_${arch}.o" OpenProClickV2.swift \
    -framework Cocoa -framework IOKit -framework CoreGraphics -framework UniformTypeIdentifiers -o "${out}"
  rm -f "razer_usb_${arch}.o"
}

if [[ "${MODE}" == "arm64" || "${MODE}" == "x86_64" ]]; then
  compile_arch "${MODE}" "${MACOS_DIR}/${APP_NAME}"
else
  compile_arch arm64  "${MACOS_DIR}/${APP_NAME}_arm64"
  compile_arch x86_64 "${MACOS_DIR}/${APP_NAME}_x86_64"
  lipo -create -output "${MACOS_DIR}/${APP_NAME}" "${MACOS_DIR}/${APP_NAME}_arm64" "${MACOS_DIR}/${APP_NAME}_x86_64"
  rm -f "${MACOS_DIR}/${APP_NAME}_arm64" "${MACOS_DIR}/${APP_NAME}_x86_64"
fi

cat > "${APP_BUNDLE}/Contents/Info.plist" << 'EOF'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
    <key>CFBundleExecutable</key><string>OpenProClickV2</string>
    <key>CFBundleIdentifier</key><string>com.burakozyurek.openproclickv2</string>
    <key>CFBundleName</key><string>OpenProClickV2</string>
    <key>CFBundleIconFile</key><string>AppIcon</string>
    <key>CFBundleVersion</key><string>1.1.0</string>
    <key>CFBundleShortVersionString</key><string>1.1.0</string>
    <key>LSMinimumSystemVersion</key><string>13.0</string>
    <key>LSUIElement</key><true/>
    <key>NSHighResolutionCapable</key><true/>
</dict></plist>
EOF

codesign --force --deep --sign - "${APP_BUNDLE}" >/dev/null 2>&1 || true
echo "Built ${APP_BUNDLE} (${MODE})"

if [[ -n "${OUT_DMG}" ]]; then
  STAGE_DIR="$(mktemp -d)"
  trap 'rm -rf "${STAGE_DIR}"' EXIT
  ditto "${APP_BUNDLE}" "${STAGE_DIR}/OpenProClickV2.app"
  ln -s /Applications "${STAGE_DIR}/Applications"

  cat > "${STAGE_DIR}/Install OpenProClickV2.command" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
SRC_APP="$(cd "$(dirname "$0")" && pwd)/OpenProClickV2.app"
killall OpenProClickV2 >/dev/null 2>&1 || true
sleep 0.3
DEST_DIR="/Applications"
if [[ ! -w "/Applications" ]]; then DEST_DIR="${HOME}/Applications"; mkdir -p "${DEST_DIR}"; fi
DEST_APP="${DEST_DIR}/OpenProClickV2.app"
rm -rf "${DEST_APP}"
ditto "${SRC_APP}" "${DEST_APP}"
xattr -dr com.apple.quarantine "${DEST_APP}" >/dev/null 2>&1 || true
echo "Installed to ${DEST_APP}"
open "${DEST_APP}" --args --gui
EOF
  chmod +x "${STAGE_DIR}/Install OpenProClickV2.command"

  cat > "${STAGE_DIR}/Uninstall OpenProClickV2.command" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail
killall OpenProClickV2 >/dev/null 2>&1 || true
rm -rf "/Applications/OpenProClickV2.app" "${HOME}/Applications/OpenProClickV2.app"
rm -f "${HOME}/Library/LaunchAgents/com.burakozyurek.openproclickv2.plist"
defaults delete com.burakozyurek.openproclickv2 >/dev/null 2>&1 || true
echo "OpenProClickV2 has been removed."
EOF
  chmod +x "${STAGE_DIR}/Uninstall OpenProClickV2.command"

  rm -f "${OUT_DMG}"
  hdiutil create -volname "OpenProClickV2" -srcfolder "${STAGE_DIR}" -ov -format UDZO "${OUT_DMG}" >/dev/null
  echo "Built macOS installer DMG: ${OUT_DMG}"
fi
