# OpenProClickV2

Standalone, zero-bloatware Control Center & Battery Monitor for the **Razer Pro Click V2** and **Razer Pro Click V2 Vertical** on **Windows**, **macOS (Apple Silicon & Intel)**, and **Linux** — with **no Razer Synapse**, **no OpenRazer daemon**, and **`0%` idle background CPU**.

---

## Quick Install (For New Users)

Download the installer for your operating system from [**GitHub Releases**](https://github.com/burakozyurek/OpenProClickV2/releases/latest):

### Windows 10 & 11 (`x64`)
- **Recommended Installer (`OpenProClickV2-v1.1.0-Setup-win-x64.exe`)**:
  1. Download and run `OpenProClickV2-v1.1.0-Setup-win-x64.exe` *(no administrator prompt required)*.
  2. Click **Install** — adds Start Menu & Desktop shortcuts, optional login startup, and **Windows Settings → Installed Apps** uninstall support.
- **Portable Option (`OpenProClickV2-v1.1.0-win-x64.zip`)**: Extract anywhere and run `OpenProClickV2.exe`.

### macOS 13+ (`Apple Silicon M1–M4` & `Intel`)
- **Recommended Disk Image (`OpenProClickV2-v1.1.0-Setup-macos-arm64.dmg` or `...-universal.dmg`)**:
  1. Open the `.dmg` file.
  2. Double-click **`Install OpenProClickV2.command`** *(copies `OpenProClickV2.app` to `/Applications`, clears macOS Gatekeeper quarantine automatically, and opens the Control Center)* — or drag `OpenProClickV2.app` to `Applications`.
  3. To uninstall anytime, double-click `Uninstall OpenProClickV2.command` inside the `.dmg`.

### Linux (`x86_64` & `ARM64` — Ubuntu, Debian, Fedora, Arch, Mint, Pop!_OS)
- **Ubuntu / Debian / Mint / Pop!_OS (`openproclickv2_1.1.0_all.deb`)**:
  ```bash
  sudo apt install ./openproclickv2_1.1.0_all.deb
  openproclickv2 --gui
  ```
- **Any Linux Distro (`OpenProClickV2-v1.1.0-Setup-linux.run`)**:
  ```bash
  chmod +x OpenProClickV2-v1.1.0-Setup-linux.run
  ./OpenProClickV2-v1.1.0-Setup-linux.run
  ```
  *(Automatically configures `/dev/hidraw*` USB permissions, installs `python3-tk` if missing, adds the Desktop app launcher, and installs `openproclickv2`. Run `openproclickv2 --uninstall` anytime to remove.)*

---

## Supported Connection Modes

| Connection Mode | Hardware IDs | Capabilities |
| :--- | :--- | :--- |
| **2.4 GHz HyperSpeed Wireless** | `VID_1532` & `PID_00D1` / `0x00C8` | **Full Hardware Control**: Live battery `%` & cell voltage (`V`), charging status (including while USB-C charging), Last Charged timestamp, Polling Rate (`125–1000 Hz`), Display Refresh Sync, Manual & Automatic `1000 Hz` Game Mode, Active DPI + 5 Onboard Stages, Thumb & Scroll Tilt Flash Remapping, Chroma RGB + Low-Battery Red Alert, and Idle Sleep (`1–15 min`). |
| **Wired USB-C** | `VID_1532` & `PID_00D0` / `0x00C7` | **Full Hardware Control**: Identical hardware feature set over direct USB-C cable. |
| **Bluetooth LE (`BT 1 / 2 / 3`)** | BLE HOGP (`0x1812` / `0x180F`) | **Live OS Battery `%` + Onboard Profile**: Reads live Bluetooth GATT battery `%` natively on Windows, macOS, and Linux while using your flashed onboard DPI stages, button mappings, and sleep timer *(Razer's vendor feature reports are disabled over BLE by mouse firmware; connect via 2.4 GHz or USB-C to write new hardware settings)*. |

---

## Key Features
- **Live Battery & Charging Telemetry**: Fuel-gauge `%`, cell voltage (`V`), charging state, dynamic tray/menu bar indicator, and persisted **Last Charged** timestamp.
- **Polling Rate & Game Mode (`125 / 250 / 500 / 1000 Hz`)**: Match your display's refresh rate on the desktop, enable **Automatic `1000 Hz` in games** (`0%` idle CPU event-driven detection + custom game/exclusion rules), or toggle **Manual `1000 Hz` Game Mode** independently from the header pill or tray menu.
- **Sensitivity & 5 Onboard Stages**: Adjust `100–30,000 DPI` and flash all 5 hardware stages directly to mouse memory.
- **Onboard Button Remapping**: Flash **Thumb Buttons (4 & 5)** and **Scroll Wheel Tilt (Left & Right)** to Horizontal/Vertical Scroll, Browser Back/Forward, Page Up/Down, Home/End, Arrow Keys, Volume, Media Track, or Zoom, with an **Invert** option.
- **Lighting & Power Saving**: Configure Chroma Underglow (`Off`, `Spectrum Cycling`, `Wave`, `Static Color`, `Breathing`), custom color, brightness, low-battery red alert, idle sleep timeout, and login startup.

---

## Building From Source

### Windows (`PowerShell` — Zero External Dependencies)
Uses the preinstalled Windows `.NET Framework 4.x` C# compiler (`csc.exe`):
```powershell
.\build_windows.ps1
```
Outputs both `OpenProClickV2.exe` and `OpenProClickV2-Setup-win-x64.exe`.

### macOS (`Xcode Command Line Tools` — `xcode-select --install`)
```bash
cd macos
chmod +x build_macos_arm64.sh package_macos_dmg.sh
./build_macos_arm64.sh universal
./package_macos_dmg.sh OpenProClickV2.app ../OpenProClickV2-Setup-macos-universal.dmg
```

### Linux (`bash`)
```bash
chmod +x linux/build_linux_packages.sh
./linux/build_linux_packages.sh dist 1.1.0
```
Outputs `openproclickv2_1.1.0_all.deb`, `OpenProClickV2-v1.1.0-Setup-linux.run`, and `OpenProClickV2-v1.1.0-linux.zip` in `dist/`.
