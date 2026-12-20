#!/usr/bin/env python3
"""OpenProClickV2 for Linux (x86_64 & ARM64) — Standalone HID + BLE Control Center & CLI."""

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

VID_RAZER, TX_ID = 0x1532, 0x1F
SUPPORTED_PIDS = {
    0x00D0: ("Razer Pro Click V2", "Wired USB-C", True),
    0x00D1: ("Razer Pro Click V2", "2.4GHz Wireless", False),
    0x00C7: ("Razer Pro Click V2 Vertical", "Wired USB-C", True),
    0x00C8: ("Razer Pro Click V2 Vertical", "2.4GHz Wireless", False),
}
BUTTON_LABELS = [
    "Horizontal: Scroll Left / Right", "Vertical: Scroll Down / Up",
    "Browser: Back / Forward (Default)", "Keyboard: Page Up / Page Down",
    "Keyboard: Home / End", "Keyboard: Arrow Up / Arrow Down",
    "Keyboard: Arrow Left / Arrow Right", "Media: Volume Down / Volume Up",
    "Media: Previous / Next Track", "Browser: Zoom Out / Zoom In (Ctrl - / +)",
]
BUTTON_PAYLOADS = [
    ([0x0E, 0x03, 0x68, 0, 0x14], [0x0E, 0x03, 0x69, 0, 0x14]),
    ([0x01, 0x01, 0x0A, 0, 0], [0x01, 0x01, 0x09, 0, 0]),
    ([0x01, 0x01, 0x04, 0, 0], [0x01, 0x01, 0x05, 0, 0]),
    ([0x02, 0x02, 0, 0x4B, 0], [0x02, 0x02, 0, 0x4E, 0]),
    ([0x02, 0x02, 0, 0x4A, 0], [0x02, 0x02, 0, 0x4D, 0]),
    ([0x02, 0x02, 0, 0x52, 0], [0x02, 0x02, 0, 0x51, 0]),
    ([0x02, 0x02, 0, 0x50, 0], [0x02, 0x02, 0, 0x4F, 0]),
    ([0x0A, 0x02, 0, 0xEA, 0], [0x0A, 0x02, 0, 0xE9, 0]),
    ([0x0A, 0x02, 0, 0xB6, 0], [0x0A, 0x02, 0, 0xB5, 0]),
    ([0x02, 0x02, 0x01, 0x56, 0], [0x02, 0x02, 0x01, 0x57, 0]),
]
CONFIG_PATH = os.path.expanduser("~/.config/openproclickv2/config.json")
AUTOSTART_DESKTOP = os.path.expanduser("~/.config/autostart/openproclickv2.desktop")
DEFAULT_STAGES = [400, 800, 1600, 3200, 6400]


def _ioc(nr, size):
    return (3 << 30) | (size << 16) | (ord("H") << 8) | nr


def load_config():
    cfg = {
        "desktop_polling_rate": 250, "sync_display": False, "manual_game_boost": False, "game_boost": True,
        "notify_boost_on": True, "notify_boost_off": True, "refresh_seconds": 30,
        "chroma_effect": 1, "chroma_color": "#44D62C", "chroma_brightness": 100,
        "low_bat_red_rgb": True, "last_charged_time": "", "custom_games": [], "excluded_apps": [],
    }
    try:
        if os.path.exists(CONFIG_PATH):
            with open(CONFIG_PATH, "r", encoding="utf-8") as f:
                cfg.update(json.load(f))
    except Exception:
        pass
    return cfg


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


def closest_supported_rate(hz):
    return next((r for r in (125, 250, 500, 1000) if r >= hz), 1000)


def detect_active_linux_game(custom_games, excluded_apps=()):
    try:
        win_id = subprocess.check_output(["xdotool", "getactivewindow"], stderr=subprocess.DEVNULL, text=True, timeout=0.6).strip()
        pid = subprocess.check_output(["xdotool", "getwindowpid", win_id], stderr=subprocess.DEVNULL, text=True, timeout=0.6).strip()
        exe = os.path.realpath(f"/proc/{pid}/exe")
        name, lower_name, lower_exe = os.path.basename(exe), os.path.basename(exe).lower(), exe.lower()
        if any(ex.lower() == lower_name for ex in excluded_apps):
            return None
        if any(cg.lower() == lower_name for cg in custom_games):
            return name
        wm = subprocess.check_output(["xprop", "-id", win_id, "_NET_WM_STATE"], stderr=subprocess.DEVNULL, text=True, timeout=0.6)
        if "_NET_WM_STATE_FULLSCREEN" in wm and any(m in lower_exe for m in ("/steamapps/common/", "/heroic/", "/lutris/", "/games/", "wine-preloader", "wine64-preloader")):
            return name
    except Exception:
        pass
    return None


def _make_status(previous=None, **overrides):
    p = previous or {}
    st = {
        "device_name": "Razer Pro Click V2", "connection_mode": "2.4GHz Wireless", "product_id": 0x00D1,
        "battery_percent": p.get("battery_percent", 0), "battery_raw": 0, "battery_mv": 0, "is_charging": False,
        "polling_rate_hz": p.get("polling_rate_hz", 250), "dpi_x": p.get("dpi_x", 1600),
        "active_dpi_stage": p.get("active_dpi_stage", 3), "dpi_stages": list(p.get("dpi_stages", DEFAULT_STAGES)),
        "idle_seconds": p.get("idle_seconds", 60), "low_bat_pct": p.get("low_bat_pct", 15),
        "firmware": p.get("firmware", "v1.00"), "is_awake": False, "is_bluetooth": False,
        "thumb_mode": p.get("thumb_mode", 3), "thumb_rev": p.get("thumb_rev", False),
        "tilt_mode": p.get("tilt_mode", 1), "tilt_rev": p.get("tilt_rev", False),
    }
    st.update(overrides)
    return st


