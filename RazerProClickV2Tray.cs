using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Reflection;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("OpenProClickV2")]
[assembly: AssemblyDescription("Lightweight Control Center & Battery Monitor for Razer Pro Click V2")]
[assembly: AssemblyCompany("OpenProClickV2")]
[assembly: AssemblyProduct("OpenProClickV2")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace RazerProClickTray
{
    public static class NativeWin32
    {
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public POINT ptScreenPos; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        }

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern bool DestroyIcon(IntPtr handle);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int pquns);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO pci);
        [DllImport("user32.dll")] public static extern bool GetClipCursor(out RECT lpRect);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hWinEventHook);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] public static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, uint processId);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)] public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern bool CloseHandle(IntPtr hObject);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("psapi.dll")] public static extern bool EmptyWorkingSet(IntPtr hProcess);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [ThreadStatic] private static StringBuilder sharedPathBuilder;

        public static void EnableDarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int useDark = 1, sz = Marshal.SizeOf(typeof(int));
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sz) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sz);
            }
            catch { }
        }

        public static string GetProcessExecutablePathFast(uint pid)
        {
            IntPtr hProc = OpenProcess(0x1000, false, pid);
            if (hProc == IntPtr.Zero) return null;
            try
            {
                if (sharedPathBuilder == null) sharedPathBuilder = new StringBuilder(1024);
                else sharedPathBuilder.Length = 0;
                int size = sharedPathBuilder.Capacity;
                return QueryFullProcessImageName(hProc, 0, sharedPathBuilder, ref size) ? sharedPathBuilder.ToString() : null;
            }
            finally { CloseHandle(hProc); }
        }

        public static void TrimProcessMemory()
        {
            try { GC.Collect(2, GCCollectionMode.Optimized); GC.WaitForPendingFinalizers(); EmptyWorkingSet(GetCurrentProcess()); } catch { }
        }

        public static int GetPrimaryDisplayRefreshRate()
        {
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 0)
                    return dm.dmDisplayFrequency;
            }
            catch { }
            return 60;
        }
    }

    public static class GameDetector
    {
        private static readonly string[] GamePathIndicators = {
            @"\steamapps\common\", @"\steamlibrary\steamapps\common\", @"\epic games\", @"\gog galaxy\games\",
            @"\gog games\", @"\xboxgames\", @"\modifiablewindowsapps\", @"\ea games\", @"\origin games\",
            @"\ubisoft\ubisoft game launcher\games\", @"\riot games\", @"\battle.net\", @"\hoyoverse\",
            @"\cognosphere\", @"\minecraft", @"\games\"
        };
        private static readonly string[] KnownStandaloneGames = {
            "Minecraft.Windows", "RobloxPlayerBeta", "eurotrucks2", "amtrucks",
            "League of Legends", "VALORANT-Win64-Shipping", "cs2", "dota2"
        };
        private static readonly string[] EngineModuleIndicators = {
            "unityplayer.dll", "unrealengine", "steam_api.dll", "steam_api64.dll",
            "eossdk-win64-shipping.dll", "eossdk-win32-shipping.dll", "galaxy64.dll", "galaxy.dll",
            "cri_ware_unity.dll", "fmod.dll", "fmod64.dll", "fmodstudio.dll",
            "bink2w64.dll", "physx3_x64.dll", "nvngx_dlss.dll", "amd_fidelityfx"
        };
        private static readonly string WindowsDirPrefix = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<uint, CachedVerdict> PidCache = new Dictionary<uint, CachedVerdict>(64);
        [ThreadStatic] private static StringBuilder sharedClassBuilder;

        private struct CachedVerdict { public string ProcessName; public bool IsSystemBinary, IsKnownGame; }

        public static void ClearCache() { lock (CacheLock) { PidCache.Clear(); } }

        public static bool IsForegroundGameActive(HashSet<string> userCustomGames, HashSet<string> userExcludedApps, out string detectedGameName)
        {
            detectedGameName = null;
            try
            {
                IntPtr fgHwnd = NativeWin32.GetForegroundWindow();
                if (fgHwnd == IntPtr.Zero) return false;
                uint fgPid;
                NativeWin32.GetWindowThreadProcessId(fgHwnd, out fgPid);
                if (fgPid <= 4) return false;

                CachedVerdict v;
                bool found;
                lock (CacheLock) { found = PidCache.TryGetValue(fgPid, out v); }
                if (!found)
                {
                    string exePath = NativeWin32.GetProcessExecutablePathFast(fgPid);
                    if (string.IsNullOrEmpty(exePath)) return false;
                    string pName = Path.GetFileNameWithoutExtension(exePath);
                    bool isSys = string.Equals(pName, "OpenProClickV2", StringComparison.OrdinalIgnoreCase) || string.Equals(pName, "RazerProClickV2Tray", StringComparison.OrdinalIgnoreCase) || exePath.ToLowerInvariant().StartsWith(WindowsDirPrefix);
                    v = new CachedVerdict { ProcessName = pName, IsSystemBinary = isSys, IsKnownGame = !isSys && CheckExePathOnce(exePath, pName) };
                    lock (CacheLock) { if (PidCache.Count > 128) PidCache.Clear(); PidCache[fgPid] = v; }
                }

                if (string.IsNullOrEmpty(v.ProcessName) || v.IsSystemBinary) return false;
                if (userExcludedApps != null && userExcludedApps.Contains(v.ProcessName)) return false;
                if (userCustomGames != null && userCustomGames.Contains(v.ProcessName)) { detectedGameName = v.ProcessName; return true; }

                int quns;
                if (NativeWin32.SHQueryUserNotificationState(out quns) == 0 && quns == 3 && IsFullscreenWindow(fgHwnd))
                {
                    detectedGameName = v.ProcessName;
                    return true;
                }
                if (IsFullscreenWindow(fgHwnd) && (v.IsKnownGame || IsCursorCapturedOrHidden(fgHwnd)))
                {
                    detectedGameName = v.ProcessName;
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsCursorCapturedOrHidden(IntPtr hWnd)
        {
            try
            {
                NativeWin32.CURSORINFO ci = new NativeWin32.CURSORINFO { cbSize = Marshal.SizeOf(typeof(NativeWin32.CURSORINFO)) };
                if (NativeWin32.GetCursorInfo(ref ci) && ci.flags == 0) return true;
                NativeWin32.RECT clip;
                if (NativeWin32.GetClipCursor(out clip))
                {
                    Rectangle b = Screen.FromHandle(hWnd).Bounds;
                    int cw = clip.Right - clip.Left, ch = clip.Bottom - clip.Top;
                    if (cw > 0 && ch > 0 && (cw < b.Width - 4 || ch < b.Height - 4)) return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsFullscreenWindow(IntPtr hWnd)
        {
            try
            {
                if (sharedClassBuilder == null) sharedClassBuilder = new StringBuilder(64);
                else sharedClassBuilder.Length = 0;
                NativeWin32.GetClassName(hWnd, sharedClassBuilder, sharedClassBuilder.Capacity);
                string cls = sharedClassBuilder.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Windows.UI.Core.CoreWindow" || cls == "ApplicationFrameWindow")
                    return false;

                NativeWin32.RECT r;
                if (!NativeWin32.GetWindowRect(hWnd, out r)) return false;
                Rectangle b = Screen.FromHandle(hWnd).Bounds;
                if (r.Right - r.Left >= b.Width && r.Bottom - r.Top >= b.Height && r.Left <= b.Left && r.Top <= b.Top)
                    return (NativeWin32.GetWindowLong(hWnd, -16) & 0x00C40000) == 0;
            }
            catch { }
            return false;
        }

        private static bool CheckExePathOnce(string exePath, string pName)
        {
            foreach (string g in KnownStandaloneGames)
                if (string.Equals(pName, g, StringComparison.OrdinalIgnoreCase)) return true;
            if (pName.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
                pName.EndsWith("-Win32-Shipping", StringComparison.OrdinalIgnoreCase) ||
                pName.EndsWith("-WinGDK-Shipping", StringComparison.OrdinalIgnoreCase)) return true;

            string lower = exePath.ToLowerInvariant();
            foreach (string ind in GamePathIndicators)
                if (lower.Contains(ind)) return true;
            try
            {
                string dir = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(dir))
                    foreach (string mod in EngineModuleIndicators)
                        if (File.Exists(Path.Combine(dir, mod))) return true;
            }
            catch { }
            return false;
        }
    }

    public class RazerDeviceStatus
    {
        public string DeviceName, ConnectionMode, FirmwareVersion;
        public ushort ProductId;
        public int BatteryRaw, BatteryPercent, BatteryMillivolts, PollingRateHz, DpiX, DpiY;
        public int ActiveDpiStage, DpiStageCount, IdleTimeSeconds, LowBatteryThresholdPercent;
        public int[] DpiStages = new int[5];
        public bool IsCharging, IsAwake, IsBluetooth, ThumbButtonsReversed, TiltWheelReversed;
        public int ThumbButtonsMode, TiltWheelMode;
    }

    public static class RazerHid
    {
        public const ushort VID_RAZER = 0x1532;
        public const byte TX_ID = 0x1F;
        private static readonly object HidLock = new object();
        private static string cachedDevicePath, stalledWiredPath;
        private static ushort cachedPid;
        private static DateTime stalledWiredUntilUtc = DateTime.MinValue;
        private static readonly byte[] sharedReqBuf = new byte[91];
        private static readonly byte[] sharedRespBuf = new byte[91];

        public static readonly Dictionary<ushort, string[]> SupportedPids = new Dictionary<ushort, string[]>
        {
            { 0x00D0, new[] { "Razer Pro Click V2", "Wired USB-C" } },
            { 0x00D1, new[] { "Razer Pro Click V2", "2.4GHz Wireless" } },
            { 0x00C7, new[] { "Razer Pro Click V2 Vertical", "Wired USB-C" } },
            { 0x00C8, new[] { "Razer Pro Click V2 Vertical", "2.4GHz Wireless" } }
        };

        public static readonly string[] ButtonPairLabels = {
            "Horizontal: Scroll Left / Right", "Vertical: Scroll Down / Up",
            "Browser: Back / Forward (Default)", "Keyboard: Page Up / Page Down",
            "Keyboard: Home / End", "Keyboard: Arrow Up / Arrow Down",
            "Keyboard: Arrow Left / Arrow Right", "Media: Volume Down / Volume Up",
            "Media: Previous / Next Track", "Browser: Zoom Out / Zoom In (Ctrl - / +)"
        };

        // Mode 1..10 pairs: { actionA[5], actionB[5] }
        private static readonly byte[][][] ButtonPayloads = {
            new[] { new byte[] { 0x0E, 0x03, 0x68, 0x00, 0x14 }, new byte[] { 0x0E, 0x03, 0x69, 0x00, 0x14 } },
            new[] { new byte[] { 0x01, 0x01, 0x0A, 0x00, 0x00 }, new byte[] { 0x01, 0x01, 0x09, 0x00, 0x00 } },
            new[] { new byte[] { 0x01, 0x01, 0x04, 0x00, 0x00 }, new byte[] { 0x01, 0x01, 0x05, 0x00, 0x00 } },
            new[] { new byte[] { 0x02, 0x02, 0x00, 0x4B, 0x00 }, new byte[] { 0x02, 0x02, 0x00, 0x4E, 0x00 } },
            new[] { new byte[] { 0x02, 0x02, 0x00, 0x4A, 0x00 }, new byte[] { 0x02, 0x02, 0x00, 0x4D, 0x00 } },
            new[] { new byte[] { 0x02, 0x02, 0x00, 0x52, 0x00 }, new byte[] { 0x02, 0x02, 0x00, 0x51, 0x00 } },
            new[] { new byte[] { 0x02, 0x02, 0x00, 0x50, 0x00 }, new byte[] { 0x02, 0x02, 0x00, 0x4F, 0x00 } },
            new[] { new byte[] { 0x0A, 0x02, 0x00, 0xEA, 0x00 }, new byte[] { 0x0A, 0x02, 0x00, 0xE9, 0x00 } },
            new[] { new byte[] { 0x0A, 0x02, 0x00, 0xB6, 0x00 }, new byte[] { 0x0A, 0x02, 0x00, 0xB5, 0x00 } },
            new[] { new byte[] { 0x02, 0x02, 0x01, 0x56, 0x00 }, new byte[] { 0x02, 0x02, 0x01, 0x57, 0x00 } }
        };

        [StructLayout(LayoutKind.Sequential)] private struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] private struct HIDD_ATTRIBUTES { public int Size; public ushort VendorID, ProductID, VersionNumber; }
        [StructLayout(LayoutKind.Sequential)] private struct SP_DEVINFO_DATA { public uint cbSize; public Guid ClassGuid; public uint DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] private struct DEVPROPKEY { public Guid fmtid; public uint pid; public DEVPROPKEY(Guid g, uint p) { fmtid = g; pid = p; } }
        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices,
                          NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices,
                          NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [DllImport("hid.dll", SetLastError = true)] private static extern void HidD_GetHidGuid(out Guid hidGuid);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetAttributes(SafeFileHandle h, ref HIDD_ATTRIBUTES attrs);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr ppData);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_FreePreparsedData(IntPtr ppData);
        [DllImport("hid.dll", SetLastError = true)] private static extern int HidP_GetCaps(IntPtr ppData, out HIDP_CAPS caps);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("hid.dll", SetLastError = true)] private static extern bool HidD_GetFeature(SafeFileHandle h, byte[] buf, int len);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)] private static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr p, int f);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)] private static extern IntPtr SetupDiGetClassDevs(IntPtr g, IntPtr e, IntPtr p, int f);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr d, ref Guid g, int i, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint i, ref SP_DEVINFO_DATA data);
        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)] private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, int sz, out int req, IntPtr info);
        [DllImport("setupapi.dll", SetLastError = true)] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_Device_IDW(uint inst, StringBuilder buf, int len, uint flags);
        [DllImport("cfgmgr32.dll")] private static extern int CM_Get_Parent(out uint parent, uint inst, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)] private static extern int CM_Get_DevNode_PropertyW(uint inst, ref DEVPROPKEY key, out uint type, byte[] buf, ref uint size, uint flags);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)] private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

        private static DEVPROPKEY PKEY_DeviceDesc = new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);
        private static DEVPROPKEY PKEY_FriendlyName = new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
        private static DEVPROPKEY PKEY_BusReportedDesc = new DEVPROPKEY(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 4);
        private static DEVPROPKEY PKEY_IsConnected = new DEVPROPKEY(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);
        private static DEVPROPKEY PKEY_BleBattery = new DEVPROPKEY(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

        private static string GetDevStr(uint inst, ref DEVPROPKEY key)
        {
            uint type, size = 512;
            byte[] buf = new byte[512];
            if (CM_Get_DevNode_PropertyW(inst, ref key, out type, buf, ref size, 0) != 0 || type != 18 || size < 2) return null;
            string s = Encoding.Unicode.GetString(buf, 0, (int)size);
            int nul = s.IndexOf('\0');
            return nul >= 0 ? s.Substring(0, nul) : s;
        }

        private static bool? GetDevConnected(uint inst)
        {
            uint type, size = 8;
            byte[] buf = new byte[8];
            return (CM_Get_DevNode_PropertyW(inst, ref PKEY_IsConnected, out type, buf, ref size, 0) == 0 && type == 17 && size >= 1) ? (bool?)(buf[0] != 0) : null;
        }

        private static int GetDevBleBattery(uint inst)
        {
            uint type, size = 8;
            byte[] buf = new byte[8];
            if (CM_Get_DevNode_PropertyW(inst, ref PKEY_BleBattery, out type, buf, ref size, 0) != 0 || size < 1) return -1;
            if (type == 3 && buf[0] <= 100) return buf[0];
            if (type == 7 && size >= 4) { int v = BitConverter.ToInt32(buf, 0); if (v >= 0 && v <= 100) return v; }
            return -1;
        }

        private static bool ContainsCI(string s, string sub) { return !string.IsNullOrEmpty(s) && s.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0; }

        public static RazerDeviceStatus TryGetBluetoothStatus(RazerDeviceStatus previous)
        {
            IntPtr devInfo = SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0x06);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1)) return null;
            try
            {
                SP_DEVINFO_DATA devData = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                StringBuilder idSb = new StringBuilder(512);
                uint idx = 0;
                int bestBat = -1;
                string matchedName = null;
                bool foundBle = false;

                while (SetupDiEnumDeviceInfo(devInfo, idx++, ref devData))
                {
                    idSb.Length = 0;
                    if (CM_Get_Device_IDW(devData.DevInst, idSb, idSb.Capacity, 0) != 0) continue;
                    string instId = idSb.ToString();
                    if (!ContainsCI(instId, "BTHLE") && !ContainsCI(instId, "BTHENUM") && !ContainsCI(instId, "00001812-")) continue;

                    uint cur = devData.DevInst;
                    string foundName = null;
                    bool? isConn = null;
                    int bat = -1;
                    bool hasRazerId = ContainsCI(instId, "1532") || ContainsCI(instId, "VID&02068E_PID&00D2") || ContainsCI(instId, "VID&02068E_PID&00C9");

                    for (int depth = 0; depth < 4 && cur != 0; depth++)
                    {
                        if (foundName == null)
                        {
                            string fn = GetDevStr(cur, ref PKEY_FriendlyName) ?? GetDevStr(cur, ref PKEY_BusReportedDesc) ?? GetDevStr(cur, ref PKEY_DeviceDesc);
                            if (ContainsCI(fn, "Pro Click") || ContainsCI(fn, "PCV2")) foundName = fn;
                        }
                        if (!isConn.HasValue) isConn = GetDevConnected(cur);
                        if (bat < 0) bat = GetDevBleBattery(cur);
                        if (!hasRazerId)
                        {
                            idSb.Length = 0;
                            if (CM_Get_Device_IDW(cur, idSb, idSb.Capacity, 0) == 0)
                            {
                                string cid = idSb.ToString();
                                if (ContainsCI(cid, "1532") || ContainsCI(cid, "VID&02068E_PID&00D2") || ContainsCI(cid, "VID&02068E_PID&00C9"))
                                    hasRazerId = true;
                            }
                        }
                        uint parent;
                        if (CM_Get_Parent(out parent, cur, 0) != 0) break;
                        cur = parent;
                    }

                    if (foundName == null && !hasRazerId) continue;
                    if (isConn.HasValue && !isConn.Value) continue;
                    if (foundName == null) foundName = ContainsCI(instId, "PID&00C9") ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2";
                    foundBle = true;
                    if (matchedName == null) matchedName = foundName;
                    if (bat > bestBat) bestBat = bat;
                }

                if (!foundBle) return null;
                int pct = bestBat >= 0 ? bestBat : (previous != null ? previous.BatteryPercent : 0);
                RazerDeviceStatus st = new RazerDeviceStatus
                {
                    DeviceName = ContainsCI(matchedName, "Vertical") ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2",
                    ConnectionMode = "Bluetooth LE", ProductId = 0xB71E,
                    BatteryPercent = pct, BatteryRaw = (int)Math.Round(pct * 2.55),
                    PollingRateHz = 125, IsAwake = true, IsBluetooth = true,
                    DpiX = previous != null && previous.DpiX > 0 ? previous.DpiX : 1600,
                    DpiY = previous != null && previous.DpiY > 0 ? previous.DpiY : 1600,
                    ActiveDpiStage = previous != null && previous.ActiveDpiStage > 0 ? previous.ActiveDpiStage : 3,
                    DpiStageCount = previous != null && previous.DpiStageCount > 0 ? previous.DpiStageCount : 5,
                    IdleTimeSeconds = previous != null && previous.IdleTimeSeconds > 0 ? previous.IdleTimeSeconds : 60,
                    LowBatteryThresholdPercent = previous != null && previous.LowBatteryThresholdPercent > 0 ? previous.LowBatteryThresholdPercent : 15,
                    FirmwareVersion = previous != null && !string.IsNullOrEmpty(previous.FirmwareVersion) ? previous.FirmwareVersion : "BLE",
                    ThumbButtonsMode = previous != null ? previous.ThumbButtonsMode : 3,
                    ThumbButtonsReversed = previous != null && previous.ThumbButtonsReversed,
                    TiltWheelMode = previous != null ? previous.TiltWheelMode : 1,
                    TiltWheelReversed = previous != null && previous.TiltWheelReversed
                };
                if (previous != null && previous.DpiStageCount > 0) Array.Copy(previous.DpiStages, st.DpiStages, 5);
                else st.DpiStages = new[] { 400, 800, 1600, 3200, 6400 };
                return st;
            }
            finally { SetupDiDestroyDeviceInfoList(devInfo); }
        }

        private static bool IsWiredPid(ushort pid) { return pid == 0x00D0 || pid == 0x00C7; }
        private static bool IsWiredStalled(string path) { return !string.IsNullOrEmpty(path) && string.Equals(path, stalledWiredPath, StringComparison.OrdinalIgnoreCase) && DateTime.UtcNow < stalledWiredUntilUtc; }

        private static void MarkWiredStalled(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            stalledWiredPath = path;
            stalledWiredUntilUtc = DateTime.UtcNow.AddSeconds(30);
            if (string.Equals(cachedDevicePath, path, StringComparison.OrdinalIgnoreCase)) { cachedDevicePath = null; cachedPid = 0; }
        }

        public static void FindControlInterfaces(out string wiredPath, out ushort wiredPid, out string wirelessPath, out ushort wirelessPid)
        {
            wiredPath = wirelessPath = null;
            wiredPid = wirelessPid = 0;
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1)) return;

            try
            {
                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA)) };
                int idx = 0;
                while (SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx++, ref ifData))
                {
                    int reqSize;
                    SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                    if (reqSize <= 0) continue;
                    IntPtr detailData = Marshal.AllocHGlobal(reqSize);
                    try
                    {
                        Marshal.WriteInt32(detailData, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, detailData, reqSize, out reqSize, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringAuto(new IntPtr(detailData.ToInt64() + 4));
                        if (!ContainsCI(path, "vid_1532")) continue;

                        using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                        {
                            if (h.IsInvalid) continue;
                            HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES { Size = Marshal.SizeOf(typeof(HIDD_ATTRIBUTES)) };
                            if (!HidD_GetAttributes(h, ref attrs) || attrs.VendorID != VID_RAZER || !SupportedPids.ContainsKey(attrs.ProductID)) continue;
                            IntPtr ppData;
                            if (!HidD_GetPreparsedData(h, out ppData)) continue;
                            try
                            {
                                HIDP_CAPS caps;
                                HidP_GetCaps(ppData, out caps);
                                if (caps.FeatureReportByteLength != 91) continue;
                                if (IsWiredPid(attrs.ProductID)) { if (wiredPath == null) { wiredPath = path; wiredPid = attrs.ProductID; } }
                                else if (wirelessPath == null) { wirelessPath = path; wirelessPid = attrs.ProductID; }
                            }
                            finally { HidD_FreePreparsedData(ppData); }
                        }
                    }
                    finally { Marshal.FreeHGlobal(detailData); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(devInfo); }
        }

        private static SafeFileHandle OpenControlHandleLocked(out ushort pid, out string openedPath)
        {
            if (cachedDevicePath != null && cachedPid != 0 && !(IsWiredPid(cachedPid) && IsWiredStalled(cachedDevicePath)))
            {
                SafeFileHandle fast = CreateFile(cachedDevicePath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!fast.IsInvalid) { pid = cachedPid; openedPath = cachedDevicePath; return fast; }
                fast.Dispose();
                cachedDevicePath = null;
                cachedPid = 0;
            }
            string wiredPath, wirelessPath;
            ushort wiredPid, wirelessPid;
            FindControlInterfaces(out wiredPath, out wiredPid, out wirelessPath, out wirelessPid);

            if (wirelessPath != null)
            {
                SafeFileHandle hw = CreateFile(wirelessPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!hw.IsInvalid)
                {
                    if (wiredPath == null || IsWiredStalled(wiredPath) || (TransactLocked(hw, 0x07, 0x80, 0x02, null, 2) && sharedRespBuf[10] > 0))
                    {
                        cachedDevicePath = openedPath = wirelessPath;
                        cachedPid = pid = wirelessPid;
                        return hw;
                    }
                    hw.Dispose();
                }
            }
            if (wiredPath != null && !IsWiredStalled(wiredPath))
            {
                SafeFileHandle hd = CreateFile(wiredPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!hd.IsInvalid)
                {
                    cachedDevicePath = openedPath = wiredPath;
                    cachedPid = pid = wiredPid;
                    return hd;
                }
                hd.Dispose();
            }
            pid = 0;
            openedPath = null;
            return null;
        }

        private static bool TransactLocked(SafeFileHandle handle, byte cmdClass, byte cmdId, byte dataSize, byte[] args = null, int maxRetries = 3)
        {
            Array.Clear(sharedReqBuf, 0, 91);
            sharedReqBuf[2] = TX_ID;
            sharedReqBuf[6] = dataSize;
            sharedReqBuf[7] = cmdClass;
            sharedReqBuf[8] = cmdId;
            if (args != null && args.Length > 0) Array.Copy(args, 0, sharedReqBuf, 9, Math.Min(args.Length, 80));
            byte crc = 0;
            for (int i = 3; i < 89; i++) crc ^= sharedReqBuf[i];
            sharedReqBuf[89] = crc;

            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                DateTime t0 = DateTime.UtcNow;
                if (!HidD_SetFeature(handle, sharedReqBuf, 91))
                {
                    int err = Marshal.GetLastWin32Error();
                    cachedDevicePath = null;
                    if (err == 121 || err == 995 || err == 1167 || (DateTime.UtcNow - t0).TotalMilliseconds >= 400) return false;
                    Thread.Sleep(35);
                    continue;
                }
                Thread.Sleep(65);
                Array.Clear(sharedRespBuf, 0, 91);
                DateTime t1 = DateTime.UtcNow;
                if (!HidD_GetFeature(handle, sharedRespBuf, 91))
                {
                    int err = Marshal.GetLastWin32Error();
                    cachedDevicePath = null;
                    if (err == 121 || err == 995 || err == 1167 || (DateTime.UtcNow - t1).TotalMilliseconds >= 400) return false;
                    Thread.Sleep(35);
                    continue;
                }

                if (sharedRespBuf[2] == TX_ID && sharedRespBuf[7] == cmdClass && sharedRespBuf[8] == cmdId)
                {
                    if (sharedRespBuf[1] == 0x02)
                    {
                        byte rcrc = 0;
                        for (int i = 3; i < 89; i++) rcrc ^= sharedRespBuf[i];
                        if (sharedRespBuf[89] == rcrc) return true;
                    }
                    else if (sharedRespBuf[1] == 0x04) return false;
                }
                Thread.Sleep(45);
            }
            return false;
        }

        private static bool WithDevice(Func<SafeFileHandle, bool> action)
        {
            lock (HidLock)
            {
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;
                    if (action(h)) return true;
                }
                if (IsWiredPid(pid))
                {
                    MarkWiredStalled(path);
                    using (SafeFileHandle h2 = OpenControlHandleLocked(out pid, out path))
                        return h2 != null && action(h2);
                }
                return false;
            }
        }

        public static int DecodePollingRate(byte c) { return c == 0x01 ? 1000 : (c == 0x02 ? 500 : (c == 0x04 ? 250 : (c == 0x08 ? 125 : 0))); }
        public static byte EncodePollingRate(int hz) { return hz == 1000 ? (byte)0x01 : (hz == 500 ? (byte)0x02 : (hz == 125 ? (byte)0x08 : (byte)0x04)); }
        public static int GetClosestSupportedRateForDisplay(int hz) { return hz <= 125 ? 125 : (hz <= 250 ? 250 : (hz <= 500 ? 500 : 1000)); }

        public static bool SetPollingRate(int hz, out int verifiedHz)
        {
            int v = 0;
            bool ok = WithDevice(h =>
            {
                byte code = EncodePollingRate(hz);
                bool setOk = TransactLocked(h, 0x00, 0x05, 0x01, new[] { code });
                if (!TransactLocked(h, 0x00, 0x85, 0x01)) return false;
                v = DecodePollingRate(sharedRespBuf[9]);
                return setOk && sharedRespBuf[9] == code;
            });
            verifiedHz = v;
            return ok;
        }

        public static bool SetDpi(int dpi)
        {
            int d = Math.Max(100, Math.Min(30000, dpi));
            byte hi = (byte)(d >> 8), lo = (byte)(d & 0xFF);
            return WithDevice(h => TransactLocked(h, 0x04, 0x05, 0x07, new byte[] { 0x01, hi, lo, hi, lo, 0, 0 }));
        }

        public static bool SetDpiStages(int activeStageOneBased, int[] stageValues)
        {
            if (stageValues == null || stageValues.Length == 0 || stageValues.Length > 5) return false;
            return WithDevice(h =>
            {
                int count = stageValues.Length, act = Math.Max(1, Math.Min(count, activeStageOneBased));
                byte[] args = new byte[0x26];
                args[0] = 0x01; args[1] = (byte)act; args[2] = (byte)count;
                for (int i = 0; i < count; i++)
                {
                    int val = Math.Max(100, Math.Min(30000, stageValues[i])), off = 3 + i * 7;
                    args[off] = (byte)(i + 1);
                    args[off + 1] = args[off + 3] = (byte)(val >> 8);
                    args[off + 2] = args[off + 4] = (byte)(val & 0xFF);
                }
                bool ok = TransactLocked(h, 0x04, 0x06, 0x26, args);
                int ad = Math.Max(100, Math.Min(30000, stageValues[act - 1]));
                TransactLocked(h, 0x04, 0x05, 0x07, new byte[] { 0x01, (byte)(ad >> 8), (byte)(ad & 0xFF), (byte)(ad >> 8), (byte)(ad & 0xFF), 0, 0 });
                return ok;
            });
        }

        public static bool SetIdleTime(int seconds)
        {
            int s = Math.Max(60, Math.Min(900, seconds));
            return WithDevice(h => TransactLocked(h, 0x07, 0x03, 0x02, new[] { (byte)(s >> 8), (byte)(s & 0xFF) }));
        }

        public static bool SetLowBatteryThreshold(int percent)
        {
            int p = Math.Max(5, Math.Min(30, percent));
            return WithDevice(h => TransactLocked(h, 0x07, 0x01, 0x01, new[] { (byte)Math.Round(p * 2.55) }));
        }

        public static bool SetChromaLighting(int mode, Color c, byte brightness)
        {
            return WithDevice(h =>
            {
                TransactLocked(h, 0x0F, 0x04, 0x03, new byte[] { 0x01, 0x00, brightness });
                byte[] args = mode == 0 ? new byte[] { 0x01, 0, 0, 0, 0, 0 }
                            : mode == 1 ? new byte[] { 0x01, 0, 3, 0, 0, 0 }
                            : mode == 2 ? new byte[] { 0x01, 0, 4, 1, 0x28, 0 }
                            : mode == 3 ? new byte[] { 0x01, 0, 1, 0, 0, 1, c.R, c.G, c.B }
                            :             new byte[] { 0x01, 0, 2, 1, 0, 1, c.R, c.G, c.B };
                return TransactLocked(h, 0x0F, 0x02, (byte)args.Length, args);
            });
        }

        public static bool SetButtonPairMode(bool isThumbSidePair, int mode, bool reversed)
        {
            int idx = (mode >= 1 && mode <= ButtonPayloads.Length) ? mode - 1 : 2;
            byte[] actA = ButtonPayloads[idx][reversed ? 1 : 0], actB = ButtonPayloads[idx][reversed ? 0 : 1];
            byte btnA = isThumbSidePair ? (byte)0x04 : (byte)0x34, btnB = isThumbSidePair ? (byte)0x05 : (byte)0x35;
            return WithDevice(h =>
            {
                bool ok = true;
                byte[] args = new byte[10];
                foreach (byte prof in new byte[] { 0x01, 0x00 })
                    foreach (byte layer in new byte[] { 0x00, 0x01 })
                    {
                        Array.Clear(args, 0, 10); args[0] = prof; args[1] = btnA; args[2] = layer; Array.Copy(actA, 0, args, 3, 5);
                        bool r1 = TransactLocked(h, 0x02, 0x0C, 0x0A, args);
                        Array.Clear(args, 0, 10); args[0] = prof; args[1] = btnB; args[2] = layer; Array.Copy(actB, 0, args, 3, 5);
                        bool r2 = TransactLocked(h, 0x02, 0x0C, 0x0A, args);
                        if (prof == 0x01 && layer == 0x00) ok = r1 && r2;
                    }
                return ok;
            });
        }

        private static bool MatchAction(byte cat, byte b2, byte b3, byte[] p)
        {
            bool catOk = (cat == p[0]) || ((p[0] == 0x0E || p[0] == 0x01) && (cat == 0x0E || cat == 0x01));
            if (!catOk || b2 != p[2]) return false;
            if (p[3] == 0x56) return b3 == 0x56 || b3 == 0x2D;
            if (p[3] == 0x57) return b3 == 0x57 || b3 == 0x2E;
            return b3 == p[3];
        }

        private static int DecodeButtonPairMode(byte catA, byte b2A, byte b3A, byte catB, byte b2B, byte b3B, out bool reversed)
        {
            reversed = false;
            for (int i = 0; i < ButtonPayloads.Length; i++)
            {
                byte[] pA = ButtonPayloads[i][0], pB = ButtonPayloads[i][1];
                if (MatchAction(catA, b2A, b3A, pA) && MatchAction(catB, b2B, b3B, pB)) { reversed = false; return i + 1; }
                if (MatchAction(catA, b2A, b3A, pB) && MatchAction(catB, b2B, b3B, pA)) { reversed = true; return i + 1; }
            }
            return 0;
        }

        private static RazerDeviceStatus CreateBaseStatus(ushort pid, RazerDeviceStatus previous)
        {
            string[] info = SupportedPids[pid];
            RazerDeviceStatus st = new RazerDeviceStatus { DeviceName = info[0], ConnectionMode = info[1], ProductId = pid };
            if (previous != null && previous.ProductId == pid)
            {
                st.PollingRateHz = previous.PollingRateHz; st.DpiX = previous.DpiX; st.DpiY = previous.DpiY;
                st.ActiveDpiStage = previous.ActiveDpiStage; st.DpiStageCount = previous.DpiStageCount;
                Array.Copy(previous.DpiStages, st.DpiStages, 5);
                st.IdleTimeSeconds = previous.IdleTimeSeconds; st.LowBatteryThresholdPercent = previous.LowBatteryThresholdPercent;
                st.FirmwareVersion = previous.FirmwareVersion; st.BatteryMillivolts = previous.BatteryMillivolts;
                st.ThumbButtonsMode = previous.ThumbButtonsMode; st.ThumbButtonsReversed = previous.ThumbButtonsReversed;
                st.TiltWheelMode = previous.TiltWheelMode; st.TiltWheelReversed = previous.TiltWheelReversed;
            }
            return st;
        }

        private static RazerDeviceStatus PopulateActiveTelemetryLocked(SafeFileHandle h, ushort pid, byte batRaw, bool fullTelemetry, bool hasWiredCable, RazerDeviceStatus previous)
        {
            RazerDeviceStatus st = CreateBaseStatus(pid, previous);
            st.BatteryRaw = batRaw;
            st.BatteryPercent = (int)Math.Round(batRaw / 2.55);
            st.IsAwake = true;

            if (TransactLocked(h, 0x07, 0x84, 0x02)) st.IsCharging = sharedRespBuf[10] != 0;
            if (!IsWiredPid(pid) && hasWiredCable && st.IsCharging) st.ConnectionMode = "2.4GHz Wireless (USB-C Charging)";
            if (TransactLocked(h, 0x04, 0x85, 0x07, new byte[] { 0x00 }))
            {
                st.DpiX = (sharedRespBuf[10] << 8) | sharedRespBuf[11];
                st.DpiY = (sharedRespBuf[12] << 8) | sharedRespBuf[13];
            }
            if (!fullTelemetry && previous != null && previous.ProductId == pid && !string.IsNullOrEmpty(previous.FirmwareVersion))
                return st;

            if (TransactLocked(h, 0x07, 0x85, 0x04)) st.BatteryMillivolts = ((sharedRespBuf[10] << 8) | sharedRespBuf[11]) * 2;
            if (TransactLocked(h, 0x00, 0x85, 0x01)) st.PollingRateHz = DecodePollingRate(sharedRespBuf[9]);
            if (TransactLocked(h, 0x04, 0x86, 0x26, new byte[] { 0x01 }))
            {
                st.ActiveDpiStage = sharedRespBuf[10];
                int cnt = Math.Min(5, (int)sharedRespBuf[11]);
                st.DpiStageCount = cnt;
                for (int i = 0; i < cnt; i++)
                {
                    int off = 12 + i * 7;
                    st.DpiStages[i] = (sharedRespBuf[off + 1] << 8) | sharedRespBuf[off + 2];
                }
            }
            if (st.DpiStageCount == 0) { st.DpiStageCount = 5; st.ActiveDpiStage = 3; st.DpiStages = new[] { 400, 800, 1600, 3200, 6400 }; }
            if (TransactLocked(h, 0x07, 0x83, 0x02)) st.IdleTimeSeconds = (sharedRespBuf[9] << 8) | sharedRespBuf[10];
            if (TransactLocked(h, 0x07, 0x81, 0x01)) st.LowBatteryThresholdPercent = (int)Math.Round(sharedRespBuf[9] / 2.55 / 5.0) * 5;
            st.FirmwareVersion = TransactLocked(h, 0x00, 0x81, 0x02) ? string.Format("v{0}.{1:D2}", sharedRespBuf[9], sharedRespBuf[10]) : "v1.00";

            ReadButtonPair(h, 0x04, 0x05, out st.ThumbButtonsMode, out st.ThumbButtonsReversed);
            ReadButtonPair(h, 0x34, 0x35, out st.TiltWheelMode, out st.TiltWheelReversed);
            return st;
        }

        public static RazerDeviceStatus GetStatus(bool fullTelemetry, RazerDeviceStatus previous)
        {
            lock (HidLock)
            {
                string wiredPath, wirelessPath;
                ushort wiredPid, wirelessPid;
                FindControlInterfaces(out wiredPath, out wiredPid, out wirelessPath, out wirelessPid);

                RazerDeviceStatus wirelessSleeping = null;
                if (wirelessPath != null)
                {
                    using (SafeFileHandle hw = CreateFile(wirelessPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (!hw.IsInvalid)
                        {
                            bool batOk = TransactLocked(hw, 0x07, 0x80, 0x02, null, 2);
                            byte raw = batOk ? sharedRespBuf[10] : (byte)0;
                            if (batOk && raw > 0)
                            {
                                cachedDevicePath = wirelessPath;
                                cachedPid = wirelessPid;
                                return PopulateActiveTelemetryLocked(hw, wirelessPid, raw, fullTelemetry, wiredPath != null, previous);
                            }
                            wirelessSleeping = CreateBaseStatus(wirelessPid, previous);
                        }
                    }
                }

                RazerDeviceStatus bleSt = TryGetBluetoothStatus(previous);
                if (bleSt != null) return bleSt;

                if (wiredPath != null && !IsWiredStalled(wiredPath))
                {
                    using (SafeFileHandle hd = CreateFile(wiredPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                    {
                        if (!hd.IsInvalid)
                        {
                            bool batOk = TransactLocked(hd, 0x07, 0x80, 0x02, null, 1);
                            if (batOk)
                            {
                                stalledWiredPath = null;
                                cachedDevicePath = wiredPath;
                                cachedPid = wiredPid;
                                return PopulateActiveTelemetryLocked(hd, wiredPid, sharedRespBuf[10], fullTelemetry, true, previous);
                            }
                            MarkWiredStalled(wiredPath);
                        }
                    }
                }

                return wirelessSleeping;
            }
        }

        private static void ReadButtonPair(SafeFileHandle h, byte btnA, byte btnB, out int mode, out bool reversed)
        {
            mode = btnA == 0x04 ? 3 : 1;
            reversed = false;
            if (!TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, btnA, 0x00 })) return;
            byte cA = sharedRespBuf[12], b2A = sharedRespBuf[14], b3A = sharedRespBuf[15];
            if (!TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, btnB, 0x00 })) return;
            bool rev;
            int m = DecodeButtonPairMode(cA, b2A, b3A, sharedRespBuf[12], sharedRespBuf[14], sharedRespBuf[15], out rev);
            if (m > 0) { mode = m; reversed = rev; }
        }
    }

    public static class UiDrawHelper
    {
        public static GraphicsPath CreateRoundedRectPath(float x, float y, float w, float h, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(radius, Math.Min(w, h) * 0.5f)) * 2f;
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    public class DarkRoundButton : Button
    {
        private Color fillNormal = Color.FromArgb(35, 38, 43), borderNormal = Color.FromArgb(49, 53, 60), dotColor = Color.Empty;
        private bool isHovered, isPressed;
        private int cornerRadius = 6, dotSize = 6;

        public Color FillColor { get { return fillNormal; } set { fillNormal = value; Invalidate(); } }
        public Color BorderColor { get { return borderNormal; } set { borderNormal = value; Invalidate(); } }
        public Color DotColor { get { return dotColor; } set { dotColor = value; Invalidate(); } }
        public int DotSize { get { return dotSize; } set { dotSize = value; Invalidate(); } }
        public int CornerRadius { get { return cornerRadius; } set { cornerRadius = value; Invalidate(); } }

        public DarkRoundButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = isPressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { isPressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); isPressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(27, 29, 32));

            Color fill = !Enabled ? Color.FromArgb(28, 30, 34) : (isPressed ? ControlPaint.Dark(fillNormal, 0.05f) : (isHovered ? ControlPaint.Light(fillNormal, 0.06f) : fillNormal));
            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, Width - 2f, Height - 2f, cornerRadius))
            using (SolidBrush br = new SolidBrush(fill))
            using (Pen pen = new Pen(borderNormal, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }
            Color fg = Enabled ? ForeColor : Color.FromArgb(104, 111, 122);
            if (dotColor != Color.Empty)
            {
                Size ts = TextRenderer.MeasureText(g, Text, Font, new Size(Width, Height), TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                int totalW = dotSize + 7 + ts.Width;
                int startX = Math.Max(8, (Width - totalW) / 2);
                using (SolidBrush db = new SolidBrush(dotColor))
                    g.FillEllipse(db, startX, (Height - dotSize) / 2f, dotSize, dotSize);
                if (dotSize >= 9)
                    using (Pen dp = new Pen(Color.FromArgb(60, 255, 255, 255), 1f))
                        g.DrawEllipse(dp, startX, (Height - dotSize) / 2f, dotSize, dotSize);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(startX + dotSize + 6, 0, Width - startX - dotSize - 8, Height), fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
            else
            {
                TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    public class DarkCheckBox : Control
    {
        private bool isChecked, isHovered;
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return isChecked; }
            set { if (isChecked != value) { isChecked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }

        public DarkCheckBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Height = 20;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left) Checked = !isChecked; }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { Checked = !isChecked; e.Handled = true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(27, 29, 32));
            float by = (Height - 15f) * 0.5f;
            Color boxFill = isChecked ? Color.FromArgb(46, 160, 67) : (isHovered ? Color.FromArgb(42, 46, 52) : Color.FromArgb(35, 38, 43));
            Color boxBorder = isChecked ? Color.FromArgb(46, 160, 67) : (isHovered ? Color.FromArgb(74, 80, 90) : Color.FromArgb(55, 60, 68));
            using (GraphicsPath bp = UiDrawHelper.CreateRoundedRectPath(0.5f, by, 14.5f, 14.5f, 3.5f))
            using (SolidBrush br = new SolidBrush(boxFill))
            using (Pen pen = new Pen(boxBorder, 1f))
            {
                g.FillPath(br, bp);
                g.DrawPath(pen, bp);
            }
            if (isChecked)
            {
                using (Pen cp = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(cp, new[] { new PointF(4.2f, by + 7.6f), new PointF(6.8f, by + 10.3f), new PointF(11.4f, by + 4.8f) });
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(22, 0, Math.Max(10, Width - 22), Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    public class DarkSlider : Control
    {
        private int minValue = 0, maxValue = 100, stepSize = 1, currentValue = 50;
        private bool isDragging;
        public event EventHandler ValueChanged;

        public int Minimum { get { return minValue; } set { minValue = value; if (currentValue < minValue) currentValue = minValue; Invalidate(); } }
        public int Maximum { get { return maxValue; } set { maxValue = Math.Max(minValue + 1, value); if (currentValue > maxValue) currentValue = maxValue; Invalidate(); } }
        public int Step { get { return stepSize; } set { stepSize = Math.Max(1, value); } }
        public int Value { get { return currentValue; } set { int c = Math.Max(minValue, Math.Min(maxValue, value)); if (currentValue != c) { currentValue = c; Invalidate(); } } }

        public DarkSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        private void SetValueFromUser(int rawVal)
        {
            int c = Math.Max(minValue, Math.Min(maxValue, minValue + (int)Math.Round((rawVal - minValue) / (double)stepSize) * stepSize));
            if (c != currentValue) { currentValue = c; Invalidate(); if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }

        private int XToValue(int x)
        {
            double ratio = Math.Max(0.0, Math.Min(1.0, (x - 7) / (double)Math.Max(1, Width - 14)));
            return minValue + (int)Math.Round(ratio * (maxValue - minValue));
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); isDragging = true; SetValueFromUser(XToValue(e.X)); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (isDragging && (e.Button & MouseButtons.Left) == MouseButtons.Left) SetValueFromUser(XToValue(e.X)); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); isDragging = false; }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); SetValueFromUser(currentValue + (e.Delta > 0 ? stepSize : -stepSize)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            int trackW = Math.Max(2, Width - 14), cy = Height / 2;
            int fillW = (int)Math.Round((maxValue > minValue ? (currentValue - minValue) / (double)(maxValue - minValue) : 0.0) * trackW);
            using (GraphicsPath bgPath = UiDrawHelper.CreateRoundedRectPath(7, cy - 2, trackW, 4, 2f))
            using (SolidBrush trackBg = new SolidBrush(Color.FromArgb(43, 47, 54)))
            using (SolidBrush trackFg = new SolidBrush(Color.FromArgb(46, 160, 67)))
            using (SolidBrush thumbFill = new SolidBrush(Color.FromArgb(236, 238, 242)))
            using (Pen thumbRing = new Pen(Color.FromArgb(20, 21, 23), 1f))
            {
                g.FillPath(trackBg, bgPath);
                if (fillW > 2)
                    using (GraphicsPath fgPath = UiDrawHelper.CreateRoundedRectPath(7, cy - 2, fillW, 4, 2f))
                        g.FillPath(trackFg, fgPath);
                RectangleF tr = new RectangleF(7 + fillW - 6.5f, cy - 6.5f, 13f, 13f);
                g.FillEllipse(thumbFill, tr);
                g.DrawEllipse(thumbRing, tr);
            }
        }
    }

    public class DarkComboBox : ComboBox
    {
        public DarkComboBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = 21;
            BackColor = Color.FromArgb(35, 38, 43);
            ForeColor = Color.FromArgb(236, 238, 242);
            Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            using (SolidBrush br = new SolidBrush(sel ? Color.FromArgb(48, 53, 61) : Color.FromArgb(31, 34, 39)))
                e.Graphics.FillRectangle(br, e.Bounds);
            TextRenderer.DrawText(e.Graphics, Items[e.Index].ToString(), Font, new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 12, e.Bounds.Height), Color.FromArgb(236, 238, 242), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F) return;
            using (Graphics g = Graphics.FromHwnd(Handle))
            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, Width - 2f, Height - 2f, 6f))
            using (SolidBrush br = new SolidBrush(Color.FromArgb(35, 38, 43)))
            using (Pen pen = new Pen((Focused || DroppedDown) ? Color.FromArgb(84, 91, 102) : Color.FromArgb(49, 53, 60), 1f))
            using (Pen arrowPen = new Pen(Color.FromArgb(142, 149, 160), 1.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(27, 29, 32));
                g.FillPath(br, path);
                g.DrawPath(pen, path);
                string txt = SelectedIndex >= 0 ? Items[SelectedIndex].ToString() : "";
                TextRenderer.DrawText(g, txt, Font, new Rectangle(9, 1, Width - 28, Height - 2), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                float ax = Width - 14f, ay = Height * 0.5f - 1.5f;
                g.DrawLines(arrowPen, new[] { new PointF(ax - 3.5f, ay), new PointF(ax, ay + 3.5f), new PointF(ax + 3.5f, ay) });
            }
        }
    }

    public class DarkNumberBox : Panel
    {
        private readonly TextBox innerBox;
        private readonly int minValue, maxValue, stepSize;
        private int currentValue;
        private bool suppressTextEvent;
        public event EventHandler ValueChanged;

        public int Value
        {
            get { return currentValue; }
            set { currentValue = Math.Max(minValue, Math.Min(maxValue, value)); suppressTextEvent = true; innerBox.Text = currentValue.ToString(); suppressTextEvent = false; }
        }

        public DarkNumberBox(int min, int max, int step, int initial, Font font)
        {
            minValue = min; maxValue = max; stepSize = step; currentValue = initial;
            BackColor = Color.FromArgb(35, 38, 43);
            innerBox = new TextBox { BorderStyle = BorderStyle.None, BackColor = BackColor, ForeColor = Color.FromArgb(236, 238, 242), Font = font, TextAlign = HorizontalAlignment.Center, Text = initial.ToString() };
            innerBox.GotFocus += (s, e) => Invalidate();
            innerBox.LostFocus += (s, e) => { CommitText(); Invalidate(); };
            innerBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitText(); }
                else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; SetUserValue(currentValue + (e.KeyCode == Keys.Up ? stepSize : -stepSize)); }
            };
            innerBox.MouseWheel += (s, e) => SetUserValue(currentValue + (e.Delta > 0 ? stepSize : -stepSize));
            Controls.Add(innerBox);
            Resize += (s, e) => { innerBox.Location = new Point(4, Math.Max(2, (Height - innerBox.PreferredHeight) / 2)); innerBox.Width = Math.Max(10, Width - 8); };
        }

        private void SetUserValue(int raw)
        {
            int c = Math.Max(minValue, Math.Min(maxValue, raw));
            suppressTextEvent = true; innerBox.Text = c.ToString(); suppressTextEvent = false;
            if (c != currentValue) { currentValue = c; if (ValueChanged != null) ValueChanged(this, EventArgs.Empty); }
        }

        public void CommitText()
        {
            if (suppressTextEvent) return;
            int parsed;
            if (int.TryParse(innerBox.Text.Trim(), out parsed)) SetUserValue(parsed);
            else { suppressTextEvent = true; innerBox.Text = currentValue.ToString(); suppressTextEvent = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(27, 29, 32));
            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, Width - 2f, Height - 2f, 6f))
            using (SolidBrush br = new SolidBrush(BackColor))
            using (Pen p = new Pen(innerBox.Focused ? Color.FromArgb(84, 91, 102) : Color.FromArgb(49, 53, 60), 1f))
            {
                e.Graphics.FillPath(br, path);
                e.Graphics.DrawPath(p, path);
            }
        }
    }

    public class GameBoostToastForm : Form
    {
        private static GameBoostToastForm activeToast;
        private readonly System.Windows.Forms.Timer closeTimer;
        private readonly string titleText, subText;
        private readonly Color dotColor;
        private readonly Font fTitle = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold);
        private readonly Font fSub = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private Bitmap toastIcon;

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams { get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x080000A8; return cp; } }

        private GameBoostToastForm(string title, string subtitle, Color dot)
        {
            titleText = title; subText = subtitle; dotColor = dot;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(308, 58);
            BackColor = Color.FromArgb(27, 29, 32);
            Opacity = 0.96;
            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(work.Right - Width - 16, work.Top + 16);
            try { using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.icon256.png")) if (rs != null) toastIcon = new Bitmap(rs); } catch { }
            using (GraphicsPath gp = UiDrawHelper.CreateRoundedRectPath(0, 0, Width, Height, 10f)) Region = new Region(gp);
            closeTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            closeTimer.Tick += (s, e) => { closeTimer.Stop(); Close(); };
            closeTimer.Start();
        }

        public static void ShowToast(string title, string subtitle, bool isActivated)
        {
            try
            {
                if (activeToast != null && !activeToast.IsDisposed) { activeToast.Close(); activeToast.Dispose(); activeToast = null; }
                activeToast = new GameBoostToastForm(title, subtitle, isActivated ? Color.FromArgb(50, 199, 89) : Color.FromArgb(115, 122, 134));
                activeToast.Show();
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            using (Pen bp = new Pen(Color.FromArgb(46, 50, 58), 1f))
            using (GraphicsPath gp = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, Width - 2f, Height - 2f, 10f))
                g.DrawPath(bp, gp);
            int tx = 16;
            if (toastIcon != null) { g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.DrawImage(toastIcon, 13, 12, 34, 34); tx = 56; }
            using (SolidBrush db = new SolidBrush(dotColor))
                g.FillEllipse(db, tx, 16, 7, 7);
            const TextFormatFlags fmt = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, titleText, fTitle, new Rectangle(tx + 12, 9, Width - tx - 22, 20), Color.FromArgb(236, 238, 242), fmt);
            TextRenderer.DrawText(g, subText, fSub, new Rectangle(tx, 29, Width - tx - 12, 20), Color.FromArgb(142, 149, 160), fmt);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (closeTimer != null) closeTimer.Dispose(); fTitle.Dispose(); fSub.Dispose(); if (toastIcon != null) { toastIcon.Dispose(); toastIcon = null; } }
            base.Dispose(disposing);
        }
    }

    public class DashboardForm : Form
    {
        private static readonly Color BgDark = Color.FromArgb(20, 21, 23), CardBg = Color.FromArgb(27, 29, 32), CardBorder = Color.FromArgb(39, 42, 47);
        private static readonly Color ControlBg = Color.FromArgb(35, 38, 43), ControlBorder = Color.FromArgb(49, 53, 60);
        private static readonly Color ActivePillBg = Color.FromArgb(232, 234, 238), ActivePillFg = Color.FromArgb(20, 21, 23);
        private static readonly Color AccentGreen = Color.FromArgb(46, 160, 67), StatusGood = Color.FromArgb(50, 199, 89), StatusWarn = Color.FromArgb(217, 155, 38), StatusErr = Color.FromArgb(229, 83, 75);
        private static readonly Color TextPrimary = Color.FromArgb(236, 238, 242), TextSecondary = Color.FromArgb(142, 149, 160), TextMuted = Color.FromArgb(104, 111, 122);
        private static readonly int[] PollRates = { 125, 250, 500, 1000 }, DefaultStages = { 400, 800, 1600, 3200, 6400 };
        private static readonly int[] IdleMins = { 1, 2, 3, 5, 10, 15 }, LowBatPcts = { 5, 10, 15, 20, 25, 30 }, RefreshSecs = { 10, 30, 60, 300 };

        private readonly TrayApplicationContext app;
        private readonly Font fontTitle = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold), fontBigPct = new Font("Segoe UI Semibold", 20f, FontStyle.Bold);
        private readonly Font fontSection = new Font("Segoe UI Semibold", 9.5f, FontStyle.Bold), fontBoldBtn = new Font("Segoe UI Semibold", 9f, FontStyle.Bold);
        private readonly Font fontRegular = new Font("Segoe UI", 9f, FontStyle.Regular), fontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular), fontStage = new Font("Segoe UI Semibold", 8.5f, FontStyle.Bold);
        private readonly Pen penCardBorder = new Pen(CardBorder, 1), penDivider = new Pen(Color.FromArgb(37, 40, 46), 1);

        private Icon formAppIcon;
        private Bitmap headerIconBmp;
        private bool isPopulating, hasPendingChanges, customGamesModified, excludedAppsModified, activeDpiEdited, stagesEdited, chromaEdited, currentBarCharging;
        private int currentBarPct, stagedPollingRate = 250, selectedStageIndex = 2;
        private Color selectedChromaColor = Color.FromArgb(68, 214, 44);
        private HashSet<string> stagedCustomGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> stagedExcludedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private Label lblDeviceTitle, lblConnectionBadge, lblBatteryBig, lblBatterySub, lblLastChargedCard, lblGameBoostStatus, lblChromaBrightnessVal, lblApplyStatus;
        private Panel pnlBatteryBar;
        private readonly DarkRoundButton[] btnPollRates = new DarkRoundButton[4], btnStages = new DarkRoundButton[5];
        private readonly DarkNumberBox[] numStages = new DarkNumberBox[5];
        private DarkSlider sldActiveDpi, sldChromaBrightness;
        private DarkNumberBox numActiveDpi;
        private DarkComboBox cmbThumbMode, cmbTiltMode, cmbIdleMinutes, cmbLowBatPct, cmbChromaEffect, cmbRefreshInterval;
        private DarkCheckBox chkSyncMonitor, chkGameBoost, chkNotifyBoostOn, chkNotifyBoostOff, chkThumbReverse, chkTiltReverse, chkLowBatRedRgb, chkAutoStart, chkStartMinimized;
        private DarkRoundButton btnGameModePill, btnManualGameMode, btnPickColor, btnApply;

        public DashboardForm(TrayApplicationContext context)
        {
            app = context;
            InitializeDashboardUi();
            RefreshFromContext(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fontTitle.Dispose(); fontBigPct.Dispose(); fontSection.Dispose(); fontBoldBtn.Dispose();
                fontRegular.Dispose(); fontSmall.Dispose(); fontStage.Dispose(); penCardBorder.Dispose(); penDivider.Dispose();
                if (headerIconBmp != null) { headerIconBmp.Dispose(); headerIconBmp = null; }
                if (formAppIcon != null) { formAppIcon.Dispose(); formAppIcon = null; }
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWin32.EnableDarkTitleBar(Handle);
        }

        private Label AddLabel(Control parent, string text, int x, int y, int w, int h, Color fg, Font f = null, ContentAlignment align = ContentAlignment.MiddleLeft)
        {
            Label l = new Label { Text = text, Location = new Point(x, y), Size = new Size(w, h), ForeColor = fg, Font = f ?? fontRegular, TextAlign = align, UseMnemonic = false };
            parent.Controls.Add(l);
            return l;
        }

        private DarkCheckBox AddCheck(Control parent, string text, int x, int y, int w, Color fg, EventHandler onChange = null)
        {
            DarkCheckBox c = new DarkCheckBox { Text = text, Location = new Point(x, y), Size = new Size(w, 20), ForeColor = fg, Font = fontRegular };
            c.CheckedChanged += onChange ?? ((s, e) => { if (!isPopulating) MarkPending(); });
            parent.Controls.Add(c);
            return c;
        }

        private DarkComboBox AddCombo(Control parent, int x, int y, int w, object[] items, EventHandler onChange = null)
        {
            DarkComboBox cb = new DarkComboBox { Location = new Point(x, y), Size = new Size(w, 28) };
            cb.Items.AddRange(items);
            cb.SelectedIndexChanged += onChange ?? ((s, e) => { if (!isPopulating) MarkPending(); });
            parent.Controls.Add(cb);
            return cb;
        }

        private DarkRoundButton AddSecBtn(Control parent, string text, int x, int y, int w, int h, Font f, EventHandler click)
        {
            DarkRoundButton b = new DarkRoundButton { Text = text, Location = new Point(x, y), Size = new Size(w, h), FillColor = ControlBg, BorderColor = ControlBorder, ForeColor = TextPrimary, Font = f, UseMnemonic = false };
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        private Panel CreateCard(int x, int y, int w, int h)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = CardBg };
            p.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(BgDark);
                using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, p.Width - 2f, p.Height - 2f, 10f))
                using (SolidBrush br = new SolidBrush(CardBg))
                {
                    e.Graphics.FillPath(br, path);
                    e.Graphics.DrawPath(penCardBorder, path);
                }
            };
            Controls.Add(p);
            return p;
        }

        private void PromptExe(bool isExclude)
        {
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "Executable Files (*.exe)|*.exe", Title = isExclude ? "Select an App (.exe) to Exclude from Game Mode" : "Select a Game (.exe) for Automatic 1000 Hz" })
            {
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                string proc = Path.GetFileNameWithoutExtension(ofd.FileName);
                if (string.IsNullOrEmpty(proc)) return;
                if (isExclude) { stagedCustomGames.Remove(proc); stagedExcludedApps.Add(proc); }
                else { stagedExcludedApps.Remove(proc); stagedCustomGames.Add(proc); }
                customGamesModified = excludedAppsModified = true;
                MarkPending((isExclude ? "Excluded " : "Added ") + proc + ".exe \u2014 click Apply to save");
            }
        }

        private void InitializeDashboardUi()
        {
            Text = "OpenProClickV2";
            ClientSize = new Size(860, 696);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = BgDark; ForeColor = TextPrimary; Font = fontRegular;
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                formAppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (formAppIcon != null) Icon = formAppIcon;
                using (Stream s = asm.GetManifestResourceStream("OpenProClickV2.icon256.png"))
                    headerIconBmp = s != null ? new Bitmap(s) : (formAppIcon != null ? formAppIcon.ToBitmap() : null);
            }
            catch { }

            const int leftX = 20, rightX = 437, halfW = 403, fullW = 820;

            // 1. HEADER
            Panel cardHero = CreateCard(leftX, 18, fullW, 88);
            Panel pnlHeroIcon = new Panel { Location = new Point(18, 16), Size = new Size(40, 40), BackColor = CardBg };
            pnlHeroIcon.Paint += (s, e) => { if (headerIconBmp != null) { e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic; e.Graphics.SmoothingMode = SmoothingMode.AntiAlias; e.Graphics.DrawImage(headerIconBmp, 0, 0, 40, 40); } };
            cardHero.Controls.Add(pnlHeroIcon);

            lblDeviceTitle = AddLabel(cardHero, "Razer Pro Click V2", 70, 14, 236, 24, TextPrimary, fontTitle);
            EventHandler toggleManual = (s, e) => { app.SetManualGameBoostFromUi(!app.ManualGameBoostEnabled); RefreshFromContext(false); };
            btnGameModePill = new DarkRoundButton { Text = "Game Mode \u00B7 Off", Location = new Point(312, 16), Size = new Size(142, 22), CornerRadius = 11, FillColor = ControlBg, BorderColor = ControlBorder, ForeColor = TextSecondary, DotColor = TextMuted, DotSize = 6, Font = fontSmall, UseMnemonic = false };
            btnGameModePill.Click += toggleManual;
            cardHero.Controls.Add(btnGameModePill);

            lblConnectionBadge = AddLabel(cardHero, "2.4 GHz Wireless \u00B7 Firmware v1.00", 70, 40, 380, 18, TextSecondary, fontSmall);
            lblBatterySub = AddLabel(cardHero, "Reading status\u2026", 462, 16, 238, 18, TextSecondary, fontSmall, ContentAlignment.MiddleRight);
            lblLastChargedCard = AddLabel(cardHero, "Last charged \u00B7 \u2014", 462, 40, 238, 18, TextMuted, fontSmall, ContentAlignment.MiddleRight);
            lblBatteryBig = AddLabel(cardHero, "--%", 706, 12, 96, 46, TextPrimary, fontBigPct, ContentAlignment.MiddleRight);

            pnlBatteryBar = new Panel { Location = new Point(18, 72), Size = new Size(fullW - 36, 4), BackColor = CardBg };
            pnlBatteryBar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int w = pnlBatteryBar.Width, h = pnlBatteryBar.Height, fillW = Math.Max(0, Math.Min(w, (int)Math.Round(currentBarPct / 100.0 * w)));
                Color col = currentBarCharging ? StatusGood : (currentBarPct <= 15 ? StatusErr : (currentBarPct <= 30 ? StatusWarn : AccentGreen));
                using (GraphicsPath bg = UiDrawHelper.CreateRoundedRectPath(0, 0, w - 1, h - 1, 2f))
                using (SolidBrush bgBr = new SolidBrush(Color.FromArgb(40, 44, 50))) e.Graphics.FillPath(bgBr, bg);
                if (fillW > 2)
                    using (GraphicsPath fg = UiDrawHelper.CreateRoundedRectPath(0, 0, fillW - 1, h - 1, 2f))
                    using (SolidBrush br = new SolidBrush(col)) e.Graphics.FillPath(br, fg);
            };
            cardHero.Controls.Add(pnlBatteryBar);

            // 2A. POLLING & GAME MODE
            Panel cardPoll = CreateCard(leftX, 120, halfW, 224);
            cardPoll.Paint += (s, e) => e.Graphics.DrawLine(penDivider, 18, 155, 385, 155);
            AddLabel(cardPoll, "Polling & Game Mode", 18, 14, 367, 18, TextSecondary, fontSection);
            for (int i = 0; i < 4; i++)
            {
                int rate = PollRates[i];
                DarkRoundButton btn = new DarkRoundButton { Text = rate + " Hz", Tag = rate, Location = new Point(18 + i * 93, 39), Size = new Size(86, 30), FillColor = ControlBg, BorderColor = ControlBorder, ForeColor = TextPrimary, Font = fontBoldBtn, UseMnemonic = false };
                btn.Click += (s, e) => { if (isPopulating) return; stagedPollingRate = (int)((DarkRoundButton)s).Tag; isPopulating = true; chkSyncMonitor.Checked = false; isPopulating = false; UpdatePollButtonHighlights(); MarkPending("Polling rate changed \u2014 click Apply to save"); };
                cardPoll.Controls.Add(btn);
                btnPollRates[i] = btn;
            }
            int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
            chkSyncMonitor = AddCheck(cardPoll, string.Format("Match display refresh ({0} Hz \u2192 {1} Hz)", dispHz, RazerHid.GetClosestSupportedRateForDisplay(dispHz)), 18, 81, 367, TextPrimary, (s, e) =>
            {
                if (isPopulating) return;
                if (chkSyncMonitor.Checked) { stagedPollingRate = RazerHid.GetClosestSupportedRateForDisplay(NativeWin32.GetPrimaryDisplayRefreshRate()); UpdatePollButtonHighlights(); }
                MarkPending();
            });
            chkGameBoost = AddCheck(cardPoll, "Automatic 1000 Hz in games", 18, 105, 367, TextPrimary);
            chkNotifyBoostOn = AddCheck(cardPoll, "Notify on start", 18, 129, 170, TextSecondary);
            chkNotifyBoostOff = AddCheck(cardPoll, "Notify on exit", 198, 129, 170, TextSecondary);

            lblGameBoostStatus = AddLabel(cardPoll, "Standby \u00B7 250 Hz", 18, 163, 248, 20, TextSecondary, fontSmall);
            lblGameBoostStatus.AutoEllipsis = true;
            btnManualGameMode = AddSecBtn(cardPoll, "Manual: Off", 275, 161, 110, 24, fontSmall, toggleManual);
            AddSecBtn(cardPoll, "Add game\u2026", 18, 190, 117, 24, fontSmall, (s, e) => PromptExe(false));
            AddSecBtn(cardPoll, "Exclude app\u2026", 143, 190, 117, 24, fontSmall, (s, e) => PromptExe(true));
            AddSecBtn(cardPoll, "Reset rules", 268, 190, 117, 24, fontSmall, (s, e) => { stagedCustomGames.Clear(); stagedExcludedApps.Clear(); customGamesModified = excludedAppsModified = true; MarkPending("Custom game rules cleared \u2014 click Apply to save"); });

            // 2B. SENSITIVITY
            Panel cardDpi = CreateCard(rightX, 120, halfW, 224);
            cardDpi.Paint += (s, e) => e.Graphics.DrawLine(penDivider, 18, 112, 385, 112);
            AddLabel(cardDpi, "Sensitivity", 18, 14, 367, 18, TextSecondary, fontSection);
            AddLabel(cardDpi, "Active DPI", 18, 44, 240, 20, TextPrimary);
            numActiveDpi = new DarkNumberBox(100, 30000, 50, 1600, fontBoldBtn) { Location = new Point(301, 39), Size = new Size(84, 28) };
            sldActiveDpi = new DarkSlider { Minimum = 100, Maximum = 30000, Step = 50, Value = 1600, BackColor = CardBg, Location = new Point(12, 77), Size = new Size(379, 24) };
            sldActiveDpi.ValueChanged += (s, e) => { if (isPopulating) return; isPopulating = true; numActiveDpi.Value = sldActiveDpi.Value; isPopulating = false; activeDpiEdited = true; MarkPending(); };
            numActiveDpi.ValueChanged += (s, e) => { if (isPopulating) return; isPopulating = true; sldActiveDpi.Value = numActiveDpi.Value; isPopulating = false; activeDpiEdited = true; MarkPending(); };
            cardDpi.Controls.Add(numActiveDpi);
            cardDpi.Controls.Add(sldActiveDpi);
            AddLabel(cardDpi, "Onboard stages", 18, 121, 367, 18, TextSecondary, fontSmall);

            for (int i = 0; i < 5; i++)
            {
                int idx = i, stgX = 18 + i * 75;
                DarkRoundButton btnStg = new DarkRoundButton { Text = (i + 1).ToString(), Tag = idx, Location = new Point(stgX, 147), Size = new Size(67, 26), FillColor = ControlBg, BorderColor = ControlBorder, ForeColor = TextSecondary, Font = fontStage, UseMnemonic = false };
                btnStg.Click += (s, e) => { if (isPopulating) return; selectedStageIndex = (int)((DarkRoundButton)s).Tag; UpdateStageButtonHighlights(); int v = numStages[selectedStageIndex].Value; isPopulating = true; numActiveDpi.Value = sldActiveDpi.Value = v; isPopulating = false; stagesEdited = activeDpiEdited = true; MarkPending(); };
                DarkNumberBox boxStg = new DarkNumberBox(100, 30000, 50, DefaultStages[i], fontRegular) { Location = new Point(stgX, 179), Size = new Size(67, 28) };
                boxStg.ValueChanged += (s, e) => { if (isPopulating) return; if (selectedStageIndex == idx) { isPopulating = true; numActiveDpi.Value = sldActiveDpi.Value = boxStg.Value; isPopulating = false; activeDpiEdited = true; } stagesEdited = true; MarkPending(); };
                cardDpi.Controls.Add(btnStg); cardDpi.Controls.Add(boxStg);
                btnStages[i] = btnStg; numStages[i] = boxStg;
            }
            UpdateStageButtonHighlights();

            // 3. BUTTONS
            Panel cardButtons = CreateCard(leftX, 358, fullW, 104);
            cardButtons.Paint += (s, e) => e.Graphics.DrawLine(penDivider, 410, 38, 410, 88);
            AddLabel(cardButtons, "Buttons", 18, 14, 380, 18, TextSecondary, fontSection);
            AddLabel(cardButtons, "Thumb buttons", 18, 38, 240, 20, TextPrimary);
            chkThumbReverse = AddCheck(cardButtons, "Invert", 326, 38, 66, TextSecondary);
            cmbThumbMode = AddCombo(cardButtons, 18, 62, 374, RazerHid.ButtonPairLabels);
            AddLabel(cardButtons, "Scroll wheel tilt", 428, 38, 240, 20, TextPrimary);
            chkTiltReverse = AddCheck(cardButtons, "Invert", 736, 38, 66, TextSecondary);
            cmbTiltMode = AddCombo(cardButtons, 428, 62, 374, RazerHid.ButtonPairLabels);

            // 4A. LIGHTING
            Panel cardChroma = CreateCard(leftX, 476, halfW, 154);
            AddLabel(cardChroma, "Lighting", 18, 14, 367, 18, TextSecondary, fontSection);
            AddLabel(cardChroma, "Effect", 18, 44, 62, 20, TextSecondary);
            cmbChromaEffect = AddCombo(cardChroma, 84, 39, 217, new object[] { "Off", "Spectrum Cycling", "Wave", "Static Color", "Breathing" }, (s, e) => { if (!isPopulating) { chromaEdited = true; MarkPending(); } });
            cmbChromaEffect.SelectedIndex = 1;
            btnPickColor = new DarkRoundButton { Text = "Color", Location = new Point(309, 39), Size = new Size(76, 28), FillColor = ControlBg, BorderColor = ControlBorder, ForeColor = TextPrimary, DotSize = 10, Font = fontSmall, UseMnemonic = false };
            UpdateColorSwatchButton();
            btnPickColor.Click += (s, e) =>
            {
                using (ColorDialog cd = new ColorDialog { Color = selectedChromaColor, FullOpen = true })
                    if (cd.ShowDialog(this) == DialogResult.OK) { selectedChromaColor = cd.Color; UpdateColorSwatchButton(); chromaEdited = true; MarkPending("Lighting color updated \u2014 click Apply to save"); }
            };
            cardChroma.Controls.Add(btnPickColor);
            AddLabel(cardChroma, "Brightness", 18, 82, 66, 20, TextSecondary);
            sldChromaBrightness = new DarkSlider { Minimum = 0, Maximum = 100, Step = 5, Value = 100, BackColor = CardBg, Location = new Point(84, 79), Size = new Size(257, 24) };
            sldChromaBrightness.ValueChanged += (s, e) => { if (isPopulating) return; lblChromaBrightnessVal.Text = sldChromaBrightness.Value + "%"; chromaEdited = true; MarkPending(); };
            cardChroma.Controls.Add(sldChromaBrightness);
            lblChromaBrightnessVal = AddLabel(cardChroma, "100%", 341, 82, 44, 20, TextPrimary, fontRegular, ContentAlignment.MiddleRight);
            chkLowBatRedRgb = AddCheck(cardChroma, "Red alert on low battery", 18, 116, 367, TextPrimary);

            // 4B. POWER & STARTUP
            Panel cardPower = CreateCard(rightX, 476, halfW, 154);
            AddLabel(cardPower, "Power & Startup", 18, 14, 367, 18, TextSecondary, fontSection);
            AddLabel(cardPower, "Sleep after", 18, 44, 70, 20, TextSecondary);
            cmbIdleMinutes = AddCombo(cardPower, 92, 39, 98, new object[] { "1 min", "2 min", "3 min", "5 min", "10 min", "15 min" });
            AddLabel(cardPower, "Low battery", 206, 44, 82, 20, TextSecondary);
            cmbLowBatPct = AddCombo(cardPower, 293, 39, 92, new object[] { "5%", "10%", "15%", "20%", "25%", "30%" });
            AddLabel(cardPower, "Poll every", 18, 82, 70, 20, TextSecondary);
            cmbRefreshInterval = AddCombo(cardPower, 92, 77, 293, new object[] { "10 seconds", "30 seconds", "1 minute", "5 minutes" });
            chkAutoStart = AddCheck(cardPower, "Launch at login", 18, 116, 170, TextPrimary);
            chkStartMinimized = AddCheck(cardPower, "Start in tray", 198, 116, 180, TextSecondary);

            // 5. FOOTER BAR
            const int barY = 644;
            AddSecBtn(this, "Refresh", leftX, barY, 92, 34, fontRegular, (s, e) => { SetStatusLabel("Refreshing\u2026", TextSecondary); app.TriggerAsyncBackgroundPoll(true, true, "Updated from device"); });
            lblApplyStatus = AddLabel(this, "Up to date", leftX + 104, barY + 7, 475, 20, TextMuted, fontSmall);
            lblApplyStatus.AutoEllipsis = true;
            AddSecBtn(this, "Reset", leftX + fullW - 226, barY, 96, 34, fontRegular, (s, e) => LoadDefaultsIntoForm());
            btnApply = new DarkRoundButton { Text = "Apply", Location = new Point(leftX + fullW - 120, barY), Size = new Size(120, 34), FillColor = AccentGreen, BorderColor = AccentGreen, ForeColor = Color.White, Font = fontBoldBtn, UseMnemonic = false };
            btnApply.Click += (s, e) => ApplyAllSettings();
            Controls.Add(btnApply);
            FormClosed += (s, e) => app.OnDashboardClosed();
        }

        private void UpdateColorSwatchButton()
        {
            if (btnPickColor != null) btnPickColor.DotColor = selectedChromaColor;
        }

        private void UpdateStageButtonHighlights()
        {
            for (int i = 0; i < 5; i++)
            {
                bool active = (i == selectedStageIndex);
                btnStages[i].FillColor = active ? ActivePillBg : ControlBg;
                btnStages[i].ForeColor = active ? ActivePillFg : TextSecondary;
                btnStages[i].BorderColor = active ? ActivePillBg : ControlBorder;
            }
        }

        private void UpdatePollButtonHighlights()
        {
            for (int i = 0; i < 4; i++)
            {
                bool active = (PollRates[i] == stagedPollingRate);
                btnPollRates[i].FillColor = active ? ActivePillBg : ControlBg;
                btnPollRates[i].ForeColor = active ? ActivePillFg : TextPrimary;
                btnPollRates[i].BorderColor = active ? ActivePillBg : ControlBorder;
            }
        }

        private void SetStatusLabel(string text, Color color) { if (lblApplyStatus != null) { lblApplyStatus.Text = text; lblApplyStatus.ForeColor = color; } }
        private void MarkPending(string msg = null) { hasPendingChanges = true; SetStatusLabel(msg ?? "Unsaved changes \u2014 click Apply to save", StatusWarn); }

        private void LoadDefaultsIntoForm()
        {
            isPopulating = true;
            try
            {
                stagedPollingRate = 250; chkSyncMonitor.Checked = false; chkGameBoost.Checked = chkNotifyBoostOn.Checked = chkNotifyBoostOff.Checked = true;
                UpdatePollButtonHighlights();
                stagedCustomGames.Clear(); stagedExcludedApps.Clear(); customGamesModified = excludedAppsModified = true;
                for (int i = 0; i < 5; i++) numStages[i].Value = DefaultStages[i];
                selectedStageIndex = 2; UpdateStageButtonHighlights();
                sldActiveDpi.Value = numActiveDpi.Value = 1600; activeDpiEdited = stagesEdited = true;
                cmbThumbMode.SelectedIndex = 2; chkThumbReverse.Checked = false;
                cmbTiltMode.SelectedIndex = 0; chkTiltReverse.Checked = false;
                cmbIdleMinutes.SelectedIndex = 0; cmbLowBatPct.SelectedIndex = 2;
                cmbChromaEffect.SelectedIndex = 1; selectedChromaColor = Color.FromArgb(68, 214, 44); UpdateColorSwatchButton();
                sldChromaBrightness.Value = 100; lblChromaBrightnessVal.Text = "100%"; chkLowBatRedRgb.Checked = chromaEdited = true;
                chkAutoStart.Checked = false; chkStartMinimized.Checked = true; cmbRefreshInterval.SelectedIndex = 1;
            }
            finally { isPopulating = false; }
            MarkPending("Defaults loaded \u2014 click Apply to write to device");
        }

        public void ShowStatusFromApp(string text)
        {
            if (IsDisposed || string.IsNullOrEmpty(text)) return;
            SetStatusLabel(text, TextSecondary);
        }

        private void ApplyAllSettings()
        {
            numActiveDpi.CommitText();
            for (int i = 0; i < 5; i++) numStages[i].CommitText();
            btnApply.Enabled = false;
            SetStatusLabel("Applying settings\u2026", TextSecondary);

            RazerDeviceStatus prev = app.CurrentStatus;
            bool doCustomGames = customGamesModified, doExcludedApps = excludedAppsModified;
            HashSet<string> gamesSnap = new HashSet<string>(stagedCustomGames, StringComparer.OrdinalIgnoreCase);
            HashSet<string> exclSnap = new HashSet<string>(stagedExcludedApps, StringComparer.OrdinalIgnoreCase);
            bool notifyOn = chkNotifyBoostOn.Checked, notifyOff = chkNotifyBoostOff.Checked;
            bool autoBoost = chkGameBoost.Checked, syncMon = chkSyncMonitor.Checked;
            int pollSnap = stagedPollingRate;
            bool doStages = stagesEdited, doActiveDpi = activeDpiEdited, doChroma = chromaEdited;
            int stageIdxOneBased = selectedStageIndex + 1, activeDpiVal = numActiveDpi.Value;
            int[] stageVals = new int[5];
            for (int i = 0; i < 5; i++) stageVals[i] = numStages[i].Value;
            int thumbIdx = cmbThumbMode.SelectedIndex, tiltIdx = cmbTiltMode.SelectedIndex;
            bool thumbRev = chkThumbReverse.Checked, tiltRev = chkTiltReverse.Checked;
            int idleIdx = cmbIdleMinutes.SelectedIndex, lowBatIdx = cmbLowBatPct.SelectedIndex;
            bool lowBatRed = chkLowBatRedRgb.Checked;
            int chromaIdx = cmbChromaEffect.SelectedIndex, chromaBright = sldChromaBrightness.Value;
            Color chromaCol = selectedChromaColor;
            bool startMin = chkStartMinimized.Checked, autoStart = chkAutoStart.Checked;
            int refreshIdx = cmbRefreshInterval.SelectedIndex;

            if (doCustomGames) { app.SetCustomGamesFromUi(gamesSnap); customGamesModified = false; }
            if (doExcludedApps) { app.SetExcludedAppsFromUi(exclSnap); excludedAppsModified = false; }
            app.SetGameBoostNotificationsFromUi(notifyOn, notifyOff);
            app.SetAutoGameBoostFromUi(autoBoost, false);
            app.SetSyncWithDisplayFromUi(syncMon, false);
            if (!syncMon) app.SetManualDesktopPollingRate(pollSnap, false);
            app.SetLowBatRedRgbFromUi(lowBatRed);
            if (doChroma && chromaIdx >= 0) app.SetPreferredChromaFromUi(chromaIdx, chromaCol, chromaBright);
            app.SetStartMinimizedFromUi(startMin, false);
            app.SetAutoStart(autoStart);
            if (refreshIdx >= 0) app.SetRefreshIntervalFromUi(RefreshSecs[refreshIdx]);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                Exception err = null;
                RazerDeviceStatus fresh = null;
                try
                {
                    if (doStages) RazerHid.SetDpiStages(stageIdxOneBased, stageVals);
                    if (doActiveDpi) RazerHid.SetDpi(activeDpiVal);
                    if (thumbIdx >= 0) RazerHid.SetButtonPairMode(true, thumbIdx + 1, thumbRev);
                    if (tiltIdx >= 0) RazerHid.SetButtonPairMode(false, tiltIdx + 1, tiltRev);
                    if (idleIdx >= 0)
                    {
                        int secs = IdleMins[idleIdx] * 60;
                        if (prev == null || prev.IdleTimeSeconds != secs) RazerHid.SetIdleTime(secs);
                    }
                    if (lowBatIdx >= 0)
                    {
                        int pct = LowBatPcts[lowBatIdx];
                        if (prev == null || prev.LowBatteryThresholdPercent != pct) RazerHid.SetLowBatteryThreshold(pct);
                    }
                    if (doChroma && chromaIdx >= 0)
                        RazerHid.SetChromaLighting(chromaIdx, chromaCol, (byte)Math.Round(chromaBright * 2.55));
                    fresh = RazerHid.GetStatus(true, prev);
                }
                catch (Exception ex) { err = ex; }

                if (IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (IsDisposed) return;
                        btnApply.Enabled = true;
                        if (err != null) { SetStatusLabel("Error: " + err.Message, StatusErr); return; }
                        stagesEdited = activeDpiEdited = chromaEdited = hasPendingChanges = false;
                        app.ApplyPolledStatusFromWorker(fresh);
                        RefreshFromContext(true);
                        bool isBt = app.CurrentStatus != null && app.CurrentStatus.IsBluetooth;
                        SetStatusLabel(isBt ? "Preferences saved (connect via 2.4 GHz or USB-C to write hardware settings)" : "Settings applied", isBt ? StatusWarn : StatusGood);
                    }));
                }
                catch { }
            });
        }

        public void RefreshFromContext(bool forceReloadSettings = false)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { try { BeginInvoke(new Action(() => RefreshFromContext(forceReloadSettings))); } catch { } return; }
            isPopulating = true;
            try
            {
                RazerDeviceStatus st = app.CurrentStatus;
                bool active = app.IsGameBoostActive;
                btnGameModePill.Text = active ? (app.ManualGameBoostEnabled ? "Game Mode \u00B7 Manual" : "Game Mode \u00B7 Auto") : "Game Mode \u00B7 Off";
                btnGameModePill.DotColor = active ? StatusGood : TextMuted;
                btnGameModePill.ForeColor = active ? TextPrimary : TextSecondary;
                btnGameModePill.BorderColor = active ? Color.FromArgb(48, 92, 58) : ControlBorder;

                btnManualGameMode.Text = app.ManualGameBoostEnabled ? "Manual: On" : "Manual: Off";
                btnManualGameMode.FillColor = app.ManualGameBoostEnabled ? ActivePillBg : ControlBg;
                btnManualGameMode.ForeColor = app.ManualGameBoostEnabled ? ActivePillFg : TextPrimary;
                btnManualGameMode.BorderColor = app.ManualGameBoostEnabled ? ActivePillBg : ControlBorder;

                lblGameBoostStatus.Text = app.ManualGameBoostEnabled ? "Active \u00B7 Manual (1000 Hz)"
                    : !app.AutoGameBoostEnabled ? "Automatic mode disabled"
                    : active ? ("Active \u00B7 " + app.ActiveGameName + " (1000 Hz)")
                    : string.Format("Standby \u00B7 {0} Hz desktop / 1000 Hz game", app.DesktopPollingRate);
                lblGameBoostStatus.ForeColor = active ? StatusGood : TextSecondary;
                lblLastChargedCard.Text = "Last charged \u00B7 " + (!string.IsNullOrEmpty(app.LastChargedTime) ? app.LastChargedTime : "\u2014");

                if (st == null)
                {
                    lblDeviceTitle.Text = "Razer Pro Click V2";
                    lblConnectionBadge.Text = "Disconnected \u00B7 Connect via 2.4 GHz, USB-C, or Bluetooth";
                    lblBatteryBig.Text = "--%"; lblBatteryBig.ForeColor = TextSecondary;
                    lblBatterySub.Text = "No device detected"; currentBarPct = 0; pnlBatteryBar.Invalidate();
                }
                else
                {
                    lblDeviceTitle.Text = st.DeviceName;
                    lblConnectionBadge.Text = st.IsBluetooth ? "Bluetooth LE \u00B7 Onboard profile"
                        : string.Format("{0} \u00B7 Firmware {1}", st.ConnectionMode, st.FirmwareVersion);
                    int shownPct = app.DisplayedBatteryPercent;
                    currentBarPct = shownPct; currentBarCharging = st.IsCharging; pnlBatteryBar.Invalidate();
                    lblBatteryBig.Text = shownPct + "%";
                    lblBatteryBig.ForeColor = st.IsCharging ? StatusGood : (shownPct <= 15 ? StatusErr : TextPrimary);
                    if (st.IsBluetooth) lblBatterySub.Text = "Bluetooth Battery Service";
                    else
                    {
                        string stateStr = (!st.IsAwake && st.BatteryRaw == 0) ? "Sleeping" : (st.IsCharging ? "Charging" : "Discharging");
                        string mvStr = st.BatteryMillivolts > 0 ? string.Format(" \u00B7 {0:F2} V", st.BatteryMillivolts / 1000.0) : "";
                        lblBatterySub.Text = stateStr + mvStr;
                    }
                }

                if (!forceReloadSettings && hasPendingChanges) return;
                hasPendingChanges = activeDpiEdited = stagesEdited = chromaEdited = customGamesModified = excludedAppsModified = false;
                stagedCustomGames = app.GetCustomGamesCopy(); stagedExcludedApps = app.GetExcludedAppsCopy();
                chkAutoStart.Checked = app.IsAutoStartEnabled(); chkStartMinimized.Checked = app.StartMinimized;
                chkSyncMonitor.Checked = app.SyncWithDisplayRefreshRate; chkGameBoost.Checked = app.AutoGameBoostEnabled;
                chkNotifyBoostOn.Checked = app.NotifyGameBoostOn; chkNotifyBoostOff.Checked = app.NotifyGameBoostOff;
                if (app.PreferredChromaEffect >= 0 && app.PreferredChromaEffect < cmbChromaEffect.Items.Count) cmbChromaEffect.SelectedIndex = app.PreferredChromaEffect;
                selectedChromaColor = app.PreferredChromaColor; UpdateColorSwatchButton();
                sldChromaBrightness.Value = Math.Max(0, Math.Min(100, app.PreferredChromaBrightness));
                lblChromaBrightnessVal.Text = sldChromaBrightness.Value + "%";
                chkLowBatRedRgb.Checked = app.LowBatRedRgbEnabled;
                int rIdx = Array.IndexOf(RefreshSecs, app.RefreshSeconds);
                cmbRefreshInterval.SelectedIndex = rIdx >= 0 ? rIdx : 1;
                stagedPollingRate = (st != null && !app.IsGameBoostActive && st.PollingRateHz > 0) ? st.PollingRateHz : app.DesktopPollingRate;
                UpdatePollButtonHighlights();

                if (st != null)
                {
                    if (st.DpiX >= 100 && st.DpiX <= 30000) sldActiveDpi.Value = numActiveDpi.Value = st.DpiX;
                    if (st.DpiStageCount > 0)
                    {
                        for (int i = 0; i < 5; i++) { int v = i < st.DpiStageCount ? st.DpiStages[i] : 1600; if (v >= 100 && v <= 30000) numStages[i].Value = v; }
                        if (st.ActiveDpiStage >= 1 && st.ActiveDpiStage <= 5) selectedStageIndex = st.ActiveDpiStage - 1;
                        UpdateStageButtonHighlights();
                    }
                    if (st.ThumbButtonsMode >= 1 && st.ThumbButtonsMode <= RazerHid.ButtonPairLabels.Length) cmbThumbMode.SelectedIndex = st.ThumbButtonsMode - 1;
                    chkThumbReverse.Checked = st.ThumbButtonsReversed;
                    if (st.TiltWheelMode >= 1 && st.TiltWheelMode <= RazerHid.ButtonPairLabels.Length) cmbTiltMode.SelectedIndex = st.TiltWheelMode - 1;
                    chkTiltReverse.Checked = st.TiltWheelReversed;
                    int mIdx = Array.IndexOf(IdleMins, (int)Math.Round(st.IdleTimeSeconds / 60.0));
                    if (mIdx >= 0) cmbIdleMinutes.SelectedIndex = mIdx;
                    int pIdx = Array.IndexOf(LowBatPcts, st.LowBatteryThresholdPercent);
                    if (pIdx >= 0) cmbLowBatPct.SelectedIndex = pIdx;
                }
            }
            finally { isPopulating = false; }
        }
    }

    public class TrayApplicationContext : ApplicationContext
    {
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "OpenProClickV2", LegacyRunValueName = "RazerProClickV2Tray", AppConfigRegPath = @"Software\RazerProClickV2Tray";

        private NotifyIcon notifyIcon;
        private ContextMenuStrip contextMenu;
        private ToolStripMenuItem lblHeader, lblBattery, lblLastCharged, lblDetails, lblGameState;
        private ToolStripMenuItem autoStartTopItem, autoStartSubItem, startMinimizedSubItem, manualGameBoostItem, gameBoostToggleItem, notifyBoostOnItem, notifyBoostOffItem, syncDisplayRateItem;
        private readonly Dictionary<int, ToolStripMenuItem> rateItems = new Dictionary<int, ToolStripMenuItem>(), dpiItems = new Dictionary<int, ToolStripMenuItem>(), idleItems = new Dictionary<int, ToolStripMenuItem>(), lowBatItems = new Dictionary<int, ToolStripMenuItem>(), thumbBtnItems = new Dictionary<int, ToolStripMenuItem>(), tiltWheelItems = new Dictionary<int, ToolStripMenuItem>(), refreshItems = new Dictionary<int, ToolStripMenuItem>();

        private System.Windows.Forms.Timer refreshTimer;
        private IntPtr winEventHook, lastCheckedFgHwnd, lastIconHandle;
        private NativeWin32.WinEventDelegate winEventDelegate;
        private int isPollingInFlight, lastIconPct = -999, lastValidBattery = -1;
        private bool lastIconCharging, lastIconAwake, lastIconBoost, isLowBatteryRgbActive, cachedAutoStartEnabled, isGameBoostActive;
        private Icon currentManagedIcon;
        private readonly Font trayIconFont = new Font("Tahoma", 8f, FontStyle.Bold, GraphicsUnit.Pixel);
        private RazerDeviceStatus lastStatus;
        private SynchronizationContext uiSyncContext;
        private DashboardForm dashboardForm;

        private int desktopPollingRate = 250, refreshSeconds = 30, preferredChromaEffect = 1, preferredChromaBrightness = 100;
        private bool manualGameBoostEnabled = false, autoGameBoostEnabled = true, notifyGameBoostOn = true, notifyGameBoostOff = true, syncWithDisplayRefreshRate, startMinimized = true, lowBatRedRgbEnabled = true, hasExistingPrefs, trayHintShown;
        private Color preferredChromaColor = Color.FromArgb(68, 214, 44);
        private string lastChargedTime = "", activeGameName;
        private DateTime lastChargedWriteUtc = DateTime.MinValue;
        private HashSet<string> customGameExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> excludedAppExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public RazerDeviceStatus CurrentStatus { get { return lastStatus; } }
        public int DisplayedBatteryPercent { get { return (lastStatus != null && (lastStatus.IsAwake || lastValidBattery < 0)) ? lastStatus.BatteryPercent : Math.Max(0, lastValidBattery); } }
        public int DesktopPollingRate { get { return desktopPollingRate; } }
        public int RefreshSeconds { get { return refreshSeconds; } }
        public bool ManualGameBoostEnabled { get { return manualGameBoostEnabled; } }
        public bool AutoGameBoostEnabled { get { return autoGameBoostEnabled; } }
        public bool NotifyGameBoostOn { get { return notifyGameBoostOn; } }
        public bool NotifyGameBoostOff { get { return notifyGameBoostOff; } }
        public bool SyncWithDisplayRefreshRate { get { return syncWithDisplayRefreshRate; } }
        public bool StartMinimized { get { return startMinimized; } }
        public int PreferredChromaEffect { get { return preferredChromaEffect; } }
        public Color PreferredChromaColor { get { return preferredChromaColor; } }
        public int PreferredChromaBrightness { get { return preferredChromaBrightness; } }
        public bool LowBatRedRgbEnabled { get { return lowBatRedRgbEnabled; } }
        public bool IsGameBoostActive { get { return isGameBoostActive; } }
        public string ActiveGameName { get { return activeGameName; } }
        public string LastChargedTime { get { return lastChargedTime; } }
        public bool IsAutoStartEnabled() { return cachedAutoStartEnabled; }
        public HashSet<string> GetCustomGamesCopy() { return new HashSet<string>(customGameExecutables, StringComparer.OrdinalIgnoreCase); }
        public HashSet<string> GetExcludedAppsCopy() { return new HashSet<string>(excludedAppExecutables, StringComparer.OrdinalIgnoreCase); }

        public TrayApplicationContext(bool? forceShowGui)
        {
            WindowsFormsSynchronizationContext.AutoInstall = true;
            uiSyncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(uiSyncContext);

            LoadPreferences();
            cachedAutoStartEnabled = QueryAutoStartRegistry();
            if (syncWithDisplayRefreshRate)
                desktopPollingRate = RazerHid.GetClosestSupportedRateForDisplay(NativeWin32.GetPrimaryDisplayRefreshRate());

            BuildTrayMenu();
            UpdateIconIfChanged(0, false, false);

            refreshTimer = new System.Windows.Forms.Timer { Interval = Math.Max(5, refreshSeconds) * 1000 };
            refreshTimer.Tick += (s, e) => TriggerAsyncBackgroundPoll();
            refreshTimer.Start();

            winEventDelegate = new NativeWin32.WinEventDelegate(OnForegroundWindowChanged);
            winEventHook = NativeWin32.SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, winEventDelegate, 0, 0, 0x0002);
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            bool showNow = forceShowGui.HasValue ? forceShowGui.Value : (!hasExistingPrefs || !startMinimized);
            if (!hasExistingPrefs) SavePreferences();
            if (showNow) ShowDashboard();
            else NativeWin32.TrimProcessMemory();

            int initRate = desktopPollingRate;
            CheckGameAndDisplayActivity(IntPtr.Zero, false);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int v;
                if (!isGameBoostActive) RazerHid.SetPollingRate(initRate, out v);
                TriggerAsyncBackgroundPoll(true, true);
            });
        }

        public void OnDashboardClosed()
        {
            dashboardForm = null;
            if (!trayHintShown)
            {
                trayHintShown = true;
                SavePreferences();
                GameBoostToastForm.ShowToast("Running in System Tray", "Click the tray battery icon anytime to reopen", true);
            }
            NativeWin32.TrimProcessMemory();
        }
        public void ShowDashboardThreadSafe() { if (uiSyncContext != null) uiSyncContext.Post(_ => ShowDashboard(), null); }
        public void ApplyPolledStatusFromWorker(RazerDeviceStatus st) { ApplyPolledStatusToUi(st); }

        public void ShowDashboard()
        {
            if (dashboardForm == null || dashboardForm.IsDisposed) dashboardForm = new DashboardForm(this);
            else dashboardForm.RefreshFromContext(true);
            if (!dashboardForm.Visible) dashboardForm.Show();
            if (dashboardForm.WindowState == FormWindowState.Minimized) dashboardForm.WindowState = FormWindowState.Normal;
            dashboardForm.BringToFront();
            dashboardForm.Activate();
            TriggerAsyncBackgroundPoll(true, false);
        }

        public void TriggerAsyncBackgroundPoll(bool forceFull = false, bool forceReloadForm = false, string statusMsg = null)
        {
            if (Interlocked.CompareExchange(ref isPollingInFlight, 1, 0) != 0)
            {
                if (forceFull)
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        RazerDeviceStatus st = RazerHid.GetStatus(true, lastStatus);
                        if (uiSyncContext != null) uiSyncContext.Post(__ => FinishAsyncPollOnUi(st, forceReloadForm, statusMsg), null);
                    });
                return;
            }
            bool full = forceFull || (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible);
            RazerDeviceStatus prev = lastStatus;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RazerDeviceStatus st = RazerHid.GetStatus(full, prev);
                    if (uiSyncContext != null) uiSyncContext.Post(__ => FinishAsyncPollOnUi(st, forceReloadForm, statusMsg), null);
                }
                finally { Interlocked.Exchange(ref isPollingInFlight, 0); }
            });
        }

        private void FinishAsyncPollOnUi(RazerDeviceStatus st, bool forceReloadForm, string statusMsg)
        {
            ApplyPolledStatusToUi(st);
            if (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible)
            {
                if (forceReloadForm) dashboardForm.RefreshFromContext(true);
                if (!string.IsNullOrEmpty(statusMsg)) dashboardForm.ShowStatusFromApp(statusMsg);
            }
        }

        private void RunMenuHidAsync(Func<bool> work, Action onSuccess)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                if (work() && uiSyncContext != null) uiSyncContext.Post(__ => onSuccess(), null);
            });
        }

        private void ReEvaluateGames() { GameDetector.ClearCache(); lastCheckedFgHwnd = IntPtr.Zero; SavePreferences(); CheckGameAndDisplayActivity(IntPtr.Zero, true); }
        public void SetCustomGamesFromUi(HashSet<string> games) { customGameExecutables = new HashSet<string>(games, StringComparer.OrdinalIgnoreCase); ReEvaluateGames(); }
        public void SetExcludedAppsFromUi(HashSet<string> apps) { excludedAppExecutables = new HashSet<string>(apps, StringComparer.OrdinalIgnoreCase); ReEvaluateGames(); }

        public void SetGameBoostNotificationsFromUi(bool on, bool off)
        {
            notifyGameBoostOn = on; notifyGameBoostOff = off;
            if (notifyBoostOnItem != null) notifyBoostOnItem.Checked = on;
            if (notifyBoostOffItem != null) notifyBoostOffItem.Checked = off;
            SavePreferences();
        }

        public void SetSyncWithDisplayFromUi(bool enabled, bool refreshUi = true)
        {
            syncWithDisplayRefreshRate = enabled;
            if (syncDisplayRateItem != null) syncDisplayRateItem.Checked = enabled;
            if (enabled)
            {
                desktopPollingRate = RazerHid.GetClosestSupportedRateForDisplay(NativeWin32.GetPrimaryDisplayRefreshRate());
                SavePreferences();
                if (!isGameBoostActive) ApplyPollingRateAsync(desktopPollingRate);
                else if (refreshUi) TriggerAsyncBackgroundPoll();
            }
            else SavePreferences();
        }

        public void SetManualGameBoostFromUi(bool enabled)
        {
            manualGameBoostEnabled = enabled;
            if (manualGameBoostItem != null) manualGameBoostItem.Checked = enabled;
            SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, false);
            TriggerAsyncBackgroundPoll();
        }

        public void SetAutoGameBoostFromUi(bool enabled, bool refreshUi = true)
        {
            autoGameBoostEnabled = enabled;
            if (gameBoostToggleItem != null) gameBoostToggleItem.Checked = enabled;
            lastCheckedFgHwnd = IntPtr.Zero; SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
            if (refreshUi) TriggerAsyncBackgroundPoll();
        }

        public void SetStartMinimizedFromUi(bool enabled, bool updateRegistry = true)
        {
            startMinimized = enabled;
            if (startMinimizedSubItem != null) startMinimizedSubItem.Checked = enabled;
            SavePreferences();
            if (updateRegistry && cachedAutoStartEnabled) SetAutoStart(true);
        }

        public void SetPreferredChromaFromUi(int effectIdx, Color col, int brightnessPct)
        {
            preferredChromaEffect = effectIdx; preferredChromaColor = col;
            preferredChromaBrightness = Math.Max(0, Math.Min(100, brightnessPct));
            isLowBatteryRgbActive = false; SavePreferences();
        }

        public void SetLowBatRedRgbFromUi(bool enabled)
        {
            lowBatRedRgbEnabled = enabled;
            if (!enabled && isLowBatteryRgbActive)
            {
                isLowBatteryRgbActive = false;
                int eff = preferredChromaEffect; Color col = preferredChromaColor; byte b = (byte)Math.Round(preferredChromaBrightness * 2.55);
                ThreadPool.QueueUserWorkItem(_ => RazerHid.SetChromaLighting(eff, col, b));
            }
            SavePreferences();
        }

        public void SetRefreshIntervalFromUi(int newSec)
        {
            refreshSeconds = newSec;
            refreshTimer.Interval = newSec * 1000;
            SetChecked(refreshItems, newSec);
            SavePreferences();
        }

        private void PromptExe(bool isExclude)
        {
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "Executable Files (*.exe)|*.exe", Title = isExclude ? "Select a Desktop App (.exe) to Never Trigger Game Boost" : "Select a Game Executable to Trigger 1000 Hz Polling Rate" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                string proc = Path.GetFileNameWithoutExtension(ofd.FileName);
                if (string.IsNullOrEmpty(proc)) return;
                if (isExclude) { customGameExecutables.Remove(proc); excludedAppExecutables.Add(proc); }
                else { excludedAppExecutables.Remove(proc); customGameExecutables.Add(proc); }
                ReEvaluateGames();
            }
        }

        private void OnForegroundWindowChanged(IntPtr hook, uint ev, IntPtr hwnd, int idObj, int idChild, uint thr, uint time)
        {
            if (idObj != 0 || hwnd == IntPtr.Zero || hwnd == lastCheckedFgHwnd) return;
            lastCheckedFgHwnd = hwnd;
            CheckGameAndDisplayActivity(hwnd, false);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e) { CheckGameAndDisplayActivity(IntPtr.Zero, true); }

        private static bool ReadRegBool(RegistryKey k, string name, bool def) { object v = k.GetValue(name); return v is int ? ((int)v != 0) : def; }
        private static int ReadRegInt(RegistryKey k, string name, int def) { object v = k.GetValue(name); return v is int ? (int)v : def; }
        private static void ReadRegSet(RegistryKey k, string name, HashSet<string> target)
        {
            string s = k.GetValue(name) as string;
            if (!string.IsNullOrEmpty(s)) foreach (string p in s.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)) target.Add(p.Trim());
        }
        private static void WriteRegSet(RegistryKey k, string name, HashSet<string> src)
        {
            string[] arr = new string[src.Count]; src.CopyTo(arr);
            k.SetValue(name, string.Join(";", arr), RegistryValueKind.String);
        }

        private void LoadPreferences()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(AppConfigRegPath, false))
                {
                    if (k == null) return;
                    hasExistingPrefs = k.GetValue("StartMinimized") != null;
                    trayHintShown = ReadRegBool(k, "TrayHintShown", false);
                    int pr = ReadRegInt(k, "PreferredPollingRate", desktopPollingRate);
                    if (pr == 125 || pr == 250 || pr == 500 || pr == 1000) desktopPollingRate = pr;
                    int rs = ReadRegInt(k, "RefreshSeconds", refreshSeconds);
                    if (rs >= 5) refreshSeconds = rs;
                    manualGameBoostEnabled = ReadRegBool(k, "ManualGameBoost", manualGameBoostEnabled);
                    autoGameBoostEnabled = ReadRegBool(k, "AutoGameBoost", autoGameBoostEnabled);
                    notifyGameBoostOn = ReadRegBool(k, "NotifyGameBoostOn", notifyGameBoostOn);
                    notifyGameBoostOff = ReadRegBool(k, "NotifyGameBoostOff", notifyGameBoostOff);
                    syncWithDisplayRefreshRate = ReadRegBool(k, "SyncDisplayRefresh", syncWithDisplayRefreshRate);
                    startMinimized = ReadRegBool(k, "StartMinimized", startMinimized);
                    preferredChromaEffect = ReadRegInt(k, "ChromaEffect", preferredChromaEffect);
                    object cc = k.GetValue("ChromaColor"); if (cc is int) preferredChromaColor = Color.FromArgb((int)cc);
                    preferredChromaBrightness = Math.Max(0, Math.Min(100, ReadRegInt(k, "ChromaBrightness", preferredChromaBrightness)));
                    lowBatRedRgbEnabled = ReadRegBool(k, "LowBatRedRgb", lowBatRedRgbEnabled);
                    string lct = k.GetValue("LastChargedTime") as string; if (!string.IsNullOrEmpty(lct)) lastChargedTime = lct;
                    ReadRegSet(k, "CustomGames", customGameExecutables);
                    ReadRegSet(k, "ExcludedApps", excludedAppExecutables);
                }
            }
            catch { }
        }

        private void SavePreferences()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(AppConfigRegPath))
                {
                    if (k == null) return;
                    k.SetValue("PreferredPollingRate", desktopPollingRate, RegistryValueKind.DWord);
                    k.SetValue("RefreshSeconds", refreshSeconds, RegistryValueKind.DWord);
                    k.SetValue("ManualGameBoost", manualGameBoostEnabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("AutoGameBoost", autoGameBoostEnabled ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("NotifyGameBoostOn", notifyGameBoostOn ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("NotifyGameBoostOff", notifyGameBoostOff ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("SyncDisplayRefresh", syncWithDisplayRefreshRate ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("StartMinimized", startMinimized ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("TrayHintShown", trayHintShown ? 1 : 0, RegistryValueKind.DWord);
                    k.SetValue("ChromaEffect", preferredChromaEffect, RegistryValueKind.DWord);
                    k.SetValue("ChromaColor", preferredChromaColor.ToArgb(), RegistryValueKind.DWord);
                    k.SetValue("ChromaBrightness", preferredChromaBrightness, RegistryValueKind.DWord);
                    k.SetValue("LowBatRedRgb", lowBatRedRgbEnabled ? 1 : 0, RegistryValueKind.DWord);
                    if (!string.IsNullOrEmpty(lastChargedTime)) k.SetValue("LastChargedTime", lastChargedTime, RegistryValueKind.String);
                    WriteRegSet(k, "CustomGames", customGameExecutables);
                    WriteRegSet(k, "ExcludedApps", excludedAppExecutables);
                }
            }
            catch { }
        }

        private void ApplyPollingRateAsync(int targetHz)
        {
            ThreadPool.QueueUserWorkItem(_ =>
            {
                int v;
                if (RazerHid.SetPollingRate(targetHz, out v))
                {
                    if (lastStatus != null) lastStatus.PollingRateHz = v;
                    if (uiSyncContext != null) uiSyncContext.Post(__ => ApplyPolledStatusToUi(lastStatus), null);
                }
            });
        }

        private void ShowGameBoostNotification(bool activated, string gameName)
        {
            if ((activated && !notifyGameBoostOn) || (!activated && !notifyGameBoostOff) || uiSyncContext == null) return;
            uiSyncContext.Post(_ => GameBoostToastForm.ShowToast(
                activated ? "Game Mode \u00B7 1000 Hz" : ("Desktop Mode \u00B7 " + desktopPollingRate + " Hz"),
                activated ? ("Active: " + gameName) : "Standard polling rate restored", activated), null);
        }

        private void CheckGameAndDisplayActivity(IntPtr fgHwndHint, bool checkDisplay)
        {
            try
            {
                if (checkDisplay && syncWithDisplayRefreshRate && !isGameBoostActive)
                {
                    int target = RazerHid.GetClosestSupportedRateForDisplay(NativeWin32.GetPrimaryDisplayRefreshRate());
                    if (target != desktopPollingRate) { desktopPollingRate = target; ApplyPollingRateAsync(desktopPollingRate); }
                }
                if (manualGameBoostEnabled)
                {
                    if (!isGameBoostActive)
                    {
                        isGameBoostActive = true; activeGameName = "Manual";
                        ApplyPollingRateAsync(1000); ShowGameBoostNotification(true, "Manual Mode");
                    }
                    else
                    {
                        activeGameName = "Manual";
                        if (lblGameState != null) lblGameState.Text = "Game Mode: ACTIVE (Manual 1000 Hz)";
                    }
                    return;
                }
                if (!autoGameBoostEnabled)
                {
                    if (isGameBoostActive) { isGameBoostActive = false; activeGameName = null; ApplyPollingRateAsync(desktopPollingRate); ShowGameBoostNotification(false, null); }
                    return;
                }
                string detected;
                bool active = GameDetector.IsForegroundGameActive(customGameExecutables, excludedAppExecutables, out detected);
                if (active && !isGameBoostActive)
                {
                    isGameBoostActive = true; activeGameName = detected;
                    ApplyPollingRateAsync(1000); ShowGameBoostNotification(true, detected);
                }
                else if (active)
                {
                    activeGameName = detected;
                    if (lblGameState != null) lblGameState.Text = "Game Boost: ACTIVE (1000 Hz - " + activeGameName + ")";
                }
                else if (isGameBoostActive)
                {
                    isGameBoostActive = false; activeGameName = null;
                    ApplyPollingRateAsync(desktopPollingRate); ShowGameBoostNotification(false, null);
                }
            }
            catch { }
        }

        private bool QueryAutoStartRegistry()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                    return k != null && (!string.IsNullOrEmpty(k.GetValue(RunValueName) as string) || !string.IsNullOrEmpty(k.GetValue(LegacyRunValueName) as string));
            }
            catch { return false; }
        }

        public void SetAutoStart(bool enable)
        {
            string val = "\"" + Application.ExecutablePath + "\"" + (startMinimized ? " --tray" : "");
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (k == null) return;
                    k.DeleteValue(LegacyRunValueName, false);
                    if (enable) { if (!string.Equals(k.GetValue(RunValueName) as string, val, StringComparison.Ordinal)) k.SetValue(RunValueName, val, RegistryValueKind.String); }
                    else k.DeleteValue(RunValueName, false);
                }
                cachedAutoStartEnabled = QueryAutoStartRegistry();
                if (autoStartTopItem != null) autoStartTopItem.Checked = cachedAutoStartEnabled;
                if (autoStartSubItem != null) autoStartSubItem.Checked = cachedAutoStartEnabled;
            }
            catch (Exception ex) { MessageBox.Show("Failed to update Auto-Start setting:\n" + ex.Message, "OpenProClickV2", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }

        public void SetManualDesktopPollingRate(int rate, bool refreshUi = true)
        {
            syncWithDisplayRefreshRate = false;
            if (syncDisplayRateItem != null) syncDisplayRateItem.Checked = false;
            desktopPollingRate = rate; SavePreferences();
            if (!isGameBoostActive) ApplyPollingRateAsync(rate);
            else if (refreshUi) ApplyPolledStatusToUi(lastStatus);
        }

        private static void SetChecked(Dictionary<int, ToolStripMenuItem> map, int activeKey)
        {
            foreach (KeyValuePair<int, ToolStripMenuItem> kv in map) kv.Value.Checked = (kv.Key == activeKey);
        }

        private static ToolStripMenuItem AddMenuItem(ToolStripItemCollection col, string text, EventHandler click = null, bool enabled = true, bool isChecked = false, object tag = null)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text) { Enabled = enabled, Checked = isChecked, Tag = tag };
            if (click != null) it.Click += click;
            col.Add(it);
            return it;
        }

        private void BuildTrayMenu()
        {
            notifyIcon = new NotifyIcon { Visible = true };
            contextMenu = new ContextMenuStrip { ShowImageMargin = true };
            ToolStripMenuItem openIt = AddMenuItem(contextMenu.Items, "Open Control Center...", (s, e) => ShowDashboard());
            openIt.Font = new Font(contextMenu.Font, FontStyle.Bold);
            contextMenu.Items.Add(new ToolStripSeparator());

            lblHeader = AddMenuItem(contextMenu.Items, "Razer Pro Click V2", null, false);
            lblBattery = AddMenuItem(contextMenu.Items, "Battery: Reading...", null, false);
            lblLastCharged = AddMenuItem(contextMenu.Items, "Last Charged: --", null, false);
            lblDetails = AddMenuItem(contextMenu.Items, "Polling: -- Hz | DPI: ----", null, false);
            lblGameState = AddMenuItem(contextMenu.Items, "Game Boost: Standby", null, false);
            contextMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem pollMenu = AddMenuItem(contextMenu.Items, "Polling Rate");
            int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
            syncDisplayRateItem = AddMenuItem(pollMenu.DropDownItems, string.Format("Match Display Refresh ({0} Hz Monitor -> {1} Hz)", dispHz, RazerHid.GetClosestSupportedRateForDisplay(dispHz)), (s, e) => SetSyncWithDisplayFromUi(!syncWithDisplayRefreshRate), true, syncWithDisplayRefreshRate);
            pollMenu.DropDownItems.Add(new ToolStripSeparator());
            foreach (int rate in new[] { 125, 250, 500, 1000 })
            {
                string lbl = rate == 250 ? "250 Hz (4ms - Recommended / 240Hz Sync)" : string.Format("{0} Hz ({1}ms)", rate, 1000 / rate);
                rateItems[rate] = AddMenuItem(pollMenu.DropDownItems, lbl, (s, e) => SetManualDesktopPollingRate((int)((ToolStripMenuItem)s).Tag), true, false, rate);
            }

            ToolStripMenuItem gameMenu = AddMenuItem(contextMenu.Items, "Gaming Activity Boost (Auto 1000 Hz)");
            manualGameBoostItem = AddMenuItem(gameMenu.DropDownItems, "Manual Game Mode (Force 1000 Hz)", (s, e) => SetManualGameBoostFromUi(!manualGameBoostEnabled), true, manualGameBoostEnabled);
            gameBoostToggleItem = AddMenuItem(gameMenu.DropDownItems, "Auto-Maximize to 1000 Hz When Any Game Launches", (s, e) => SetAutoGameBoostFromUi(!autoGameBoostEnabled), true, autoGameBoostEnabled);
            notifyBoostOnItem = AddMenuItem(gameMenu.DropDownItems, "Notify When Game Boost Activates", (s, e) => SetGameBoostNotificationsFromUi(!notifyGameBoostOn, notifyGameBoostOff), true, notifyGameBoostOn);
            notifyBoostOffItem = AddMenuItem(gameMenu.DropDownItems, "Notify When Game Boost Disables", (s, e) => SetGameBoostNotificationsFromUi(notifyGameBoostOn, !notifyGameBoostOff), true, notifyGameBoostOff);
            gameMenu.DropDownItems.Add(new ToolStripSeparator());
            AddMenuItem(gameMenu.DropDownItems, "Add Custom Game Executable (.exe)...", (s, e) => PromptExe(false));
            AddMenuItem(gameMenu.DropDownItems, "Exclude Desktop App (.exe)...", (s, e) => PromptExe(true));
            AddMenuItem(gameMenu.DropDownItems, "Reset Custom & Excluded App Lists", (s, e) => { customGameExecutables.Clear(); excludedAppExecutables.Clear(); ReEvaluateGames(); });

            ToolStripMenuItem dpiMenu = AddMenuItem(contextMenu.Items, "DPI Sensitivity");
            foreach (int dpi in new[] { 400, 800, 1200, 1600, 2400, 2600, 3200, 6400 })
                dpiItems[dpi] = AddMenuItem(dpiMenu.DropDownItems, dpi + " DPI", (s, e) => { int d = (int)((ToolStripMenuItem)s).Tag; RunMenuHidAsync(() => RazerHid.SetDpi(d), () => TriggerAsyncBackgroundPoll()); }, true, false, dpi);

            ToolStripMenuItem idleMenu = AddMenuItem(contextMenu.Items, "Sleep Timeout (Idle)");
            foreach (int mins in new[] { 1, 2, 3, 5, 10, 15 })
            {
                int secs = mins * 60;
                idleItems[secs] = AddMenuItem(idleMenu.DropDownItems, mins == 1 ? "1 Minute" : mins + " Minutes", (s, e) => { int t = (int)((ToolStripMenuItem)s).Tag; RunMenuHidAsync(() => RazerHid.SetIdleTime(t), () => { if (lastStatus != null) lastStatus.IdleTimeSeconds = t; ApplyPolledStatusToUi(lastStatus); }); }, true, false, secs);
            }

            ToolStripMenuItem lowBatMenu = AddMenuItem(contextMenu.Items, "Low Battery Threshold");
            foreach (int pct in new[] { 5, 10, 15, 20, 25, 30 })
                lowBatItems[pct] = AddMenuItem(lowBatMenu.DropDownItems, pct + "%", (s, e) => { int p = (int)((ToolStripMenuItem)s).Tag; RunMenuHidAsync(() => RazerHid.SetLowBatteryThreshold(p), () => { if (lastStatus != null) lastStatus.LowBatteryThresholdPercent = p; ApplyPolledStatusToUi(lastStatus); }); }, true, false, pct);

            ToolStripMenuItem thumbMenu = AddMenuItem(contextMenu.Items, "Thumb Side Buttons (Buttons 4 & 5)");
            ToolStripMenuItem tiltMenu = AddMenuItem(contextMenu.Items, "Wheel Tilt Buttons (Left & Right Tilt)");
            for (int i = 0; i < RazerHid.ButtonPairLabels.Length; i++)
            {
                int m = i + 1;
                thumbBtnItems[m] = AddMenuItem(thumbMenu.DropDownItems, RazerHid.ButtonPairLabels[i], (s, e) => { int mode = (int)((ToolStripMenuItem)s).Tag; bool rev = lastStatus != null && lastStatus.ThumbButtonsReversed; RunMenuHidAsync(() => RazerHid.SetButtonPairMode(true, mode, rev), () => { if (lastStatus != null) lastStatus.ThumbButtonsMode = mode; ApplyPolledStatusToUi(lastStatus); }); }, true, false, m);
                tiltWheelItems[m] = AddMenuItem(tiltMenu.DropDownItems, RazerHid.ButtonPairLabels[i], (s, e) => { int mode = (int)((ToolStripMenuItem)s).Tag; bool rev = lastStatus != null && lastStatus.TiltWheelReversed; RunMenuHidAsync(() => RazerHid.SetButtonPairMode(false, mode, rev), () => { if (lastStatus != null) lastStatus.TiltWheelMode = mode; ApplyPolledStatusToUi(lastStatus); }); }, true, false, m);
            }

            contextMenu.Items.Add(new ToolStripSeparator());
            autoStartTopItem = AddMenuItem(contextMenu.Items, "Auto-Start with Windows", (s, e) => SetAutoStart(!cachedAutoStartEnabled), true, cachedAutoStartEnabled);

            ToolStripMenuItem settingsMenu = AddMenuItem(contextMenu.Items, "Tray Settings");
            ToolStripMenuItem refreshMenu = AddMenuItem(settingsMenu.DropDownItems, "Battery Refresh Interval");
            foreach (int sec in new[] { 10, 30, 60, 300 })
            {
                string lbl = sec < 60 ? sec + " Seconds" : (sec == 60 ? "1 Minute" : (sec / 60) + " Minutes");
                refreshItems[sec] = AddMenuItem(refreshMenu.DropDownItems, lbl, (s, e) => SetRefreshIntervalFromUi((int)((ToolStripMenuItem)s).Tag), true, sec == refreshSeconds, sec);
            }
            autoStartSubItem = AddMenuItem(settingsMenu.DropDownItems, "Auto-Start with Windows", (s, e) => SetAutoStart(!cachedAutoStartEnabled), true, cachedAutoStartEnabled);
            startMinimizedSubItem = AddMenuItem(settingsMenu.DropDownItems, "Start Minimized (Tray Only)", (s, e) => SetStartMinimizedFromUi(!startMinimized, true), true, startMinimized);

            AddMenuItem(contextMenu.Items, "Refresh Status Now", (s, e) => { CheckGameAndDisplayActivity(IntPtr.Zero, true); TriggerAsyncBackgroundPoll(true, true); });
            contextMenu.Items.Add(new ToolStripSeparator());
            AddMenuItem(contextMenu.Items, "Exit", (s, e) => ExitApplication());

            notifyIcon.ContextMenuStrip = contextMenu;
            notifyIcon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ShowDashboard(); };
        }

        private IntPtr CreateBatteryIcon(int percent, bool charging, bool awake)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                Color col = (!awake && percent <= 0) ? Color.FromArgb(160, 160, 160) : (charging ? Color.FromArgb(0, 220, 255) : (percent <= 15 ? Color.FromArgb(255, 75, 75) : (percent <= 35 ? Color.FromArgb(255, 200, 40) : Color.FromArgb(40, 230, 90))));
                using (SolidBrush br = new SolidBrush(col))
                using (SolidBrush barBr = new SolidBrush(isGameBoostActive ? Color.FromArgb(255, 110, 255) : col))
                using (SolidBrush bgBr = new SolidBrush(Color.FromArgb(60, 60, 60)))
                using (StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                {
                    g.FillRectangle(bgBr, 0, 0, 16, 2);
                    if (percent > 0) g.FillRectangle(barBr, 0, 0, Math.Max(2, Math.Min(16, (int)Math.Round(percent / 100.0 * 16))), 2);
                    g.DrawString((!awake && percent <= 0) ? "Zz" : (percent >= 100 ? "FL" : percent.ToString()), trayIconFont, br, new RectangleF(0, 3, 16, 13), sf);
                }
                return bmp.GetHicon();
            }
        }

        private void UpdateIconIfChanged(int percent, bool charging, bool awake)
        {
            if (lastIconHandle != IntPtr.Zero && percent == lastIconPct && charging == lastIconCharging && awake == lastIconAwake && isGameBoostActive == lastIconBoost)
                return;
            lastIconPct = percent; lastIconCharging = charging; lastIconAwake = awake; lastIconBoost = isGameBoostActive;
            IntPtr newH = CreateBatteryIcon(percent, charging, awake);
            Icon newManaged = (Icon)Icon.FromHandle(newH).Clone();
            NativeWin32.DestroyIcon(newH);
            Icon old = currentManagedIcon;
            notifyIcon.Icon = currentManagedIcon = newManaged;
            if (old != null) old.Dispose();
            lastIconHandle = currentManagedIcon.Handle;
        }

        private void ApplyPolledStatusToUi(RazerDeviceStatus st)
        {
            try
            {
                ushort prevPid = lastStatus != null ? lastStatus.ProductId : (ushort)0;
                lastStatus = st;
                if (st != null && !st.IsBluetooth && prevPid != 0 && st.ProductId != prevPid)
                    ApplyPollingRateAsync(isGameBoostActive ? 1000 : desktopPollingRate);

                autoStartTopItem.Checked = autoStartSubItem.Checked = cachedAutoStartEnabled;
                startMinimizedSubItem.Checked = startMinimized;
                if (manualGameBoostItem != null) manualGameBoostItem.Checked = manualGameBoostEnabled;
                gameBoostToggleItem.Checked = autoGameBoostEnabled;
                lblGameState.Text = manualGameBoostEnabled ? "Game Mode: ACTIVE (Manual 1000 Hz)"
                    : !autoGameBoostEnabled ? "Game Mode: Auto Off (Standby)"
                    : isGameBoostActive ? ("Game Mode: ACTIVE (Auto - " + activeGameName + ")")
                    : ("Game Mode: Standby (Desktop " + desktopPollingRate + " Hz -> Game 1000 Hz)");

                if (st == null)
                {
                    notifyIcon.Text = "Razer Pro Click V2: Disconnected";
                    lblHeader.Text = "Razer Pro Click V2 (Disconnected)";
                    lblBattery.Text = "Battery: --";
                    lblDetails.Text = "Plug in receiver or USB-C cable";
                    UpdateIconIfChanged(0, false, false);
                    if (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible) dashboardForm.RefreshFromContext(false);
                    return;
                }

                if (st.IsAwake && st.BatteryRaw > 0)
                {
                    if (!st.IsCharging && lastValidBattery > 0 && st.BatteryPercent > lastValidBattery && (st.BatteryPercent - lastValidBattery) <= 1)
                        st.BatteryPercent = lastValidBattery;
                    else lastValidBattery = st.BatteryPercent;
                }
                int shownPct = (st.IsAwake || lastValidBattery < 0) ? st.BatteryPercent : lastValidBattery;

                if (st.IsAwake && st.IsCharging && (DateTime.UtcNow - lastChargedWriteUtc).TotalSeconds >= 60)
                {
                    lastChargedTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                    lastChargedWriteUtc = DateTime.UtcNow;
                    SavePreferences();
                }

                if (lowBatRedRgbEnabled && !st.IsBluetooth && st.IsAwake && st.BatteryRaw > 0 && st.LowBatteryThresholdPercent > 0)
                {
                    if (!st.IsCharging && shownPct <= st.LowBatteryThresholdPercent)
                    {
                        if (!isLowBatteryRgbActive) { isLowBatteryRgbActive = true; ThreadPool.QueueUserWorkItem(_ => RazerHid.SetChromaLighting(3, Color.Red, 255)); }
                    }
                    else if (isLowBatteryRgbActive)
                    {
                        isLowBatteryRgbActive = false;
                        int eff = preferredChromaEffect; Color col = preferredChromaColor; byte b = (byte)Math.Round(preferredChromaBrightness * 2.55);
                        ThreadPool.QueueUserWorkItem(_ => RazerHid.SetChromaLighting(eff, col, b));
                    }
                }

                string chg = st.IsCharging ? "Charging" : "Discharging";
                string batStr = (!st.IsAwake && st.BatteryRaw == 0) ? (lastValidBattery > 0 ? lastValidBattery + "% (Sleeping)" : "Sleeping") : string.Format("{0}% ({1}, raw {2}/255)", st.BatteryPercent, chg, st.BatteryRaw);
                lblHeader.Text = st.DeviceName + " [" + st.ConnectionMode + "]";
                lblBattery.Text = "Battery: " + batStr + "  (FW " + st.FirmwareVersion + ")";
                lblLastCharged.Text = "Last Charged: " + (!string.IsNullOrEmpty(lastChargedTime) ? lastChargedTime : "--");
                lblDetails.Text = string.Format("Poll: {0} Hz | {1} DPI | Sleep: {2}m", st.PollingRateHz, st.DpiX, (int)Math.Round(st.IdleTimeSeconds / 60.0));

                string tipBat = (!st.IsAwake && st.BatteryRaw == 0) ? (lastValidBattery > 0 ? lastValidBattery + "% (Sleep)" : "Sleeping") : (st.BatteryPercent + "% (" + chg + ")");
                string tip = string.Format("Pro Click V2: {0}\n{1}Hz{2} | {3} DPI", tipBat, st.PollingRateHz, isGameBoostActive ? " [GAME]" : "", st.DpiX);
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                if (notifyIcon.Text != tip) notifyIcon.Text = tip;

                SetChecked(rateItems, st.PollingRateHz); SetChecked(dpiItems, st.DpiX);
                SetChecked(idleItems, st.IdleTimeSeconds); SetChecked(lowBatItems, st.LowBatteryThresholdPercent);
                SetChecked(thumbBtnItems, st.ThumbButtonsMode); SetChecked(tiltWheelItems, st.TiltWheelMode);
                UpdateIconIfChanged(shownPct, st.IsCharging, st.IsAwake);
                if (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible) dashboardForm.RefreshFromContext(false);
            }
            catch { notifyIcon.Text = "Razer Pro Click V2: HID Error"; }
        }

        private void ExitApplication()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            if (winEventHook != IntPtr.Zero) { NativeWin32.UnhookWinEvent(winEventHook); winEventHook = IntPtr.Zero; }
            if (refreshTimer != null) { refreshTimer.Stop(); refreshTimer.Dispose(); }
            if (dashboardForm != null && !dashboardForm.IsDisposed) dashboardForm.Dispose();
            if (notifyIcon != null) { notifyIcon.Visible = false; notifyIcon.Dispose(); }
            if (currentManagedIcon != null) { currentManagedIcon.Dispose(); currentManagedIcon = null; }
            trayIconFont.Dispose();
            Application.Exit();
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            bool? forceShowGui = null;
            if (args != null)
                foreach (string a in args)
                {
                    if (string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-tray", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/tray", StringComparison.OrdinalIgnoreCase)) forceShowGui = false;
                    else if (string.Equals(a, "--gui", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-gui", StringComparison.OrdinalIgnoreCase)) forceShowGui = true;
                }

            bool createdNew;
            using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Global\RazerProClickV2ShowGuiEvent"))
            using (Mutex mutex = new Mutex(true, @"Global\RazerProClickV2TrayToolMutex", out createdNew))
            {
                if (!createdNew) { showEvent.Set(); return; }
                try { NativeWin32.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                TrayApplicationContext ctx = new TrayApplicationContext(forceShowGui);
                ThreadPool.RegisterWaitForSingleObject(showEvent, (state, timedOut) => { if (!timedOut) ctx.ShowDashboardThreadSafe(); }, null, -1, false);
                Application.Run(ctx);
            }
        }
    }
}
