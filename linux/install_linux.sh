#!/usr/bin/env bash
set -euo pipefail

echo "Installing OpenProClickV2 udev rules, icons, and desktop launcher..."
sudo cp 99-razer-proclickv2.rules /etc/udev/rules.d/99-razer-proclickv2.rules
sudo udevadm control --reload-rules
sudo udevadm trigger

mkdir -p "${HOME}/.local/bin" "${HOME}/.local/share/applications" "${HOME}/.local/share/openproclickv2/icons"
cp openproclickv2.py "${HOME}/.local/bin/openproclickv2"
chmod +x "${HOME}/.local/bin/openproclickv2"

ICON_DIR=""
if [[ -d "../assets/icons" ]]; then
  ICON_DIR="../assets/icons"
elif [[ -d "./icons" ]]; then
  ICON_DIR="./icons"
fi

if [[ -n "${ICON_DIR}" ]]; then
  cp "${ICON_DIR}"/icon-*.png "${HOME}/.local/share/openproclickv2/icons/"
  if [[ -f "${ICON_DIR}/bg-mouse.jpg" ]]; then
    cp "${ICON_DIR}/bg-mouse.jpg" "${HOME}/.local/share/openproclickv2/icons/"
  fi
  for sz in 16 32 64 128 256 512 1024; do
    if [[ -f "${ICON_DIR}/icon-${sz}.png" ]]; then
      mkdir -p "${HOME}/.local/share/icons/hicolor/${sz}x${sz}/apps"
      cp "${ICON_DIR}/icon-${sz}.png" "${HOME}/.local/share/icons/hicolor/${sz}x${sz}/apps/openproclickv2.png"
    fi
  done
fi

cat > "${HOME}/.local/share/applications/openproclickv2.desktop" << EOF
[Desktop Entry]
Type=Application
Name=OpenProClickV2
Comment=Standalone Hardware Control Center for Razer Pro Click V2
Exec=${HOME}/.local/bin/openproclickv2 --gui
Icon=openproclickv2
Terminal=false
Categories=Utility;HardwareSettings;Settings;
EOF

echo "Installed to ${HOME}/.local/bin/openproclickv2"
echo "Run 'openproclickv2 --gui' for the Control Center or 'openproclickv2 --status' for CLI telemetry."
