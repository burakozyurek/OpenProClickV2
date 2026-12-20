#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "${SCRIPT_DIR}"

if [[ "${1:-}" == "--uninstall" ]]; then
  echo "Uninstalling OpenProClickV2..."
  rm -f "${HOME}/.local/bin/openproclickv2" \
        "${HOME}/.local/share/applications/openproclickv2.desktop" \
        "${HOME}/.config/autostart/openproclickv2.desktop"
  rm -rf "${HOME}/.local/share/openproclickv2"
  for sz in 16 32 64 128 256 512 1024; do
    rm -f "${HOME}/.local/share/icons/hicolor/${sz}x${sz}/apps/openproclickv2.png"
  done
  if [[ -f "/etc/udev/rules.d/99-razer-proclickv2.rules" ]]; then
    sudo rm -f /etc/udev/rules.d/99-razer-proclickv2.rules
    sudo udevadm control --reload-rules || true
  fi
  update-desktop-database "${HOME}/.local/share/applications" >/dev/null 2>&1 || true
  echo "OpenProClickV2 has been uninstalled."
  exit 0
fi

echo "=== OpenProClickV2 Setup for Linux ==="

if ! python3 -c "import tkinter" >/dev/null 2>&1; then
  echo "Installing required Python Tkinter GUI package..."
  if command -v apt-get >/dev/null 2>&1; then
    sudo apt-get update -qq && sudo apt-get install -y python3-tk xdotool x11-utils libnotify-bin || sudo apt-get install -y python3-tk
  elif command -v dnf >/dev/null 2>&1; then
    sudo dnf install -y python3-tkinter xdotool xorg-x11-utils libnotify || sudo dnf install -y python3-tkinter
  elif command -v pacman >/dev/null 2>&1; then
    sudo pacman -Sy --noconfirm tk xdotool xorg-xprop libnotify || sudo pacman -Sy --noconfirm tk
  elif command -v zypper >/dev/null 2>&1; then
    sudo zypper install -y python3-tk xdotool xprop libnotify-tools || sudo zypper install -y python3-tk
  else
    echo "Warning: Could not auto-install python3-tk. Please install Tkinter using your distro package manager."
  fi
fi

echo "Configuring USB / 2.4GHz udev permissions..."
sudo cp "${SCRIPT_DIR}/99-razer-proclickv2.rules" /etc/udev/rules.d/99-razer-proclickv2.rules
sudo udevadm control --reload-rules
sudo udevadm trigger

mkdir -p "${HOME}/.local/bin" "${HOME}/.local/share/applications" "${HOME}/.local/share/openproclickv2/icons"
cp "${SCRIPT_DIR}/openproclickv2.py" "${HOME}/.local/bin/openproclickv2"
chmod +x "${HOME}/.local/bin/openproclickv2"

ICON_DIR=""
if [[ -d "${SCRIPT_DIR}/../assets/icons" ]]; then
  ICON_DIR="${SCRIPT_DIR}/../assets/icons"
elif [[ -d "${SCRIPT_DIR}/icons" ]]; then
  ICON_DIR="${SCRIPT_DIR}/icons"
fi

if [[ -n "${ICON_DIR}" ]]; then
  cp "${ICON_DIR}"/icon-*.png "${HOME}/.local/share/openproclickv2/icons/"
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
Comment=Control Center & Battery Monitor for Razer Pro Click V2
Exec=${HOME}/.local/bin/openproclickv2 --gui
Icon=openproclickv2
Terminal=false
Categories=Utility;HardwareSettings;Settings;
StartupNotify=true
EOF

update-desktop-database "${HOME}/.local/share/applications" >/dev/null 2>&1 || true
gtk-update-icon-cache -f -t "${HOME}/.local/share/icons/hicolor" >/dev/null 2>&1 || true

if [[ ":${PATH}:" != *":${HOME}/.local/bin:"* ]] && [[ -f "${HOME}/.bashrc" ]]; then
  if ! grep -q '.local/bin' "${HOME}/.bashrc" 2>/dev/null; then
    echo 'export PATH="${HOME}/.local/bin:${PATH}"' >> "${HOME}/.bashrc"
  fi
fi

echo ""
echo "Installation complete!"
echo "  - Launch from your Desktop App Menu ('OpenProClickV2')"
echo "  - Or run: ${HOME}/.local/bin/openproclickv2 --gui"
echo "  - To uninstall later: ${HOME}/.local/bin/openproclickv2 --uninstall"
