#!/usr/bin/env python3
"""
OpenProClickV2 for Linux (x86_64 & ARM64)
Standalone Hardware Control Center & CLI for Razer Pro Click V2 / Vertical.
Talks directly to /dev/hidraw* via Linux ioctl HIDIOCSFEATURE / HIDIOCGFEATURE
(Wired USB-C + 2.4GHz Wireless) and /sys/class/power_supply (Bluetooth LE),
with zero dependency on OpenRazer or third-party daemons.
"""

import argparse
import datetime
import fcntl
import glob
import json
import os
import re
import subprocess
import threading
import time

VID_RAZER = 0x1532
TX_ID = 0x1F

SUPPORTED_PIDS = {
    0x00D0: ("Razer Pro Click V2", "Wired USB-C", True),
    0x00D1: ("Razer Pro Click V2", "2.4GHz Wireless", False),
    0x00C7: ("Razer Pro Click V2 Vertical", "Wired USB-C", True),
    0x00C8: ("Razer Pro Click V2 Vertical", "2.4GHz Wireless", False),
}

BUTTON_LABELS = [
    "Horizontal: Scroll Left / Right",
    "Vertical: Scroll Down / Up",
    "Browser: Back / Forward (Default)",
    "Keyboard: Page Up / Page Down",
    "Keyboard: Home / End",
    "Keyboard: Arrow Up / Arrow Down",
    "Keyboard: Arrow Left / Arrow Right",
    "Media: Volume Down / Volume Up",
    "Media: Previous / Next Track",
    "Browser: Zoom Out / Zoom In (Ctrl - / +)",
]

CONFIG_PATH = os.path.expanduser("~/.config/openproclickv2/config.json")
AUTOSTART_DESKTOP = os.path.expanduser("~/.config/autostart/openproclickv2.desktop")


def _ioc(dir_bits, type_ch, nr, size):
    return (dir_bits << 30) | (size << 16) | (ord(type_ch) << 8) | nr


def hidiocsfeature(length):
    return _ioc(3, "H", 0x06, length)


def hidiocgfeature(length):
    return _ioc(3, "H", 0x07, length)


def load_config():
    defaults = {
        "desktop_polling_rate": 250,
        "sync_display": False,
        "game_boost": True,
        "notify_boost_on": True,
        "notify_boost_off": True,
        "refresh_seconds": 30,
        "chroma_effect": 1,
        "chroma_color": "#44D62C",
        "chroma_brightness": 100,
        "low_bat_red_rgb": True,
        "last_charged_time": "",
        "custom_games": [],
        "excluded_apps": [],
    }
    try:
        if os.path.exists(CONFIG_PATH):
            with open(CONFIG_PATH, "r", encoding="utf-8") as f:
                data = json.load(f)
                defaults.update(data)
    except Exception:
        pass
    return defaults


def save_config(cfg):
    try:
        os.makedirs(os.path.dirname(CONFIG_PATH), exist_ok=True)
        with open(CONFIG_PATH, "w", encoding="utf-8") as f:
            json.dump(cfg, f, indent=2)
    except Exception:
        pass


def detect_display_refresh_hz():
    try:
        out = subprocess.check_output(["xrandr", "--current"], stderr=subprocess.DEVNULL, text=True, timeout=1.5)
        for line in out.splitlines():
            if "*" in line:
                m = re.search(r"(\d+(?:\.\d+)?)\*", line)
                if m:
                    return max(60, int(round(float(m.group(1)))))
    except Exception:
        pass
    return 60


def closest_supported_rate(display_hz):
    for r in (125, 250, 500, 1000):
        if r >= display_hz:
            return r
    return 1000


def detect_active_linux_game(custom_games, excluded_apps=()):
    try:
        win_id = subprocess.check_output(["xdotool", "getactivewindow"], stderr=subprocess.DEVNULL, text=True, timeout=0.6).strip()
        pid = subprocess.check_output(["xdotool", "getwindowpid", win_id], stderr=subprocess.DEVNULL, text=True, timeout=0.6).strip()
        exe = os.path.realpath(f"/proc/{pid}/exe")
        name = os.path.basename(exe)
        lower_name = name.lower()
        lower_exe = exe.lower()
        for ex in excluded_apps:
            if ex.lower() == lower_name:
                return None
        for cg in custom_games:
            if cg.lower() == lower_name:
                return name
        wm_state = subprocess.check_output(["xprop", "-id", win_id, "_NET_WM_STATE"], stderr=subprocess.DEVNULL, text=True, timeout=0.6)
        if "_NET_WM_STATE_FULLSCREEN" in wm_state:
            for marker in ("/steamapps/common/", "/heroic/", "/lutris/", "/games/", "wine-preloader", "wine64-preloader"):
                if marker in lower_exe:
                    return name
    except Exception:
        pass
    return None


