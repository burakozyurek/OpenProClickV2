#!/usr/bin/env bash
set -euo pipefail

echo "Installing OpenProClickV2 udev rules and desktop launcher..."
sudo cp 99-razer-proclickv2.rules /etc/udev/rules.d/99-razer-proclickv2.rules
sudo udevadm control --reload-rules
sudo udevadm trigger

mkdir -p "${HOME}/.local/bin" "${HOME}/.local/share/applications"
cp openproclickv2.py "${HOME}/.local/bin/openproclickv2"
chmod +x "${HOME}/.local/bin/openproclickv2"

cat > "${HOME}/.local/share/applications/openproclickv2.desktop" << EOF
[Desktop Entry]
Type=Application
Name=OpenProClickV2
Comment=Standalone Hardware Control Center for Razer Pro Click V2
Exec=${HOME}/.local/bin/openproclickv2 --gui
Terminal=false
Categories=Utility;HardwareSettings;Settings;
EOF

echo "Installed to ${HOME}/.local/bin/openproclickv2"
echo "Run 'openproclickv2 --gui' for the Control Center or 'openproclickv2 --status' for CLI telemetry."
