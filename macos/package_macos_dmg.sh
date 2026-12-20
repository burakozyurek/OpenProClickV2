#!/usr/bin/env bash
set -euo pipefail

APP_BUNDLE="${1:-OpenProClickV2.app}"
OUT_DMG="${2:-OpenProClickV2-Setup-macos.dmg}"

if [[ ! -d "${APP_BUNDLE}" ]]; then
  echo "Error: App bundle '${APP_BUNDLE}' not found." >&2
  exit 1
fi

STAGE_DIR="$(mktemp -d)"
trap 'rm -rf "${STAGE_DIR}"' EXIT

ditto "${APP_BUNDLE}" "${STAGE_DIR}/OpenProClickV2.app"
ln -s /Applications "${STAGE_DIR}/Applications"

cat > "${STAGE_DIR}/Install OpenProClickV2.command" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail

SRC_DIR="$(cd "$(dirname "$0")" && pwd)"
SRC_APP="${SRC_DIR}/OpenProClickV2.app"

echo "Installing OpenProClickV2..."
killall OpenProClickV2 >/dev/null 2>&1 || true
sleep 0.3

if [[ -w "/Applications" ]]; then
  DEST_DIR="/Applications"
else
  DEST_DIR="${HOME}/Applications"
  mkdir -p "${DEST_DIR}"
fi

DEST_APP="${DEST_DIR}/OpenProClickV2.app"
rm -rf "${DEST_APP}"
ditto "${SRC_APP}" "${DEST_APP}"
xattr -dr com.apple.quarantine "${DEST_APP}" >/dev/null 2>&1 || true

echo "Installed to ${DEST_APP}"
echo "Launching OpenProClickV2..."
open "${DEST_APP}" --args --gui
EOF
chmod +x "${STAGE_DIR}/Install OpenProClickV2.command"

cat > "${STAGE_DIR}/Uninstall OpenProClickV2.command" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail

echo "Uninstalling OpenProClickV2..."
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