class RazerLinuxHid:
    _lock = threading.Lock()

    @staticmethod
    def _find_hidraw_candidates():
        wired = []
        wireless = []
        for sys_path in sorted(glob.glob("/sys/class/hidraw/hidraw*")):
            uevent_file = os.path.join(sys_path, "device", "uevent")
            if not os.path.exists(uevent_file):
                continue
            try:
                with open(uevent_file, "r", encoding="utf-8", errors="ignore") as f:
                    txt = f.read()
            except Exception:
                continue

            # Format: HID_ID=0003:00001532:000000D1 (0003 = USB)
            m = re.search(r"HID_ID=([0-9A-Fa-f]{4}):0*([0-9A-Fa-f]{4}):0*([0-9A-Fa-f]{4})", txt)
            if not m:
                continue
            bus = int(m.group(1), 16)
            vid = int(m.group(2), 16)
            pid = int(m.group(3), 16)
            if bus != 0x0003 or vid != VID_RAZER or pid not in SUPPORTED_PIDS:
                continue

            # Prefer interface 0 (input0 / MI_00) first
            phys_m = re.search(r"HID_PHYS=(.+)", txt)
            phys = phys_m.group(1).strip() if phys_m else ""
            prio = 0 if phys.endswith("/input0") else 1
            dev_node = "/dev/" + os.path.basename(sys_path)
            if SUPPORTED_PIDS[pid][2]:
                wired.append((prio, dev_node, pid))
            else:
                wireless.append((prio, dev_node, pid))

        wired.sort(key=lambda x: x[0])
        wireless.sort(key=lambda x: x[0])
        return [(d, p) for _, d, p in (wired + wireless)]

    @staticmethod
    def _build_report_91(cmd_class, cmd_id, data_size, args=()):
        buf = bytearray(91)
        buf[0] = 0x00  # Report ID 0
        buf[1] = 0x00  # Status: New Command
        buf[2] = TX_ID
        buf[6] = data_size
        buf[7] = cmd_class
        buf[8] = cmd_id
        for i, b in enumerate(args[:80]):
            buf[9 + i] = b & 0xFF
        crc = 0
        for i in range(3, 89):
            crc ^= buf[i]
        buf[89] = crc
        return buf

    @classmethod
    def _transact_locked(cls, cmd_class, cmd_id, data_size, args=(), retries=4):
        candidates = cls._find_hidraw_candidates()
        if not candidates:
            return None, 0, 0

        req = cls._build_report_91(cmd_class, cmd_id, data_size, args)
        for dev_node, pid in candidates:
            try:
                fd = os.open(dev_node, os.O_RDWR)
            except OSError:
                continue
            try:
                for _ in range(retries):
                    send_buf = bytearray(req)
                    try:
                        fcntl.ioctl(fd, hidiocsfeature(91), send_buf, True)
                    except OSError:
                        time.sleep(0.04)
                        continue

                    time.sleep(0.075)
                    resp = bytearray(91)
                    try:
                        fcntl.ioctl(fd, hidiocgfeature(91), resp, True)
                    except OSError:
                        time.sleep(0.04)
                        continue

                    status = resp[1]
                    if resp[2] == TX_ID and resp[7] == cmd_class and resp[8] == cmd_id:
                        if status == 0x02:
                            crc = 0
                            for i in range(3, 89):
                                crc ^= resp[i]
                            if resp[89] == crc:
                                return resp, pid, 1
                        elif status == 0x04:
                            return None, pid, -1
                    time.sleep(0.05)
            finally:
                os.close(fd)
        return None, candidates[0][1], 0

    @staticmethod
    def _query_ble_status(previous=None):
        # Scan Linux power_supply & BlueZ HID entries for Pro Click V2 over Bluetooth LE
        for ps in glob.glob("/sys/class/power_supply/*"):
            model_path = os.path.join(ps, "model_name")
            cap_path = os.path.join(ps, "capacity")
            try:
                model = open(model_path, "r", encoding="utf-8", errors="ignore").read().strip() if os.path.exists(model_path) else ""
                ml = model.lower()
                if "pro click" not in ml and "pcv2" not in ml:
                    continue
                cap = int(open(cap_path, "r", encoding="utf-8").read().strip())
                return {
                    "device_name": "Razer Pro Click V2 Vertical" if "vertical" in model.lower() else "Razer Pro Click V2",
                    "connection_mode": "Bluetooth LE",
                    "product_id": 0xB71E,
                    "battery_percent": max(0, min(100, cap)),
                    "battery_raw": int(round(cap / 100.0 * 255.0)),
                    "battery_mv": 0,
                    "is_charging": False,
                    "polling_rate_hz": 125,
                    "dpi_x": previous.get("dpi_x", 1600) if previous else 1600,
                    "active_dpi_stage": previous.get("active_dpi_stage", 3) if previous else 3,
                    "dpi_stages": previous.get("dpi_stages", [400, 800, 1600, 3200, 6400]) if previous else [400, 800, 1600, 3200, 6400],
                    "idle_seconds": previous.get("idle_seconds", 60) if previous else 60,
                    "low_bat_pct": previous.get("low_bat_pct", 15) if previous else 15,
                    "firmware": "BLE",
                    "is_awake": True,
                    "is_bluetooth": True,
                    "thumb_mode": previous.get("thumb_mode", 3) if previous else 3,
                    "thumb_rev": previous.get("thumb_rev", False) if previous else False,
                    "tilt_mode": previous.get("tilt_mode", 1) if previous else 1,
                    "tilt_rev": previous.get("tilt_rev", False) if previous else False,
                }
            except Exception:
                continue
        return None

    @staticmethod
    def decode_rate(code):
        return {0x01: 1000, 0x02: 500, 0x04: 250, 0x08: 125}.get(code, 0)

    @staticmethod
    def encode_rate(hz):
        return {1000: 0x01, 500: 0x02, 250: 0x04, 125: 0x08}.get(hz, 0x04)

    @classmethod
    def set_polling_rate(cls, hz):
        with cls._lock:
            code = cls.encode_rate(hz)
            _, _, st = cls._transact_locked(0x00, 0x05, 0x01, [code])
            return st == 1

    @classmethod
    def set_dpi(cls, dpi):
        with cls._lock:
            d = max(100, min(30000, int(dpi)))
            _, _, st = cls._transact_locked(0x04, 0x05, 0x07, [0x01, (d >> 8) & 0xFF, d & 0xFF, (d >> 8) & 0xFF, d & 0xFF, 0, 0])
            return st == 1

    @classmethod
    def set_dpi_stages(cls, active_stage, stages):
        with cls._lock:
            cnt = min(5, len(stages))
            act = max(1, min(cnt, int(active_stage)))
            args = [0] * 0x26
            args[0] = 0x01
            args[1] = act
            args[2] = cnt
            for i in range(cnt):
                v = max(100, min(30000, int(stages[i])))
                off = 3 + i * 7
                args[off] = i + 1
                args[off + 1] = (v >> 8) & 0xFF
                args[off + 2] = v & 0xFF
                args[off + 3] = (v >> 8) & 0xFF
                args[off + 4] = v & 0xFF
            _, _, st = cls._transact_locked(0x04, 0x06, 0x26, args)
            ad = max(100, min(30000, int(stages[act - 1])))
            cls._transact_locked(0x04, 0x05, 0x07, [0x01, (ad >> 8) & 0xFF, ad & 0xFF, (ad >> 8) & 0xFF, ad & 0xFF, 0, 0])
            return st == 1

    @classmethod
    def set_idle_time(cls, seconds):
        with cls._lock:
            s = max(60, min(900, int(seconds)))
            _, _, st = cls._transact_locked(0x07, 0x03, 0x02, [(s >> 8) & 0xFF, s & 0xFF])
            return st == 1

    @classmethod
    def set_low_bat_threshold(cls, pct):
        with cls._lock:
            p = max(5, min(30, int(pct)))
            raw = int(round((p / 100.0) * 255.0))
            _, _, st = cls._transact_locked(0x07, 0x01, 0x01, [raw])
            return st == 1

    @classmethod
    def set_chroma(cls, mode, hex_color="#44D62C", brightness_pct=100):
        with cls._lock:
            hc = hex_color.lstrip("#")
            r, g, b = int(hc[0:2], 16), int(hc[2:4], 16), int(hc[4:6], 16)
            br = int(round(max(0, min(100, brightness_pct)) / 100.0 * 255.0))
            cls._transact_locked(0x0F, 0x04, 0x03, [0x01, 0x00, br])
            if mode == 0:
                sz, args = 0x06, [0x01, 0x00, 0x00, 0, 0, 0]
            elif mode == 1:
                sz, args = 0x06, [0x01, 0x00, 0x03, 0, 0, 0]
            elif mode == 2:
                sz, args = 0x06, [0x01, 0x00, 0x04, 0x01, 0x28, 0]
            elif mode == 3:
                sz, args = 0x09, [0x01, 0x00, 0x01, 0, 0, 0x01, r, g, b]
            else:
                sz, args = 0x09, [0x01, 0x00, 0x02, 0x01, 0, 0x01, r, g, b]
            _, _, st = cls._transact_locked(0x0F, 0x02, sz, args)
            return st == 1

    @staticmethod
    def _button_payloads(mode, rev):
        table = {
            1: ([0x0E, 0x03, 0x68, 0x00, 0x14], [0x0E, 0x03, 0x69, 0x00, 0x14]),
            2: ([0x01, 0x01, 0x0A, 0x00, 0x00], [0x01, 0x01, 0x09, 0x00, 0x00]),
            3: ([0x01, 0x01, 0x04, 0x00, 0x00], [0x01, 0x01, 0x05, 0x00, 0x00]),
            4: ([0x02, 0x02, 0x00, 0x4B, 0x00], [0x02, 0x02, 0x00, 0x4E, 0x00]),
            5: ([0x02, 0x02, 0x00, 0x4A, 0x00], [0x02, 0x02, 0x00, 0x4D, 0x00]),
            6: ([0x02, 0x02, 0x00, 0x52, 0x00], [0x02, 0x02, 0x00, 0x51, 0x00]),
            7: ([0x02, 0x02, 0x00, 0x50, 0x00], [0x02, 0x02, 0x00, 0x4F, 0x00]),
            8: ([0x0A, 0x02, 0x00, 0xEA, 0x00], [0x0A, 0x02, 0x00, 0xE9, 0x00]),
            9: ([0x0A, 0x02, 0x00, 0xB6, 0x00], [0x0A, 0x02, 0x00, 0xB5, 0x00]),
            10: ([0x02, 0x02, 0x01, 0x56, 0x00], [0x02, 0x02, 0x01, 0x57, 0x00]),
        }
        a, b = table.get(mode, table[3])
        return (b, a) if rev else (a, b)

    @classmethod
    def set_button_pair(cls, is_thumb, mode, rev):
        with cls._lock:
            btn_a, btn_b = (0x04, 0x05) if is_thumb else (0x34, 0x35)
            act_a, act_b = cls._button_payloads(mode, rev)
            ok = True
            for prof in (0x01, 0x00):
                for layer in (0x00, 0x01):
                    _, _, s1 = cls._transact_locked(0x02, 0x0C, 0x0A, [prof, btn_a, layer] + act_a + [0, 0])
                    _, _, s2 = cls._transact_locked(0x02, 0x0C, 0x0A, [prof, btn_b, layer] + act_b + [0, 0])
                    if prof == 0x01 and layer == 0x00:
                        ok = (s1 == 1 and s2 == 1)
            return ok

    @classmethod
    def get_status(cls, previous=None):
        with cls._lock:
            resp, pid, st_code = cls._transact_locked(0x07, 0x80, 0x02)
            if pid == 0:
                return cls._query_ble_status(previous)

            name, conn_mode, is_wired = SUPPORTED_PIDS[pid]
            raw = resp[10] if resp else 0
            pct = int(round(raw / 255.0 * 100.0))
            awake = (resp is not None and raw > 0) or is_wired

            if not awake:
                ble = cls._query_ble_status(previous)
                if ble:
                    return ble
                return {
                    "device_name": name,
                    "connection_mode": conn_mode,
                    "product_id": pid,
                    "battery_percent": previous.get("battery_percent", 0) if previous else 0,
                    "battery_raw": 0,
                    "battery_mv": 0,
                    "is_charging": False,
                    "polling_rate_hz": previous.get("polling_rate_hz", 250) if previous else 250,
                    "dpi_x": previous.get("dpi_x", 1600) if previous else 1600,
                    "active_dpi_stage": 3,
                    "dpi_stages": [400, 800, 1600, 3200, 6400],
                    "idle_seconds": 60,
                    "low_bat_pct": 15,
                    "firmware": previous.get("firmware", "v1.00") if previous else "v1.00",
                    "is_awake": False,
                    "is_bluetooth": False,
                    "thumb_mode": 3,
                    "thumb_rev": False,
                    "tilt_mode": 1,
                    "tilt_rev": False,
                }

            chg_r, _, _ = cls._transact_locked(0x07, 0x84, 0x02)
            mv_r, _, _ = cls._transact_locked(0x07, 0x85, 0x04)
            poll_r, _, _ = cls._transact_locked(0x00, 0x85, 0x01)
            dpi_r, _, _ = cls._transact_locked(0x04, 0x85, 0x07, [0x00])
            stg_r, _, _ = cls._transact_locked(0x04, 0x86, 0x26, [0x01])
            idle_r, _, _ = cls._transact_locked(0x07, 0x83, 0x02)
            low_r, _, _ = cls._transact_locked(0x07, 0x81, 0x01)
            fw_r, _, _ = cls._transact_locked(0x00, 0x81, 0x02)

            stages = [400, 800, 1600, 3200, 6400]
            act_stage = 3
            if stg_r:
                act_stage = stg_r[10]
                cnt = min(5, stg_r[11])
                for i in range(cnt):
                    off = 12 + i * 7
                    stages[i] = (stg_r[off + 1] << 8) | stg_r[off + 2]

            return {
                "device_name": name,
                "connection_mode": conn_mode,
                "product_id": pid,
                "battery_percent": pct,
                "battery_raw": raw,
                "battery_mv": (((mv_r[10] << 8) | mv_r[11]) * 2) if mv_r else 0,
                "is_charging": bool(chg_r and chg_r[10] != 0),
                "polling_rate_hz": cls.decode_rate(poll_r[9]) if poll_r else 250,
                "dpi_x": ((dpi_r[10] << 8) | dpi_r[11]) if dpi_r else 1600,
                "active_dpi_stage": act_stage,
                "dpi_stages": stages,
                "idle_seconds": ((idle_r[9] << 8) | idle_r[10]) if idle_r else 60,
                "low_bat_pct": int(round((low_r[9] / 255.0) * 100.0 / 5.0)) * 5 if low_r else 15,
                "firmware": f"v{fw_r[9]}.{fw_r[10]:02d}" if fw_r else "v1.00",
                "is_awake": True,
                "is_bluetooth": False,
                "thumb_mode": 3,
                "thumb_rev": False,
                "tilt_mode": 1,
                "tilt_rev": False,
            }


