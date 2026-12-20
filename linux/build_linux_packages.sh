#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
RAW_OUT="${1:-${REPO_ROOT}/dist}"
mkdir -p "${RAW_OUT}"
OUT_DIR="$(cd "${RAW_OUT}" && pwd)"
VERSION="${2:-1.1.0}"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "${WORK_DIR}"' EXIT

# 1. Build universal self-extracting .run installer (Fedora / Arch / Ubuntu / Debian / openSUSE)
RUN_STAGE="${WORK_DIR}/run_stage"
mkdir -p "${RUN_STAGE}/icons"
cp "${SCRIPT_DIR}/openproclickv2.py" "${RUN_STAGE}/"
cp "${SCRIPT_DIR}/99-razer-proclickv2.rules" "${RUN_STAGE}/"
cp "${SCRIPT_DIR}/install_linux.sh" "${RUN_STAGE}/"
cp "${SCRIPT_DIR}/uninstall_linux.sh" "${RUN_STAGE}/"
cp "${REPO_ROOT}/README.md" "${RUN_STAGE}/"
cp "${REPO_ROOT}/assets/icons"/icon-*.png "${RUN_STAGE}/icons/"
chmod +x "${RUN_STAGE}/openproclickv2.py" "${RUN_STAGE}/install_linux.sh" "${RUN_STAGE}/uninstall_linux.sh"

PAYLOAD_TGZ="${WORK_DIR}/payload.tar.gz"
tar -czf "${PAYLOAD_TGZ}" -C "${RUN_STAGE}" .

OUT_RUN="${OUT_DIR}/OpenProClickV2-v${VERSION}-Setup-linux.run"
cat > "${OUT_RUN}" << 'EOF'
#!/usr/bin/env bash
set -euo pipefail

TMP_EXTRACT="$(mktemp -d)"
trap 'rm -rf "${TMP_EXTRACT}"' EXIT

ARCHIVE_LINE="$(awk '/^__ARCHIVE_BELOW__$/ {print NR + 1; exit 0; }' "$0")"
tail -n +"${ARCHIVE_LINE}" "$0" | base64 -d | tar -xz -C "${TMP_EXTRACT}"
bash "${TMP_EXTRACT}/install_linux.sh"

if [[ "${1:-}" != "--no-launch" ]] && [[ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ]]; then
  nohup "${HOME}/.local/bin/openproclickv2" --gui >/dev/null 2>&1 &
fi
exit 0
__ARCHIVE_BELOW__
EOF
base64 "${PAYLOAD_TGZ}" >> "${OUT_RUN}"
chmod +x "${OUT_RUN}"
echo "Built Linux self-extracting setup: ${OUT_RUN}"

# 2. Build Debian / Ubuntu / Mint / Pop!_OS .deb package (amd64 & arm64)
if command -v dpkg-deb >/dev/null 2>&1; then
  DEB_ROOT="${WORK_DIR}/deb_pkg"
  mkdir -p "${DEB_ROOT}/DEBIAN" \
           "${DEB_ROOT}/usr/bin" \
           "${DEB_ROOT}/lib/udev/rules.d" \
           "${DEB_ROOT}/usr/share/applications" \
           "${DEB_ROOT}/usr/share/openproclickv2/icons"

  cp "${SCRIPT_DIR}/openproclickv2.py" "${DEB_ROOT}/usr/bin/openproclickv2"
  chmod 0755 "${DEB_ROOT}/usr/bin/openproclickv2"
  cp "${SCRIPT_DIR}/99-razer-proclickv2.rules" "${DEB_ROOT}/lib/udev/rules.d/99-razer-proclickv2.rules"
  cp "${REPO_ROOT}/assets/icons"/icon-*.png "${DEB_ROOT}/usr/share/openproclickv2/icons/"

  for sz in 16 32 64 128 256 512 1024; do
    if [[ -f "${REPO_ROOT}/assets/icons/icon-${sz}.png" ]]; then
      mkdir -p "${DEB_ROOT}/usr/share/icons/hicolor/${sz}x${sz}/apps"
      cp "${REPO_ROOT}/assets/icons/icon-${sz}.png" "${DEB_ROOT}/usr/share/icons/hicolor/${sz}x${sz}/apps/openproclickv2.png"
    fi
  done

  cat > "${DEB_ROOT}/usr/share/applications/openproclickv2.desktop" << 'EOF'
[Desktop Entry]
Type=Application
Name=OpenProClickV2
Comment=Control Center & Battery Monitor for Razer Pro Click V2
Exec=/usr/bin/openproclickv2 --gui
Icon=openproclickv2
Terminal=false
Categories=Utility;HardwareSettings;Settings;
StartupNotify=true
EOF

  cat > "${DEB_ROOT}/DEBIAN/control" << EOF
Package: openproclickv2
Version: ${VERSION}
Section: utils
Priority: optional
Architecture: all
Depends: python3, python3-tk
Recommends: xdotool, x11-utils, libnotify-bin
Maintainer: OpenProClickV2 <https://github.com/burakozyurek/OpenProClickV2>
Homepage: https://github.com/burakozyurek/OpenProClickV2
Description: Hardware Control Center & Battery Monitor for Razer Pro Click V2
 Standalone, zero-daemon hardware controller and live battery monitor for
 Razer Pro Click V2 and Pro Click V2 Vertical over USB-C, 2.4GHz, and BLE.
EOF

  cat > "${DEB_ROOT}/DEBIAN/postinst" << 'EOF'
#!/bin/sh
set -e
udevadm control --reload-rules >/dev/null 2>&1 || true
udevadm trigger >/dev/null 2>&1 || true
update-desktop-database /usr/share/applications >/dev/null 2>&1 || true
EOF
  chmod 0755 "${DEB_ROOT}/DEBIAN/postinst"

  cat > "${DEB_ROOT}/DEBIAN/postrm" << 'EOF'
#!/bin/sh
set -e
udevadm control --reload-rules >/dev/null 2>&1 || true
update-desktop-database /usr/share/applications >/dev/null 2>&1 || true
EOF
  chmod 0755 "${DEB_ROOT}/DEBIAN/postrm"

  OUT_DEB="${OUT_DIR}/openproclickv2_${VERSION}_all.deb"
  dpkg-deb --build --root-owner-group "${DEB_ROOT}" "${OUT_DEB}" >/dev/null
  echo "Built Debian/Ubuntu package: ${OUT_DEB}"
fi

# 3. Build portable .zip archive
OUT_ZIP="${OUT_DIR}/OpenProClickV2-v${VERSION}-linux.zip"
(cd "${RUN_STAGE}" && zip -qr "${OUT_ZIP}" .)
echo "Built Linux portable archive: ${OUT_ZIP}"
