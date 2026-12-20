#!/usr/bin/env bash
set -euo pipefail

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