def run_gui():
    import tkinter as tk
    from tkinter import colorchooser, filedialog, ttk

    cfg = load_config()
    root = tk.Tk()
    root.title("Razer Pro Click V2 — Hardware Control Center (Linux)")
    root.geometry("880x708")
    root.configure(bg="#101216")
    root.resizable(False, False)

    # Load multi-size window / taskbar icons (64, 32, 16) and optional GUI background
    icon_refs = []
    bg_photo_ref = None
    script_dir = os.path.dirname(os.path.abspath(__file__))
    for icon_dir in (
        os.path.join(script_dir, "..", "assets", "icons"),
        os.path.join(script_dir, "icons"),
        os.path.expanduser("~/.local/share/openproclickv2/icons"),
    ):
        for sz in (64, 32, 16):
            p = os.path.join(icon_dir, f"icon-{sz}.png")
            if os.path.exists(p):
                try:
                    icon_refs.append(tk.PhotoImage(file=p))
                except Exception:
                    pass
        bg_p = os.path.join(icon_dir, "bg-mouse.jpg")
        if bg_photo_ref is None and os.path.exists(bg_p):
            try:
                from PIL import Image, ImageEnhance, ImageTk
                im = Image.open(bg_p).convert("RGB")
                scale = max(880 / im.width, 708 / im.height)
                nw, nh = int(im.width * scale), int(im.height * scale)
                im = im.resize((nw, nh), Image.LANCZOS)
                left = (nw - 880) // 2
                top = (nh - 708) // 2
                im = im.crop((left, top, left + 880, top + 708))
                im = ImageEnhance.Brightness(im).enhance(0.42)
                bg_photo_ref = ImageTk.PhotoImage(im)
            except Exception:
                bg_photo_ref = None
        if icon_refs:
            root.iconphoto(True, *icon_refs)
            break

    if bg_photo_ref is not None:
        bg_lbl = tk.Label(root, image=bg_photo_ref, borderwidth=0)
        bg_lbl.place(x=0, y=0, width=880, height=708)
        bg_lbl.image = bg_photo_ref

    state = {"status": None, "boost_active": False, "color": cfg["chroma_color"], "poll": cfg["desktop_polling_rate"], "stage": 3}

    def make_card(x, y, w, h):
        f = tk.Frame(root, bg="#191C22", highlightbackground="#2E333D", highlightthickness=1)
        f.place(x=x, y=y, width=w, height=h)
        return f

    # 1. HERO HEADER CARD (x=16, y=14, w=848, h=102)
    hero = make_card(16, 14, 848, 102)
    lbl_title = tk.Label(hero, text="Razer Pro Click V2", fg="#44D62C", bg="#191C22", font=("Sans", 15, "bold"), anchor="w")
    lbl_title.place(x=16, y=10, width=380, height=28)
    lbl_conn = tk.Label(hero, text="2.4GHz Wireless  •  FW v1.00", fg="#969DAA", bg="#191C22", font=("Sans", 9), anchor="w")
    lbl_conn.place(x=16, y=40, width=380, height=20)
    lbl_sub = tk.Label(hero, text="Reading telemetry...", fg="#F0F2F5", bg="#191C22", font=("Sans", 9), anchor="e")
    lbl_sub.place(x=410, y=12, width=306, height=20)
    lbl_charged = tk.Label(hero, text="Last Charged: --", fg="#969DAA", bg="#191C22", font=("Sans", 9), anchor="e")
    lbl_charged.place(x=410, y=40, width=306, height=20)
    lbl_pct = tk.Label(hero, text="--%", fg="#44D62C", bg="#191C22", font=("Sans", 22, "bold"), anchor="e")
    lbl_pct.place(x=720, y=10, width=112, height=46)
    bat_bar_bg = tk.Frame(hero, bg="#262B34")
    bat_bar_bg.place(x=16, y=74, width=816, height=12)
    bat_bar_fg = tk.Frame(bat_bar_bg, bg="#44D62C")
    bat_bar_fg.place(x=0, y=0, width=0, height=12)

    # 2A. TOP-LEFT CARD: POLLING RATE & GAME BOOST (x=16, y=128, w=418, h=226)
    c_poll = make_card(16, 128, 418, 226)
    tk.Label(c_poll, text="POLLING RATE & GAME BOOST", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold")).place(x=16, y=12)
    poll_btns = {}

    def select_poll(r):
        state["poll"] = r
        var_sync.set(False)
        for hz, b in poll_btns.items():
            b.configure(bg="#44D62C" if hz == r else "#242830", fg="#000000" if hz == r else "#F0F2F5")

    for i, hz in enumerate((125, 250, 500, 1000)):
        b = tk.Button(c_poll, text=f"{hz} Hz", command=lambda h=hz: select_poll(h), relief="flat", font=("Sans", 9, "bold"))
        b.place(x=16 + i * 98, y=36, width=92, height=32)
        poll_btns[hz] = b

    disp_hz = detect_display_refresh_hz()
    var_sync = tk.BooleanVar(value=cfg["sync_display"])
    var_boost = tk.BooleanVar(value=cfg["game_boost"])
    var_notify_on = tk.BooleanVar(value=cfg.get("notify_boost_on", True))
    var_notify_off = tk.BooleanVar(value=cfg.get("notify_boost_off", True))
    tk.Checkbutton(c_poll, text=f"Sync Desktop Rate with Display ({disp_hz} Hz -> {closest_supported_rate(disp_hz)} Hz)", variable=var_sync, fg="#F0F2F5", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=14, y=78)
    tk.Checkbutton(c_poll, text="Auto-Boost to 1000 Hz in Games (Desktop Apps Excluded)", variable=var_boost, fg="#F0F2F5", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=14, y=103)
    tk.Checkbutton(c_poll, text="Notify When Activated", variable=var_notify_on, fg="#969DAA", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=14, y=128)
    tk.Checkbutton(c_poll, text="Notify When Disabled", variable=var_notify_off, fg="#969DAA", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=212, y=128)
    lbl_boost = tk.Label(c_poll, text="Game Boost: Standby", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold"), anchor="w")
    lbl_boost.place(x=16, y=156, width=386, height=20)

    def add_custom_game():
        p = filedialog.askopenfilename(title="Select Game Executable")
        if p:
            nm = os.path.basename(p)
            if nm not in cfg["custom_games"]:
                cfg["custom_games"].append(nm)
            if nm in cfg["excluded_apps"]:
                cfg["excluded_apps"].remove(nm)

    def exclude_app():
        p = filedialog.askopenfilename(title="Select Desktop App to Exclude from Game Boost")
        if p:
            nm = os.path.basename(p)
            if nm not in cfg["excluded_apps"]:
                cfg["excluded_apps"].append(nm)
            if nm in cfg["custom_games"]:
                cfg["custom_games"].remove(nm)

    def reset_game_lists():
        cfg["custom_games"] = []
        cfg["excluded_apps"] = []

    tk.Button(c_poll, text="+ Add Game", command=add_custom_game, bg="#282D37", fg="#F0F2F5", relief="flat", font=("Sans", 8, "bold")).place(x=16, y=184, width=124, height=28)
    tk.Button(c_poll, text="Exclude App", command=exclude_app, bg="#282D37", fg="#F0F2F5", relief="flat", font=("Sans", 8, "bold")).place(x=147, y=184, width=124, height=28)
    tk.Button(c_poll, text="Reset Lists", command=reset_game_lists, bg="#282D37", fg="#F0F2F5", relief="flat", font=("Sans", 8, "bold")).place(x=278, y=184, width=124, height=28)

    # 2B. TOP-RIGHT CARD: DPI SENSITIVITY & 5 STAGES (x=446, y=128, w=418, h=226)
    c_dpi = make_card(446, 128, 418, 226)
    tk.Label(c_dpi, text="DPI SENSITIVITY & ONBOARD STAGES", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold")).place(x=16, y=12)
    tk.Label(c_dpi, text="Active Sensitivity (100 – 30,000 DPI):", fg="#969DAA", bg="#191C22").place(x=16, y=42)
    var_dpi = tk.IntVar(value=1600)
    tk.Entry(c_dpi, textvariable=var_dpi, bg="#242830", fg="#F0F2F5", justify="center", relief="flat").place(x=312, y=39, width=90, height=26)
    tk.Scale(c_dpi, from_=100, to=30000, resolution=50, orient="horizontal", variable=var_dpi, showvalue=False, bg="#191C22", fg="#F0F2F5", troughcolor="#242830", highlightthickness=0).place(x=16, y=76, width=386)
    tk.Label(c_dpi, text="Onboard Hardware Stages (click stage to activate):", fg="#969DAA", bg="#191C22", font=("Sans", 9)).place(x=16, y=114)

    stage_btns = []
    stage_vars = [tk.IntVar(value=v) for v in (400, 800, 1600, 3200, 6400)]

    def select_stage(idx_one):
        state["stage"] = idx_one
        var_dpi.set(stage_vars[idx_one - 1].get())
        for j, sb in enumerate(stage_btns):
            sb.configure(bg="#44D62C" if (j + 1) == idx_one else "#242830", fg="#000000" if (j + 1) == idx_one else "#969DAA")

    for i in range(5):
        sb = tk.Button(c_dpi, text=f"Stage {i + 1}", command=lambda k=i + 1: select_stage(k), relief="flat", font=("Sans", 8, "bold"))
        sb.place(x=16 + i * 78, y=140, width=74, height=28)
        stage_btns.append(sb)
        tk.Entry(c_dpi, textvariable=stage_vars[i], bg="#242830", fg="#F0F2F5", justify="center", relief="flat").place(x=16 + i * 78, y=176, width=74, height=28)
    select_stage(3)

    # 3. MIDDLE FULL-WIDTH CARD: 2-COLUMN BUTTON REMAPPING (x=16, y=366, w=848, h=106)
    c_btn = make_card(16, 366, 848, 106)
    tk.Label(c_btn, text="ONBOARD HARDWARE BUTTON REMAPPING (STORED IN MOUSE FLASH)", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold")).place(x=16, y=12)
    tk.Label(c_btn, text="Thumb Side Buttons (Buttons 4 & 5)", fg="#F0F2F5", bg="#191C22").place(x=16, y=38)
    var_thumb_rev = tk.BooleanVar(value=False)
    tk.Checkbutton(c_btn, text="Reverse", variable=var_thumb_rev, fg="#969DAA", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=330, y=36)
    cmb_thumb = ttk.Combobox(c_btn, values=BUTTON_LABELS, state="readonly")
    cmb_thumb.current(2)
    cmb_thumb.place(x=16, y=62, width=392, height=28)

    tk.Label(c_btn, text="Scroll Wheel Tilt (Left & Right Tilt)", fg="#F0F2F5", bg="#191C22").place(x=440, y=38)
    var_tilt_rev = tk.BooleanVar(value=False)
    tk.Checkbutton(c_btn, text="Reverse", variable=var_tilt_rev, fg="#969DAA", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=754, y=36)
    cmb_tilt = ttk.Combobox(c_btn, values=BUTTON_LABELS, state="readonly")
    cmb_tilt.current(0)
    cmb_tilt.place(x=440, y=62, width=392, height=28)

    # 4A. BOTTOM-LEFT CARD: CHROMA UNDERGLOW LIGHTING (x=16, y=484, w=418, h=158)
    c_rgb = make_card(16, 484, 418, 158)
    tk.Label(c_rgb, text="CHROMA UNDERGLOW LIGHTING", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold")).place(x=16, y=12)
    tk.Label(c_rgb, text="Effect:", fg="#969DAA", bg="#191C22").place(x=16, y=42)
    cmb_rgb = ttk.Combobox(c_rgb, values=["Off (Battery Saver)", "Spectrum Cycling", "Wave", "Static Color", "Breathing Color"], state="readonly")
    cmb_rgb.current(cfg["chroma_effect"])
    cmb_rgb.place(x=76, y=39, width=232, height=28)

    btn_col = tk.Button(c_rgb, text="Color", bg=state["color"], relief="flat")

    def pick_col():
        c = colorchooser.askcolor(color=state["color"])[1]
        if c:
            state["color"] = c
            btn_col.configure(bg=c)

    btn_col.configure(command=pick_col)
    btn_col.place(x=316, y=39, width=86, height=28)

    tk.Label(c_rgb, text="Brightness:", fg="#969DAA", bg="#191C22").place(x=16, y=82)
    var_bright = tk.IntVar(value=cfg["chroma_brightness"])
    tk.Scale(c_rgb, from_=0, to=100, orient="horizontal", variable=var_bright, bg="#191C22", fg="#F0F2F5", troughcolor="#242830", highlightthickness=0).place(x=96, y=68, width=306)

    var_low_red = tk.BooleanVar(value=cfg["low_bat_red_rgb"])
    tk.Checkbutton(c_rgb, text="Red RGB Alert When Below Low-Battery Threshold", variable=var_low_red, fg="#F0F2F5", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=14, y=118)

    # 4B. BOTTOM-RIGHT CARD: POWER SAVING & AUTOSTART (x=446, y=484, w=418, h=158)
    c_pwr = make_card(446, 484, 418, 158)
    tk.Label(c_pwr, text="POWER SAVING & STARTUP", fg="#44D62C", bg="#191C22", font=("Sans", 9, "bold")).place(x=16, y=12)
    tk.Label(c_pwr, text="Idle Sleep:", fg="#969DAA", bg="#191C22").place(x=16, y=42)
    cmb_idle = ttk.Combobox(c_pwr, values=["1 min", "2 min", "3 min", "5 min", "10 min", "15 min"], state="readonly")
    cmb_idle.current(0)
    cmb_idle.place(x=92, y=39, width=104, height=28)

    tk.Label(c_pwr, text="Low Bat:", fg="#969DAA", bg="#191C22").place(x=214, y=42)
    cmb_low = ttk.Combobox(c_pwr, values=["5%", "10%", "15%", "20%", "25%", "30%"], state="readonly")
    cmb_low.current(2)
    cmb_low.place(x=284, y=39, width=118, height=28)

    tk.Label(c_pwr, text="Telemetry Poll:", fg="#969DAA", bg="#191C22").place(x=16, y=82)
    cmb_ref = ttk.Combobox(c_pwr, values=["Every 10 Seconds", "Every 30 Seconds", "Every 1 Minute", "Every 5 Minutes"], state="readonly")
    cmb_ref.current(1)
    cmb_ref.place(x=122, y=79, width=280, height=28)

    var_autostart = tk.BooleanVar(value=os.path.exists(AUTOSTART_DESKTOP))
    tk.Checkbutton(c_pwr, text="Start Automatically on Login (~/.config/autostart)", variable=var_autostart, fg="#F0F2F5", bg="#191C22", selectcolor="#242830", activebackground="#191C22").place(x=14, y=118)

    # 5. BOTTOM ACTION BAR (y=656)
    lbl_apply = tk.Label(root, text="Synced with mouse", fg="#969DAA", bg="#101216", anchor="w")
    lbl_apply.place(x=132, y=662, width=465, height=24)

    def refresh_ui():
        st = RazerLinuxHid.get_status(state["status"])
        state["status"] = st
        lbl_charged.configure(text=f"Last Charged: {cfg['last_charged_time'] or 'Not recorded yet'}")
        if not st:
            lbl_title.configure(text="Razer Pro Click V2 (Disconnected)")
            lbl_conn.configure(text="Connect via 2.4GHz receiver, USB-C cable, or Bluetooth LE")
            lbl_sub.configure(text="Device not found")
            lbl_pct.configure(text="--%")
            bat_bar_fg.place(x=0, y=0, width=0, height=12)
            return
        if st["is_charging"]:
            cfg["last_charged_time"] = datetime.datetime.now().strftime("%Y-%m-%d %H:%M")
            save_config(cfg)
            lbl_charged.configure(text=f"Last Charged: {cfg['last_charged_time']}")
        pct = st["battery_percent"]
        lbl_title.configure(text=st["device_name"])
        lbl_conn.configure(text=f"{st['connection_mode']}  •  FW {st['firmware']}")
        lbl_pct.configure(text=f"{pct}%")
        mv_txt = f"  •  {st['battery_mv'] / 1000.0:.2f} V ({st['battery_mv']} mV)" if st.get("battery_mv", 0) > 0 else ""
        lbl_sub.configure(text=f"{'Charging' if st['is_charging'] else 'Discharging'}{mv_txt}  •  Raw {st['battery_raw']}/255")
        bat_bar_fg.place(x=0, y=0, width=int(round(816 * max(0, min(100, pct)) / 100.0)), height=12)
        var_dpi.set(st["dpi_x"])
        for i, v in enumerate(st["dpi_stages"][:5]):
            stage_vars[i].set(v)
        select_stage(st["active_dpi_stage"])
        select_poll(st["polling_rate_hz"])

    def apply_all():
        rate = closest_supported_rate(detect_display_refresh_hz()) if var_sync.get() else state["poll"]
        cfg["desktop_polling_rate"] = rate
        cfg["sync_display"] = var_sync.get()
        cfg["game_boost"] = var_boost.get()
        cfg["notify_boost_on"] = var_notify_on.get()
        cfg["notify_boost_off"] = var_notify_off.get()
        cfg["chroma_effect"] = cmb_rgb.current()
        cfg["chroma_color"] = state["color"]
        cfg["chroma_brightness"] = var_bright.get()
        cfg["low_bat_red_rgb"] = var_low_red.get()
        cfg["refresh_seconds"] = [10, 30, 60, 300][max(0, cmb_ref.current())]
        save_config(cfg)

        if var_autostart.get():
            os.makedirs(os.path.dirname(AUTOSTART_DESKTOP), exist_ok=True)
            with open(AUTOSTART_DESKTOP, "w", encoding="utf-8") as f:
                f.write(f"[Desktop Entry]\nType=Application\nName=OpenProClickV2\nExec={os.path.abspath(__file__)} --gui\n")
        elif os.path.exists(AUTOSTART_DESKTOP):
            os.remove(AUTOSTART_DESKTOP)

        RazerLinuxHid.set_polling_rate(rate)
        RazerLinuxHid.set_dpi_stages(state["stage"], [v.get() for v in stage_vars])
        RazerLinuxHid.set_dpi(var_dpi.get())
        RazerLinuxHid.set_button_pair(True, cmb_thumb.current() + 1, var_thumb_rev.get())
        RazerLinuxHid.set_button_pair(False, cmb_tilt.current() + 1, var_tilt_rev.get())
        mins = [1, 2, 3, 5, 10, 15][max(0, cmb_idle.current())]
        pcts = [5, 10, 15, 20, 25, 30][max(0, cmb_low.current())]
        RazerLinuxHid.set_idle_time(mins * 60)
        RazerLinuxHid.set_low_bat_threshold(pcts)
        RazerLinuxHid.set_chroma(cmb_rgb.current(), state["color"], var_bright.get())
        refresh_ui()
        if state["status"] and state["status"]["is_bluetooth"]:
            lbl_apply.configure(text="Preferences saved (use 2.4GHz or USB-C to write hardware settings)", fg="#FFC332")
        else:
            lbl_apply.configure(text="All settings applied and saved", fg="#44D62C")

    def load_defaults():
        select_poll(250)
        var_sync.set(False)
        var_boost.set(True)
        var_notify_on.set(True)
        var_notify_off.set(True)
        for i, v in enumerate((400, 800, 1600, 3200, 6400)):
            stage_vars[i].set(v)
        select_stage(3)
        var_dpi.set(1600)
        cmb_thumb.current(2)
        var_thumb_rev.set(False)
        cmb_tilt.current(0)
        var_tilt_rev.set(False)
        cmb_idle.current(0)
        cmb_low.current(2)
        cmb_rgb.current(1)
        state["color"] = "#44D62C"
        btn_col.configure(bg="#44D62C")
        var_bright.set(100)
        var_low_red.set(True)
        lbl_apply.configure(text="Defaults loaded — click Apply Changes to write to mouse", fg="#FFC332")

    tk.Button(root, text="Refresh", command=refresh_ui, bg="#282D37", fg="#F0F2F5", relief="flat", font=("Sans", 9, "bold")).place(x=16, y=656, width=104, height=36)
    tk.Button(root, text="Defaults", command=load_defaults, bg="#282D37", fg="#F0F2F5", relief="flat", font=("Sans", 9, "bold")).place(x=610, y=656, width=114, height=36)
    tk.Button(root, text="Apply Changes", command=apply_all, bg="#44D62C", fg="#000000", font=("Sans", 9, "bold"), relief="flat").place(x=732, y=656, width=132, height=36)

    def send_boost_notify(activated, game_name=""):
        if activated and not cfg.get("notify_boost_on", True):
            return
        if not activated and not cfg.get("notify_boost_off", True):
            return
        title = "Game Boost ON • 1000 Hz" if activated else f"Game Boost OFF • {cfg['desktop_polling_rate']} Hz"
        body = f"Active game: {game_name}" if activated else "Restored desktop polling rate"
        try:
            subprocess.Popen(["notify-send", "-t", "2500", title, body], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        except Exception:
            pass

    def periodic_tick():
        if cfg["game_boost"]:
            g = detect_active_linux_game(cfg.get("custom_games", []), cfg.get("excluded_apps", []))
            if g and not state["boost_active"]:
                state["boost_active"] = True
                RazerLinuxHid.set_polling_rate(1000)
                lbl_boost.configure(text=f"Game Boost: ACTIVE (1000 Hz — {g})", fg="#E65AFF")
                send_boost_notify(True, g)
            elif not g and state["boost_active"]:
                state["boost_active"] = False
                RazerLinuxHid.set_polling_rate(cfg["desktop_polling_rate"])
                lbl_boost.configure(text=f"Game Boost: Standby ({cfg['desktop_polling_rate']} Hz -> 1000 Hz)", fg="#44D62C")
                send_boost_notify(False)
        refresh_ui()
        root.after(max(5, int(cfg["refresh_seconds"])) * 1000, periodic_tick)

    select_poll(cfg["desktop_polling_rate"])
    periodic_tick()
    root.mainloop()


def main():
    parser = argparse.ArgumentParser(description="OpenProClickV2 Hardware Controller for Linux")
    parser.add_argument("--gui", action="store_true", help="Open the Control Center GUI")
    parser.add_argument("--status", action="store_true", help="Print live JSON telemetry")
    parser.add_argument("--poll", type=int, choices=[125, 250, 500, 1000], help="Set polling rate (Hz)")
    parser.add_argument("--dpi", type=int, help="Set active DPI (100-30000)")
    parser.add_argument("--sleep", type=int, help="Set idle sleep timeout in minutes (1-15)")
    args = parser.parse_args()

    if args.poll:
        RazerLinuxHid.set_polling_rate(args.poll)
    if args.dpi:
        RazerLinuxHid.set_dpi(args.dpi)
    if args.sleep:
        RazerLinuxHid.set_idle_time(args.sleep * 60)
    if args.status:
        print(json.dumps(RazerLinuxHid.get_status(), indent=2))
        return
    if args.poll or args.dpi or args.sleep:
        return

    run_gui()


if __name__ == "__main__":
    main()