class RazerLinuxHid:
    _lock = threading.Lock()
    _stalled_wired_until = {}
    permission_denied = False

    @classmethod
    def _find_hidraw_candidates(cls):
        wired, wireless = [], []
        now = time.monotonic()
        for sys_path in sorted(glob.glob("/sys/class/hidraw/hidraw*")):
            uf = os.path.join(sys_path, "device", "uevent")
            try:
                with open(uf, "r", encoding="utf-8", errors="ignore") as f:
                    txt = f.read()
            except Exception:
                continue
            m = re.search(r"HID_ID=([0-9A-Fa-f]{4}):0*([0-9A-Fa-f]{4}):0*([0-9A-Fa-f]{4})", txt)
            if not m:
                continue
            bus, vid, pid = int(m.group(1), 16), int(m.group(2), 16), int(m.group(3), 16)
            if bus != 0x0003 or vid != VID_RAZER or pid not in SUPPORTED_PIDS:
                continue
            dev_node = "/dev/" + os.path.basename(sys_path)
            if SUPPORTED_PIDS[pid][2] and now < cls._stalled_wired_until.get(dev_node, 0):
                continue
            pm = re.search(r"HID_PHYS=(.+)", txt)
            prio = 0 if (pm and pm.group(1).strip().endswith("/input0")) else 1
            (wired if SUPPORTED_PIDS[pid][2] else wireless).append((prio, dev_node, pid))
        wired.sort(key=lambda x: x[0])
        wireless.sort(key=lambda x: x[0])
        return [(d, p) for _, d, p in (wireless + wired)]

    @classmethod
    def _transact_locked(cls, cmd_class, cmd_id, data_size, args=(), retries=3):
        cands = cls._find_hidraw_candidates()
        if not cands:
            return None, 0, 0
        req = bytearray(91)
        req[2], req[6], req[7], req[8] = TX_ID, data_size, cmd_class, cmd_id
        for i, b in enumerate(args[:80]):
            req[9 + i] = b & 0xFF
        crc = 0
        for b in req[3:89]:
            crc ^= b
        req[89] = crc

        wl_idle = None
        cls.permission_denied = False
        has_wired = any(SUPPORTED_PIDS[p][2] for _, p in cands)
        for dev_node, pid in cands:
            is_wired = SUPPORTED_PIDS[pid][2]
            try:
                fd = os.open(dev_node, os.O_RDWR)
            except PermissionError:
                cls.permission_denied = True
                continue
            except OSError:
                continue
            ok_this = False
            try:
                tries = 1 if is_wired else retries
                for _ in range(tries):
                    t0 = time.monotonic()
                    try:
                        fcntl.ioctl(fd, _ioc(0x06, 91), bytearray(req), True)
                        time.sleep(0.065)
                        resp = bytearray(91)
                        fcntl.ioctl(fd, _ioc(0x07, 91), resp, True)
                    except OSError:
                        if time.monotonic() - t0 >= 0.4 or is_wired:
                            break
                        time.sleep(0.035)
                        continue
                    if resp[2] == TX_ID and resp[7] == cmd_class and resp[8] == cmd_id:
                        if resp[1] == 0x02:
                            rcrc = 0
                            for b in resp[3:89]:
                                rcrc ^= b
                            if resp[89] == rcrc:
                                ok_this = True
                                if not is_wired and has_wired and cmd_class == 0x07 and cmd_id == 0x80 and resp[10] == 0:
                                    wl_idle = (resp, pid, 1)
                                    break
                                return resp, pid, 1
                        elif resp[1] == 0x04:
                            return None, pid, -1
                    time.sleep(0.045)
            finally:
                os.close(fd)
            if is_wired and not ok_this:
                cls._stalled_wired_until[dev_node] = time.monotonic() + 30.0
        if wl_idle:
            return wl_idle
        return None, cands[0][1], 0

    @classmethod
    def _send(cls, cmd_class, cmd_id, data_size, args=()):
        with cls._lock:
            return cls._transact_locked(cmd_class, cmd_id, data_size, args)[2] == 1

    @staticmethod
    def _query_ble_status(previous=None):
        for ps in glob.glob("/sys/class/power_supply/*"):
            mp, cp = os.path.join(ps, "model_name"), os.path.join(ps, "capacity")
            try:
                if not (os.path.exists(mp) and os.path.exists(cp)):
                    continue
                with open(mp, "r", encoding="utf-8", errors="ignore") as f:
                    model = f.read().strip()
                ml = model.lower()
                if "pro click" not in ml and "pcv2" not in ml:
                    continue
                with open(cp, "r", encoding="utf-8") as f:
                    cap = max(0, min(100, int(f.read().strip())))
                return _make_status(
                    previous, device_name="Razer Pro Click V2 Vertical" if "vertical" in ml else "Razer Pro Click V2",
                    connection_mode="Bluetooth LE", product_id=0xB71E, battery_percent=cap,
                    battery_raw=int(round(cap * 2.55)), polling_rate_hz=125, firmware="BLE", is_awake=True, is_bluetooth=True,
                )
            except Exception:
                continue
        return None

    @staticmethod
    def decode_rate(code): return {0x01: 1000, 0x02: 500, 0x04: 250, 0x08: 125}.get(code, 0)
    @staticmethod
    def encode_rate(hz): return {1000: 0x01, 500: 0x02, 250: 0x04, 125: 0x08}.get(hz, 0x04)

    @classmethod
    def set_polling_rate(cls, hz): return cls._send(0x00, 0x05, 0x01, [cls.encode_rate(hz)])
    @classmethod
    def set_dpi(cls, dpi):
        d = max(100, min(30000, int(dpi)))
        return cls._send(0x04, 0x05, 0x07, [0x01, d >> 8, d & 0xFF, d >> 8, d & 0xFF, 0, 0])
    @classmethod
    def set_idle_time(cls, sec):
        s = max(60, min(900, int(sec)))
        return cls._send(0x07, 0x03, 0x02, [s >> 8, s & 0xFF])
    @classmethod
    def set_low_bat_threshold(cls, pct):
        return cls._send(0x07, 0x01, 0x01, [int(round(max(5, min(30, int(pct))) * 2.55))])

    @classmethod
    def set_dpi_stages(cls, active_stage, stages):
        with cls._lock:
            cnt = min(5, len(stages))
            act = max(1, min(cnt, int(active_stage)))
            args = [0] * 0x26
            args[0], args[1], args[2] = 0x01, act, cnt
            for i in range(cnt):
                v, off = max(100, min(30000, int(stages[i]))), 3 + i * 7
                args[off:off + 5] = [i + 1, v >> 8, v & 0xFF, v >> 8, v & 0xFF]
            ok = cls._transact_locked(0x04, 0x06, 0x26, args)[2] == 1
            ad = max(100, min(30000, int(stages[act - 1])))
            cls._transact_locked(0x04, 0x05, 0x07, [0x01, ad >> 8, ad & 0xFF, ad >> 8, ad & 0xFF, 0, 0])
            return ok

    @classmethod
    def set_chroma(cls, mode, hex_color="#44D62C", brightness_pct=100):
        with cls._lock:
            hc = hex_color.lstrip("#")
            r, g, b = int(hc[0:2], 16), int(hc[2:4], 16), int(hc[4:6], 16)
            cls._transact_locked(0x0F, 0x04, 0x03, [0x01, 0x00, int(round(max(0, min(100, brightness_pct)) * 2.55))])
            args = {0: [1, 0, 0, 0, 0, 0], 1: [1, 0, 3, 0, 0, 0], 2: [1, 0, 4, 1, 0x28, 0], 3: [1, 0, 1, 0, 0, 1, r, g, b]}.get(mode, [1, 0, 2, 1, 0, 1, r, g, b])
            return cls._transact_locked(0x0F, 0x02, len(args), args)[2] == 1

    @classmethod
    def set_button_pair(cls, is_thumb, mode, rev):
        a, b = BUTTON_PAYLOADS[mode - 1 if 1 <= mode <= len(BUTTON_PAYLOADS) else 2]
        act_a, act_b = (b, a) if rev else (a, b)
        btn_a, btn_b = (0x04, 0x05) if is_thumb else (0x34, 0x35)
        with cls._lock:
            ok = True
            for prof in (0x01, 0x00):
                for layer in (0x00, 0x01):
                    s1 = cls._transact_locked(0x02, 0x0C, 0x0A, [prof, btn_a, layer] + act_a + [0, 0])[2]
                    s2 = cls._transact_locked(0x02, 0x0C, 0x0A, [prof, btn_b, layer] + act_b + [0, 0])[2]
                    if prof == 0x01 and layer == 0x00:
                        ok = (s1 == 1 and s2 == 1)
            return ok

    @classmethod
    def get_status(cls, previous=None):
        with cls._lock:
            resp, pid, _ = cls._transact_locked(0x07, 0x80, 0x02)
            if pid == 0:
                return cls._query_ble_status(previous)
            name, conn_mode, is_wired = SUPPORTED_PIDS[pid]
            raw = resp[10] if resp else 0
            awake = (resp is not None) and (raw > 0 or is_wired)
            if not awake:
                return cls._query_ble_status(previous) or _make_status(previous, device_name=name, connection_mode=conn_mode, product_id=pid)

            chg_r = cls._transact_locked(0x07, 0x84, 0x02)[0]
            mv_r = cls._transact_locked(0x07, 0x85, 0x04)[0]
            poll_r = cls._transact_locked(0x00, 0x85, 0x01)[0]
            dpi_r = cls._transact_locked(0x04, 0x85, 0x07, [0x00])[0]
            stg_r = cls._transact_locked(0x04, 0x86, 0x26, [0x01])[0]
            idle_r = cls._transact_locked(0x07, 0x83, 0x02)[0]
            low_r = cls._transact_locked(0x07, 0x81, 0x01)[0]
            fw_r = cls._transact_locked(0x00, 0x81, 0x02)[0]

            stages, act_stage = list(DEFAULT_STAGES), 3
            if stg_r:
                act_stage = stg_r[10]
                for i in range(min(5, stg_r[11])):
                    off = 12 + i * 7
                    stages[i] = (stg_r[off + 1] << 8) | stg_r[off + 2]

            return _make_status(
                previous, device_name=name, connection_mode=conn_mode, product_id=pid,
                battery_percent=int(round(raw / 2.55)), battery_raw=raw,
                battery_mv=(((mv_r[10] << 8) | mv_r[11]) * 2) if mv_r else 0,
                is_charging=bool(chg_r and chg_r[10] != 0),
                polling_rate_hz=cls.decode_rate(poll_r[9]) if poll_r else 250,
                dpi_x=((dpi_r[10] << 8) | dpi_r[11]) if dpi_r else 1600,
                active_dpi_stage=act_stage, dpi_stages=stages,
                idle_seconds=((idle_r[9] << 8) | idle_r[10]) if idle_r else 60,
                low_bat_pct=int(round(low_r[9] / 2.55 / 5.0)) * 5 if low_r else 15,
                firmware=f"v{fw_r[9]}.{fw_r[10]:02d}" if fw_r else "v1.00", is_awake=True,
            )


def run_gui():
    try:
        import tkinter as tk
        from tkinter import colorchooser, filedialog, ttk
    except ImportError:
        print("Error: Python Tkinter GUI module is not installed.\nInstall it with one of:\n  Ubuntu/Debian: sudo apt install python3-tk\n  Fedora:        sudo dnf install python3-tkinter\n  Arch Linux:    sudo pacman -S tk")
        return

    cfg = load_config()
    root = tk.Tk()
    root.title("OpenProClickV2")
    root.geometry("860x696")
    root.configure(bg="#141517")
    root.resizable(False, False)

    style = ttk.Style(root)
    try:
        style.theme_use("clam")
        style.configure("TCombobox", fieldbackground="#23262B", background="#23262B", foreground="#ECEEF2", bordercolor="#31353C", arrowcolor="#8E95A0")
        style.map("TCombobox", fieldbackground=[("readonly", "#23262B")], foreground=[("readonly", "#ECEEF2")], selectbackground=[("readonly", "#23262B")], selectforeground=[("readonly", "#ECEEF2")])
    except Exception:
        pass

    icon_refs, header_icon, script_dir = [], None, os.path.dirname(os.path.abspath(__file__))
    for d in (os.path.join(script_dir, "..", "assets", "icons"), os.path.join(script_dir, "icons"), os.path.expanduser("~/.local/share/openproclickv2/icons"), "/usr/share/openproclickv2/icons"):
        for sz in (64, 32, 16):
            p = os.path.join(d, f"icon-{sz}.png")
            if os.path.exists(p):
                try:
                    icon_refs.append(tk.PhotoImage(file=p))
                except Exception:
                    pass
        p40 = os.path.join(d, "icon-32.png")
        if os.path.exists(p40) and header_icon is None:
            try:
                header_icon = tk.PhotoImage(file=p40)
            except Exception:
                pass
        if icon_refs:
            root.iconphoto(True, *icon_refs)
            break

    state = {"status": None, "boost_active": False, "color": cfg["chroma_color"], "poll": cfg["desktop_polling_rate"], "stage": 3}

    def card(x, y, w, h):
        f = tk.Frame(root, bg="#1B1D20", highlightbackground="#272A2F", highlightthickness=1)
        f.place(x=x, y=y, width=w, height=h)
        return f

    def div(p, x, y, w, h):
        tk.Frame(p, bg="#25282E").place(x=x, y=y, width=w, height=h)

    def lbl(p, text, x, y, w=None, h=None, fg="#8E95A0", bg="#1B1D20", font=("Sans", 9), anchor="w"):
        wgt = tk.Label(p, text=text, fg=fg, bg=bg, font=font, anchor=anchor)
        kw = {"x": x, "y": y}
        if w: kw["width"] = w
        if h: kw["height"] = h
        wgt.place(**kw)
        return wgt

    def chk(p, text, var, x, y, fg="#ECEEF2"):
        w = tk.Checkbutton(p, text=text, variable=var, fg=fg, bg="#1B1D20", selectcolor="#23262B", activebackground="#1B1D20", activeforeground=fg, highlightthickness=0, bd=0, font=("Sans", 9))
        w.place(x=x, y=y)
        return w

    def btn(p, text, cmd, x, y, w, h, bg="#23262B", fg="#ECEEF2", font=("Sans", 9)):
        b = tk.Button(p, text=text, command=cmd, bg=bg, fg=fg, activebackground=bg, activeforeground=fg, relief="flat", bd=0, highlightbackground="#31353C", highlightthickness=1, font=font, cursor="hand2")
        b.place(x=x, y=y, width=w, height=h)
        return b

    def cmb(p, values, idx, x, y, w):
        c = ttk.Combobox(p, values=values, state="readonly")
        c.current(idx)
        c.place(x=x, y=y, width=w, height=28)
        return c

    # 1. HEADER
    hero = card(20, 18, 820, 88)
    hx = 18
    if header_icon is not None:
        tk.Label(hero, image=header_icon, bg="#1B1D20").place(x=18, y=18, width=36, height=36)
        hx = 66
    lbl_title = lbl(hero, "Razer Pro Click V2", hx, 14, 236, 24, "#ECEEF2", font=("Sans", 13, "bold"))
    lbl_conn = lbl(hero, "2.4 GHz Wireless · Firmware v1.00", hx, 40, 380, 18)
    lbl_sub = lbl(hero, "Reading status…", 462, 16, 238, 18, "#8E95A0", anchor="e")
    lbl_charged = lbl(hero, "Last charged · —", 462, 40, 238, 18, "#686F7A", anchor="e")
    lbl_pct = lbl(hero, "--%", 706, 12, 96, 44, "#ECEEF2", font=("Sans", 20, "bold"), anchor="e")
    bat_bar_bg = tk.Frame(hero, bg="#282C32")
    bat_bar_bg.place(x=18, y=72, width=784, height=4)
    bat_bar_fg = tk.Frame(bat_bar_bg, bg="#2EA043")
    bat_bar_fg.place(x=0, y=0, width=0, height=4)

    # 2A. POLLING & GAME MODE
    c_poll = card(20, 120, 403, 224)
    lbl(c_poll, "Polling & Game Mode", 18, 14, fg="#8E95A0", font=("Sans", 9, "bold"))
    poll_btns = {}

    def select_poll(r):
        state["poll"] = r
        var_sync.set(False)
        for hz, b in poll_btns.items():
            on = (hz == r)
            b.configure(bg="#E8EAEE" if on else "#23262B", fg="#141517" if on else "#ECEEF2", highlightbackground="#E8EAEE" if on else "#31353C")

    for i, hz in enumerate((125, 250, 500, 1000)):
        poll_btns[hz] = btn(c_poll, f"{hz} Hz", lambda h=hz: select_poll(h), 18 + i * 93, 39, 86, 30, font=("Sans", 9, "bold"))

    disp_hz = detect_display_refresh_hz()
    var_sync, var_boost = tk.BooleanVar(value=cfg["sync_display"]), tk.BooleanVar(value=cfg["game_boost"])
    var_notify_on, var_notify_off = tk.BooleanVar(value=cfg.get("notify_boost_on", True)), tk.BooleanVar(value=cfg.get("notify_boost_off", True))
    chk(c_poll, f"Match display refresh ({disp_hz} Hz → {closest_supported_rate(disp_hz)} Hz)", var_sync, 16, 81)
    chk(c_poll, "Automatic 1000 Hz in games", var_boost, 16, 105)
    chk(c_poll, "Notify on start", var_notify_on, 16, 129, "#8E95A0")
    chk(c_poll, "Notify on exit", var_notify_off, 196, 129, "#8E95A0")
    div(c_poll, 18, 155, 367, 1)
    lbl_boost = lbl(c_poll, "Standby · 250 Hz", 18, 163, 248, 20, "#8E95A0")

    def update_game_mode_ui(active, game_name=""):
        manual = cfg.get("manual_game_boost", False)
        pill_txt = ("● Game Mode · Manual" if manual else "● Game Mode · Auto") if active else "● Game Mode · Off"
        btn_game_pill.configure(text=pill_txt, fg="#32C759" if active else "#8E95A0", highlightbackground="#305C3A" if active else "#31353C")
        btn_manual.configure(text="Manual: On" if manual else "Manual: Off", bg="#E8EAEE" if manual else "#23262B", fg="#141517" if manual else "#ECEEF2", highlightbackground="#E8EAEE" if manual else "#31353C")
        if manual:
            lbl_boost.configure(text="Active · Manual (1000 Hz)", fg="#32C759")
        elif not cfg.get("game_boost", True):
            lbl_boost.configure(text="Automatic mode disabled", fg="#8E95A0")
        elif active:
            lbl_boost.configure(text=f"Active · {game_name} (1000 Hz)", fg="#32C759")
        else:
            lbl_boost.configure(text=f"Standby · {cfg['desktop_polling_rate']} Hz desktop / 1000 Hz game", fg="#8E95A0")

    def toggle_manual_game_mode():
        cfg["manual_game_boost"] = not cfg.get("manual_game_boost", False)
        save_config(cfg)
        if cfg["manual_game_boost"] and not state["boost_active"]:
            state["boost_active"] = True
            threading.Thread(target=RazerLinuxHid.set_polling_rate, args=(1000,), daemon=True).start()
            send_boost_notify(True, "Manual")
        elif not cfg["manual_game_boost"] and state["boost_active"]:
            g = detect_active_linux_game(cfg.get("custom_games", []), cfg.get("excluded_apps", [])) if cfg.get("game_boost", True) else None
            if not g:
                state["boost_active"] = False
                threading.Thread(target=RazerLinuxHid.set_polling_rate, args=(cfg["desktop_polling_rate"],), daemon=True).start()
                send_boost_notify(False)
        update_game_mode_ui(state["boost_active"], "Manual" if cfg["manual_game_boost"] else "")

    btn_game_pill = btn(hero, "● Game Mode · Off", toggle_manual_game_mode, hx + 240, 16, 146, 22, "#23262B", "#8E95A0", ("Sans", 8))
    btn_manual = btn(c_poll, "Manual: Off", toggle_manual_game_mode, 275, 161, 110, 24, font=("Sans", 8))

    def pick_exe(is_exclude):
        p = filedialog.askopenfilename(title="Select App to Exclude from Game Mode" if is_exclude else "Select Game Executable")
        if not p:
            return
        nm = os.path.basename(p)
        dst, other = ("excluded_apps", "custom_games") if is_exclude else ("custom_games", "excluded_apps")
        if nm not in cfg[dst]: cfg[dst].append(nm)
        if nm in cfg[other]: cfg[other].remove(nm)

    btn(c_poll, "Add game…", lambda: pick_exe(False), 18, 190, 117, 24, font=("Sans", 8))
    btn(c_poll, "Exclude app…", lambda: pick_exe(True), 143, 190, 117, 24, font=("Sans", 8))
    btn(c_poll, "Reset rules", lambda: (cfg["custom_games"].clear(), cfg["excluded_apps"].clear()), 268, 190, 117, 24, font=("Sans", 8))

    # 2B. SENSITIVITY
    c_dpi = card(437, 120, 403, 224)
    lbl(c_dpi, "Sensitivity", 18, 14, fg="#8E95A0", font=("Sans", 9, "bold"))
    lbl(c_dpi, "Active DPI", 18, 43, fg="#ECEEF2")
    var_dpi = tk.IntVar(value=1600)
    tk.Entry(c_dpi, textvariable=var_dpi, bg="#23262B", fg="#ECEEF2", insertbackground="#ECEEF2", justify="center", relief="flat", highlightbackground="#31353C", highlightthickness=1).place(x=301, y=39, width=84, height=28)
    tk.Scale(c_dpi, from_=100, to=30000, resolution=50, orient="horizontal", variable=var_dpi, showvalue=False, bg="#1B1D20", fg="#ECEEF2", troughcolor="#2B2F36", activebackground="#2EA043", highlightthickness=0, bd=0).place(x=18, y=79, width=367)
    div(c_dpi, 18, 112, 367, 1)
    lbl(c_dpi, "Onboard stages", 18, 121)

    stage_btns, stage_vars = [], [tk.IntVar(value=v) for v in DEFAULT_STAGES]

    def select_stage(idx_one):
        state["stage"] = idx_one
        var_dpi.set(stage_vars[idx_one - 1].get())
        for j, sb in enumerate(stage_btns):
            on = (j + 1) == idx_one
            sb.configure(bg="#E8EAEE" if on else "#23262B", fg="#141517" if on else "#8E95A0", highlightbackground="#E8EAEE" if on else "#31353C")

    for i in range(5):
        sx = 18 + i * 75
        stage_btns.append(btn(c_dpi, str(i + 1), lambda k=i + 1: select_stage(k), sx, 147, 67, 26, font=("Sans", 9, "bold")))
        tk.Entry(c_dpi, textvariable=stage_vars[i], bg="#23262B", fg="#ECEEF2", insertbackground="#ECEEF2", justify="center", relief="flat", highlightbackground="#31353C", highlightthickness=1).place(x=sx, y=179, width=67, height=28)
    select_stage(3)

    # 3. BUTTONS
    c_btn = card(20, 358, 820, 104)
    lbl(c_btn, "Buttons", 18, 14, fg="#8E95A0", font=("Sans", 9, "bold"))
    lbl(c_btn, "Thumb buttons", 18, 38, fg="#ECEEF2")
    var_thumb_rev, var_tilt_rev = tk.BooleanVar(value=False), tk.BooleanVar(value=False)
    chk(c_btn, "Invert", var_thumb_rev, 326, 36, "#8E95A0")
    cmb_thumb = cmb(c_btn, BUTTON_LABELS, 2, 18, 62, 374)
    div(c_btn, 410, 38, 1, 50)
    lbl(c_btn, "Scroll wheel tilt", 428, 38, fg="#ECEEF2")
    chk(c_btn, "Invert", var_tilt_rev, 736, 36, "#8E95A0")
    cmb_tilt = cmb(c_btn, BUTTON_LABELS, 0, 428, 62, 374)

    # 4A. LIGHTING
    c_rgb = card(20, 476, 403, 154)
    lbl(c_rgb, "Lighting", 18, 14, fg="#8E95A0", font=("Sans", 9, "bold"))
    lbl(c_rgb, "Effect", 18, 43)
    cmb_rgb = cmb(c_rgb, ["Off", "Spectrum Cycling", "Wave", "Static Color", "Breathing"], cfg["chroma_effect"], 84, 39, 217)
    btn_col = btn(c_rgb, "● Color", lambda: None, 309, 39, 76, 28, "#23262B", state["color"], ("Sans", 9))
    btn_col.configure(command=lambda: (lambda c: (state.__setitem__("color", c), btn_col.configure(fg=c)) if c else None)(colorchooser.askcolor(color=state["color"])[1]))
    lbl(c_rgb, "Brightness", 18, 81)
    var_bright, var_low_red = tk.IntVar(value=cfg["chroma_brightness"]), tk.BooleanVar(value=cfg["low_bat_red_rgb"])
    tk.Scale(c_rgb, from_=0, to=100, orient="horizontal", variable=var_bright, showvalue=False, bg="#1B1D20", fg="#ECEEF2", troughcolor="#2B2F36", highlightthickness=0, bd=0).place(x=90, y=82, width=249)
    lbl_bright_val = lbl(c_rgb, f"{cfg['chroma_brightness']}%", 341, 81, 44, 20, "#ECEEF2", anchor="e")
    var_bright.trace_add("write", lambda *_: lbl_bright_val.configure(text=f"{var_bright.get()}%"))
    chk(c_rgb, "Red alert on low battery", var_low_red, 16, 115)

    # 4B. POWER & STARTUP
    c_pwr = card(437, 476, 403, 154)
    lbl(c_pwr, "Power & Startup", 18, 14, fg="#8E95A0", font=("Sans", 9, "bold"))
    lbl(c_pwr, "Sleep after", 18, 43)
    cmb_idle = cmb(c_pwr, ["1 min", "2 min", "3 min", "5 min", "10 min", "15 min"], 0, 92, 39, 98)
    lbl(c_pwr, "Low battery", 206, 43)
    cmb_low = cmb(c_pwr, ["5%", "10%", "15%", "20%", "25%", "30%"], 2, 293, 39, 92)
    lbl(c_pwr, "Poll every", 18, 81)
    cmb_ref = cmb(c_pwr, ["10 seconds", "30 seconds", "1 minute", "5 minutes"], 1, 92, 77, 293)
    var_autostart = tk.BooleanVar(value=os.path.exists(AUTOSTART_DESKTOP))
    chk(c_pwr, "Launch at login", var_autostart, 16, 115)

    # 5. FOOTER BAR
    lbl_apply = lbl(root, "Up to date", 124, 650, 475, 22, fg="#686F7A", bg="#141517")

    def render_status(st, status_msg=None):
        state["status"] = st
        lbl_charged.configure(text=f"Last charged · {cfg['last_charged_time'] or '—'}")
        if status_msg:
            lbl_apply.configure(text=status_msg, fg="#8E95A0")
        if not st:
            lbl_title.configure(text="Razer Pro Click V2")
            if RazerLinuxHid.permission_denied:
                lbl_conn.configure(text="USB permission required · Run install_linux.sh to enable udev access")
                lbl_sub.configure(text="Permission denied on /dev/hidraw")
                lbl_apply.configure(text="Run sudo ./install_linux.sh (or install the .deb package) to grant USB access", fg="#D99B26")
            else:
                lbl_conn.configure(text="Disconnected · Connect via 2.4 GHz, USB-C, or Bluetooth")
                lbl_sub.configure(text="No device detected")
            lbl_pct.configure(text="--%", fg="#8E95A0")
            bat_bar_fg.place(x=0, y=0, width=0, height=4)
            return
        if st["is_charging"]:
            cfg["last_charged_time"] = datetime.datetime.now().strftime("%Y-%m-%d %H:%M")
            save_config(cfg)
            lbl_charged.configure(text=f"Last charged · {cfg['last_charged_time']}")
        pct = st["battery_percent"]
        lbl_title.configure(text=st["device_name"])
        lbl_conn.configure(text="Bluetooth LE · Onboard profile" if st["is_bluetooth"] else f"{st['connection_mode']} · Firmware {st['firmware']}")
        lbl_pct.configure(text=f"{pct}%", fg="#32C759" if st["is_charging"] else ("#E5534B" if pct <= 15 else "#ECEEF2"))
        mv_txt = f" · {st['battery_mv'] / 1000.0:.2f} V" if st.get("battery_mv", 0) > 0 else ""
        lbl_sub.configure(text="Bluetooth Battery Service" if st["is_bluetooth"] else f"{'Charging' if st['is_charging'] else 'Discharging'}{mv_txt}")
        bar_col = "#32C759" if st["is_charging"] else ("#E5534B" if pct <= 15 else ("#D99B26" if pct <= 30 else "#2EA043"))
        bat_bar_fg.configure(bg=bar_col)
        bat_bar_fg.place(x=0, y=0, width=int(round(784 * max(0, min(100, pct)) / 100.0)), height=4)
        var_dpi.set(st["dpi_x"])
        for i, v in enumerate(st["dpi_stages"][:5]):
            stage_vars[i].set(v)
        select_stage(st["active_dpi_stage"])
        select_poll(st["polling_rate_hz"])

    def refresh_ui(manual=False):
        if state.get("polling"):
            return
        state["polling"] = True
        if manual:
            lbl_apply.configure(text="Refreshing…", fg="#8E95A0")
        prev = state["status"]

        def _worker():
            st = RazerLinuxHid.get_status(prev)
            state["polling"] = False
            root.after(0, lambda: render_status(st, "Updated from device" if manual else None))

        threading.Thread(target=_worker, daemon=True).start()

    def apply_all():
        rate = closest_supported_rate(detect_display_refresh_hz()) if var_sync.get() else state["poll"]
        chroma_idx, chroma_col, chroma_br = cmb_rgb.current(), state["color"], var_bright.get()
        stage_idx, stage_vals, dpi_val = state["stage"], [v.get() for v in stage_vars], var_dpi.get()
        thumb_idx, thumb_rev = cmb_thumb.current() + 1, var_thumb_rev.get()
        tilt_idx, tilt_rev = cmb_tilt.current() + 1, var_tilt_rev.get()
        idle_sec = [1, 2, 3, 5, 10, 15][max(0, cmb_idle.current())] * 60
        low_pct = [5, 10, 15, 20, 25, 30][max(0, cmb_low.current())]
        cfg.update({
            "desktop_polling_rate": rate, "sync_display": var_sync.get(), "game_boost": var_boost.get(),
            "notify_boost_on": var_notify_on.get(), "notify_boost_off": var_notify_off.get(),
            "chroma_effect": chroma_idx, "chroma_color": chroma_col,
            "chroma_brightness": chroma_br, "low_bat_red_rgb": var_low_red.get(),
            "refresh_seconds": [10, 30, 60, 300][max(0, cmb_ref.current())],
        })
        save_config(cfg)
        if var_autostart.get():
            os.makedirs(os.path.dirname(AUTOSTART_DESKTOP), exist_ok=True)
            with open(AUTOSTART_DESKTOP, "w", encoding="utf-8") as f:
                f.write(f"[Desktop Entry]\nType=Application\nName=OpenProClickV2\nExec={os.path.abspath(__file__)} --gui\n")
        elif os.path.exists(AUTOSTART_DESKTOP):
            os.remove(AUTOSTART_DESKTOP)

        btn_apply.configure(state="disabled")
        lbl_apply.configure(text="Applying settings…", fg="#8E95A0")
        prev = state["status"]

        def _worker():
            RazerLinuxHid.set_polling_rate(rate)
            RazerLinuxHid.set_dpi_stages(stage_idx, stage_vals)
            RazerLinuxHid.set_dpi(dpi_val)
            RazerLinuxHid.set_button_pair(True, thumb_idx, thumb_rev)
            RazerLinuxHid.set_button_pair(False, tilt_idx, tilt_rev)
            RazerLinuxHid.set_idle_time(idle_sec)
            RazerLinuxHid.set_low_bat_threshold(low_pct)
            RazerLinuxHid.set_chroma(chroma_idx, chroma_col, chroma_br)
            st = RazerLinuxHid.get_status(prev)

            def _done():
                btn_apply.configure(state="normal")
                render_status(st)
                bt = bool(st and st["is_bluetooth"])
                lbl_apply.configure(text="Preferences saved (connect via 2.4 GHz or USB-C to write hardware settings)" if bt else "Settings applied", fg="#D99B26" if bt else "#32C759")

            root.after(0, _done)

        threading.Thread(target=_worker, daemon=True).start()

    def load_defaults():
        select_poll(250); var_sync.set(False); var_boost.set(True); var_notify_on.set(True); var_notify_off.set(True)
        for i, v in enumerate(DEFAULT_STAGES): stage_vars[i].set(v)
        select_stage(3); var_dpi.set(1600)
        cmb_thumb.current(2); var_thumb_rev.set(False); cmb_tilt.current(0); var_tilt_rev.set(False)
        cmb_idle.current(0); cmb_low.current(2); cmb_rgb.current(1)
        state["color"] = "#44D62C"; btn_col.configure(fg="#44D62C"); var_bright.set(100); var_low_red.set(True)
        lbl_apply.configure(text="Defaults loaded — click Apply to write to device", fg="#D99B26")

    btn(root, "Refresh", lambda: refresh_ui(True), 20, 644, 92, 34)
    btn(root, "Reset", load_defaults, 614, 644, 96, 34)
    btn_apply = btn(root, "Apply", apply_all, 720, 644, 120, 34, "#2EA043", "#FFFFFF", ("Sans", 9, "bold"))
    btn_apply.configure(highlightbackground="#2EA043")

    def send_boost_notify(activated, game_name=""):
        if (activated and not cfg.get("notify_boost_on", True)) or (not activated and not cfg.get("notify_boost_off", True)):
            return
        title = "Game Mode · 1000 Hz" if activated else f"Desktop Mode · {cfg['desktop_polling_rate']} Hz"
        body = f"Active: {game_name}" if activated else "Standard polling rate restored"
        try:
            subprocess.Popen(["notify-send", "-t", "2500", title, body], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        except Exception:
            pass

    def _set_rate_bg(hz):
        threading.Thread(target=RazerLinuxHid.set_polling_rate, args=(hz,), daemon=True).start()

    def periodic_tick():
        if cfg.get("manual_game_boost", False):
            if not state["boost_active"]:
                state["boost_active"] = True; _set_rate_bg(1000); send_boost_notify(True, "Manual Mode")
            update_game_mode_ui(True, "Manual")
        elif cfg["game_boost"]:
            g = detect_active_linux_game(cfg.get("custom_games", []), cfg.get("excluded_apps", []))
            if g and not state["boost_active"]:
                state["boost_active"] = True; _set_rate_bg(1000); send_boost_notify(True, g)
            elif not g and state["boost_active"]:
                state["boost_active"] = False; _set_rate_bg(cfg["desktop_polling_rate"]); send_boost_notify(False)
            update_game_mode_ui(state["boost_active"], g or "")
        else:
            if state["boost_active"]:
                state["boost_active"] = False; _set_rate_bg(cfg["desktop_polling_rate"]); send_boost_notify(False)
            update_game_mode_ui(False)
        refresh_ui()
        root.after(max(5, int(cfg["refresh_seconds"])) * 1000, periodic_tick)

    select_poll(cfg["desktop_polling_rate"])
    periodic_tick()
    root.mainloop()


def uninstall_user_files():
    paths = [
        os.path.expanduser("~/.local/bin/openproclickv2"),
        os.path.expanduser("~/.local/share/applications/openproclickv2.desktop"),
        AUTOSTART_DESKTOP,
    ]
    for sz in (16, 32, 64, 128, 256, 512, 1024):
        paths.append(os.path.expanduser(f"~/.local/share/icons/hicolor/{sz}x{sz}/apps/openproclickv2.png"))
    for p in paths:
        try:
            if os.path.exists(p):
                os.remove(p)
        except OSError:
            pass
    import shutil
    shutil.rmtree(os.path.expanduser("~/.local/share/openproclickv2"), ignore_errors=True)
    print("Removed user-installed OpenProClickV2 files.")
    if os.path.exists("/etc/udev/rules.d/99-razer-proclickv2.rules"):
        print("To also remove the system udev rule, run: sudo rm -f /etc/udev/rules.d/99-razer-proclickv2.rules")


def main():
    p = argparse.ArgumentParser(description="OpenProClickV2 Hardware Controller for Linux")
    p.add_argument("--gui", action="store_true", help="Open the Control Center GUI")
    p.add_argument("--status", action="store_true", help="Print live JSON telemetry")
    p.add_argument("--poll", type=int, choices=[125, 250, 500, 1000], help="Set polling rate (Hz)")
    p.add_argument("--dpi", type=int, help="Set active DPI (100-30000)")
    p.add_argument("--sleep", type=int, help="Set idle sleep timeout in minutes (1-15)")
    p.add_argument("--uninstall", action="store_true", help="Remove user-installed OpenProClickV2 files")
    args = p.parse_args()
    if args.uninstall: uninstall_user_files(); return
    if args.poll: RazerLinuxHid.set_polling_rate(args.poll)
    if args.dpi: RazerLinuxHid.set_dpi(args.dpi)
    if args.sleep: RazerLinuxHid.set_idle_time(args.sleep * 60)
    if args.status: print(json.dumps(RazerLinuxHid.get_status(), indent=2)); return
    if args.poll or args.dpi or args.sleep: return
    run_gui()


if __name__ == "__main__":
    main()
