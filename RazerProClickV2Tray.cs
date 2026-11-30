using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Text;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

[assembly: AssemblyTitle("Razer Pro Click V2 Control Center")]
[assembly: AssemblyDescription("Ultra-Lightweight System Tray & Hardware Controller for Razer Pro Click V2")]
[assembly: AssemblyCompany("Standalone Open HID Tool")]
[assembly: AssemblyProduct("RazerProClickV2Tray")]
[assembly: AssemblyVersion("2.1.0.0")]
[assembly: AssemblyFileVersion("2.1.0.0")]

namespace RazerProClickTray
{
    public static class NativeWin32
    {
        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("shell32.dll")]
        public static extern int SHQueryUserNotificationState(out int pquns);

        [DllImport("user32.dll")]
        public static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [StructLayout(LayoutKind.Sequential)]
        public struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [DllImport("user32.dll")]
        public static extern bool GetCursorInfo(ref CURSORINFO pci);

        [DllImport("user32.dll")]
        public static extern bool GetClipCursor(out RECT lpRect);

        public delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        public static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        public static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint processAccess, bool bInheritHandle, uint processId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        public static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        public static extern IntPtr GetCurrentProcess();

        [DllImport("psapi.dll")]
        public static extern bool EmptyWorkingSet(IntPtr hProcess);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        public static void EnableDarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int useDark = 1;
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, Marshal.SizeOf(typeof(int))) != 0)
                {
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, Marshal.SizeOf(typeof(int)));
                }
            }
            catch { }
        }

        [ThreadStatic]
        private static StringBuilder sharedPathBuilder;

        public static string GetProcessExecutablePathFast(uint pid)
        {
            const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
            IntPtr hProc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (hProc == IntPtr.Zero) return null;
            try
            {
                if (sharedPathBuilder == null)
                    sharedPathBuilder = new StringBuilder(1024);
                else
                    sharedPathBuilder.Length = 0;

                int size = sharedPathBuilder.Capacity;
                if (QueryFullProcessImageName(hProc, 0, sharedPathBuilder, ref size))
                    return sharedPathBuilder.ToString();
            }
            finally
            {
                CloseHandle(hProc);
            }
            return null;
        }

        public static void TrimProcessMemory()
        {
            try
            {
                GC.Collect(2, GCCollectionMode.Optimized);
                GC.WaitForPendingFinalizers();
                EmptyWorkingSet(GetCurrentProcess());
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmDeviceName;
            public short dmSpecVersion;
            public short dmDriverVersion;
            public short dmSize;
            public short dmDriverExtra;
            public int dmFields;
            public int dmPositionX;
            public int dmPositionY;
            public int dmDisplayOrientation;
            public int dmDisplayFixedOutput;
            public short dmColor;
            public short dmDuplex;
            public short dmYResolution;
            public short dmTTOption;
            public short dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
            public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel;
            public int dmPelsWidth;
            public int dmPelsHeight;
            public int dmDisplayFlags;
            public int dmDisplayFrequency;
        }

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        public static int GetPrimaryDisplayRefreshRate()
        {
            try
            {
                DEVMODE dm = new DEVMODE();
                dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (EnumDisplaySettings(null, -1, ref dm) && dm.dmDisplayFrequency > 0)
                {
                    return dm.dmDisplayFrequency;
                }
            }
            catch { }
            return 60;
        }
    }

    public static class GameDetector
    {
        private static readonly string[] GamePathIndicators = new string[]
        {
            @"\steamapps\common\",
            @"\steamlibrary\steamapps\common\",
            @"\epic games\",
            @"\gog galaxy\games\",
            @"\gog games\",
            @"\xboxgames\",
            @"\modifiablewindowsapps\",
            @"\ea games\",
            @"\origin games\",
            @"\ubisoft\ubisoft game launcher\games\",
            @"\riot games\",
            @"\battle.net\",
            @"\hoyoverse\",
            @"\cognosphere\",
            @"\minecraft",
            @"\games\"
        };

        private static readonly string[] KnownStandaloneGames = new string[]
        {
            "Minecraft.Windows",
            "RobloxPlayerBeta",
            "eurotrucks2",
            "amtrucks",
            "League of Legends",
            "VALORANT-Win64-Shipping",
            "cs2",
            "dota2"
        };

        private static readonly string[] EngineModuleIndicators = new string[]
        {
            "unityplayer.dll",
            "unrealengine",
            "steam_api.dll",
            "steam_api64.dll",
            "eossdk-win64-shipping.dll",
            "eossdk-win32-shipping.dll",
            "galaxy64.dll",
            "galaxy.dll",
            "cri_ware_unity.dll",
            "fmod.dll",
            "fmod64.dll",
            "fmodstudio.dll",
            "bink2w64.dll",
            "physx3_x64.dll",
            "nvngx_dlss.dll",
            "amd_fidelityfx"
        };

        private static readonly string WindowsDirPrefix = Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant();

        private struct CachedProcessVerdict
        {
            public string ProcessName;
            public bool IsSystemBinary;
            public bool IsKnownGameByPathOrDisk;
        }

        private static readonly object CacheLock = new object();
        private static readonly Dictionary<uint, CachedProcessVerdict> PidCache = new Dictionary<uint, CachedProcessVerdict>(64);

        [ThreadStatic]
        private static StringBuilder sharedClassBuilder;

        public static void ClearCache()
        {
            lock (CacheLock)
            {
                PidCache.Clear();
            }
        }

        public static bool IsForegroundGameActive(HashSet<string> userCustomGames, HashSet<string> userExcludedApps, bool allowFullscreenFallback, out string detectedGameName)
        {
            detectedGameName = null;

            try
            {
                IntPtr fgHwnd = NativeWin32.GetForegroundWindow();
                if (fgHwnd == IntPtr.Zero) return false;

                uint fgPid;
                NativeWin32.GetWindowThreadProcessId(fgHwnd, out fgPid);
                if (fgPid <= 4) return false;

                CachedProcessVerdict verdict;
                bool found;
                lock (CacheLock)
                {
                    found = PidCache.TryGetValue(fgPid, out verdict);
                }

                if (!found)
                {
                    string exePath = NativeWin32.GetProcessExecutablePathFast(fgPid);
                    if (string.IsNullOrEmpty(exePath))
                        return false;

                    string pName = Path.GetFileNameWithoutExtension(exePath);
                    bool isSys = IsSystemOrSelf(exePath, pName);
                    bool isGameOnDisk = !isSys && CheckExePathOnce(exePath, pName);

                    verdict = new CachedProcessVerdict
                    {
                        ProcessName = pName,
                        IsSystemBinary = isSys,
                        IsKnownGameByPathOrDisk = isGameOnDisk
                    };

                    lock (CacheLock)
                    {
                        if (PidCache.Count > 128) PidCache.Clear();
                        PidCache[fgPid] = verdict;
                    }
                }

                string procName = verdict.ProcessName;
                if (string.IsNullOrEmpty(procName) || verdict.IsSystemBinary)
                    return false;

                // 1. User-excluded apps never trigger Game Boost
                if (userExcludedApps != null && userExcludedApps.Contains(procName))
                    return false;

                // 2. User-added custom games always trigger Game Boost (even if windowed)
                if (userCustomGames != null && userCustomGames.Contains(procName))
                {
                    detectedGameName = procName;
                    return true;
                }

                // 3. Automatic Exclusive Fullscreen 3D (Windows QUNS_RUNNING_D3D_FULL_SCREEN == 3)
                int quns;
                if (NativeWin32.SHQueryUserNotificationState(out quns) == 0 && quns == 3)
                {
                    if (IsFullscreenWindow(fgHwnd))
                    {
                        detectedGameName = procName;
                        return true;
                    }
                }

                // 4. Automatic Borderless Fullscreen + Game Signal (Game Path/Engine OR Hidden/Clipped Cursor)
                // Windowed desktop utilities (even inside Steam/WindowsApps) and fullscreen media/photo viewers
                // do not satisfy both borderless fullscreen AND a game/mouse-capture signal.
                if (IsFullscreenWindow(fgHwnd))
                {
                    if (verdict.IsKnownGameByPathOrDisk || IsCursorCapturedOrHidden(fgHwnd))
                    {
                        detectedGameName = procName;
                        return true;
                    }
                }
            }
            catch { }

            return false;
        }

        private static bool IsCursorCapturedOrHidden(IntPtr hWnd)
        {
            try
            {
                NativeWin32.CURSORINFO ci = new NativeWin32.CURSORINFO();
                ci.cbSize = Marshal.SizeOf(typeof(NativeWin32.CURSORINFO));
                if (NativeWin32.GetCursorInfo(ref ci) && ci.flags == 0)
                    return true;

                NativeWin32.RECT clip;
                if (NativeWin32.GetClipCursor(out clip))
                {
                    Screen scr = Screen.FromHandle(hWnd);
                    Rectangle b = scr.Bounds;
                    int cw = clip.Right - clip.Left;
                    int ch = clip.Bottom - clip.Top;
                    if (cw > 0 && ch > 0 && (cw < b.Width - 4 || ch < b.Height - 4))
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsFullscreenWindow(IntPtr hWnd)
        {
            try
            {
                if (sharedClassBuilder == null)
                    sharedClassBuilder = new StringBuilder(64);
                else
                    sharedClassBuilder.Length = 0;

                NativeWin32.GetClassName(hWnd, sharedClassBuilder, sharedClassBuilder.Capacity);
                string cls = sharedClassBuilder.ToString();
                if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd" || cls == "Windows.UI.Core.CoreWindow" || cls == "ApplicationFrameWindow")
                    return false;

                NativeWin32.RECT r;
                if (!NativeWin32.GetWindowRect(hWnd, out r))
                    return false;

                Screen scr = Screen.FromHandle(hWnd);
                Rectangle bounds = scr.Bounds;

                int w = r.Right - r.Left;
                int h = r.Bottom - r.Top;

                if (w >= bounds.Width && h >= bounds.Height && r.Left <= bounds.Left && r.Top <= bounds.Top)
                {
                    int style = NativeWin32.GetWindowLong(hWnd, -16);
                    const int WS_CAPTION = 0x00C00000;
                    const int WS_THICKFRAME = 0x00040000;
                    if ((style & (WS_CAPTION | WS_THICKFRAME)) == 0)
                        return true;
                }
            }
            catch { }
            return false;
        }

        private static bool IsSystemOrSelf(string exePath, string pName)
        {
            if (string.Equals(pName, "RazerProClickV2Tray", StringComparison.OrdinalIgnoreCase))
                return true;
            return exePath.ToLowerInvariant().StartsWith(WindowsDirPrefix);
        }

        private static bool CheckExePathOnce(string exePath, string pName)
        {
            for (int i = 0; i < KnownStandaloneGames.Length; i++)
            {
                if (string.Equals(pName, KnownStandaloneGames[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            if (pName.EndsWith("-Win64-Shipping", StringComparison.OrdinalIgnoreCase) ||
                pName.EndsWith("-Win32-Shipping", StringComparison.OrdinalIgnoreCase) ||
                pName.EndsWith("-WinGDK-Shipping", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            string lowerPath = exePath.ToLowerInvariant();
            for (int i = 0; i < GamePathIndicators.Length; i++)
            {
                if (lowerPath.Contains(GamePathIndicators[i]))
                    return true;
            }

            try
            {
                string dir = Path.GetDirectoryName(exePath);
                if (!string.IsNullOrEmpty(dir))
                {
                    for (int i = 0; i < EngineModuleIndicators.Length; i++)
                    {
                        if (File.Exists(Path.Combine(dir, EngineModuleIndicators[i])))
                            return true;
                    }
                }
            }
            catch { }

            return false;
        }
    }

    public class RazerDeviceStatus
    {
        public string DeviceName;
        public string ConnectionMode;
        public ushort ProductId;
        public string DevicePath;
        public int BatteryRaw;
        public int BatteryPercent;
        public int BatteryMillivolts;
        public bool IsCharging;
        public int PollingRateHz;
        public byte PollingRateCode;
        public int DpiX;
        public int DpiY;
        public int ActiveDpiStage;
        public int[] DpiStages = new int[5];
        public int DpiStageCount;
        public int IdleTimeSeconds;
        public int LowBatteryThresholdPercent;
        public string FirmwareVersion;
        public bool IsAwake;
        public bool IsBluetooth;
        public int ThumbButtonsMode;
        public bool ThumbButtonsReversed;
        public int TiltWheelMode;
        public bool TiltWheelReversed;
    }

    public static class RazerHid
    {
        public const ushort VID_RAZER = 0x1532;
        public const byte TX_ID = 0x1F;
        private static readonly object HidLock = new object();

        // Cached HID interface path & pre-allocated 91-byte buffers (zero per-poll SetupAPI churn & zero GC allocations)
        private static string cachedDevicePath = null;
        private static ushort cachedPid = 0;
        private static readonly byte[] sharedReqBuf = new byte[91];
        private static readonly byte[] sharedRespBuf = new byte[91];

        public static readonly Dictionary<ushort, string[]> SupportedPids = new Dictionary<ushort, string[]>
        {
            { 0x00D0, new string[] { "Razer Pro Click V2", "Wired USB-C" } },
            { 0x00D1, new string[] { "Razer Pro Click V2", "2.4GHz Wireless" } },
            { 0x00C7, new string[] { "Razer Pro Click V2 Vertical", "Wired USB-C" } },
            { 0x00C8, new string[] { "Razer Pro Click V2 Vertical", "2.4GHz Wireless" } }
        };

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public int Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDD_ATTRIBUTES
        {
            public int Size;
            public ushort VendorID;
            public ushort ProductID;
            public ushort VersionNumber;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HIDP_CAPS
        {
            public ushort Usage;
            public ushort UsagePage;
            public ushort InputReportByteLength;
            public ushort OutputReportByteLength;
            public ushort FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes;
            public ushort NumberInputButtonCaps;
            public ushort NumberInputValueCaps;
            public ushort NumberInputDataIndices;
            public ushort NumberOutputButtonCaps;
            public ushort NumberOutputValueCaps;
            public ushort NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps;
            public ushort NumberFeatureValueCaps;
            public ushort NumberFeatureDataIndices;
        }

        [DllImport("hid.dll", SetLastError = true)]
        private static extern void HidD_GetHidGuid(out Guid hidGuid);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetAttributes(SafeFileHandle HidDeviceObject, ref HIDD_ATTRIBUTES Attributes);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetPreparsedData(SafeFileHandle HidDeviceObject, out IntPtr PreparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_FreePreparsedData(IntPtr PreparsedData);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern int HidP_GetCaps(IntPtr PreparsedData, out HIDP_CAPS Capabilities);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_SetFeature(SafeFileHandle HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        [DllImport("hid.dll", SetLastError = true)]
        private static extern bool HidD_GetFeature(SafeFileHandle HidDeviceObject, byte[] ReportBuffer, int ReportBufferLength);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SetupDiGetClassDevs(IntPtr ClassGuid, IntPtr Enumerator, IntPtr hwndParent, int Flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, int MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, uint MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize, out int RequiredSize, IntPtr DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint dnDevInst, StringBuilder Buffer, int BufferLen, uint ulFlags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint pdnDevInstParent, uint dnDevInst, uint ulFlags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_DevNode_PropertyW(uint dnDevInst, ref DEVPROPKEY PropertyKey, out uint PropertyType, byte[] PropertyBuffer, ref uint PropertyBufferSize, uint ulFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVINFO_DATA
        {
            public uint cbSize;
            public Guid ClassGuid;
            public uint DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;

            public DEVPROPKEY(Guid guid, uint propId)
            {
                this.fmtid = guid;
                this.pid = propId;
            }
        }

        private static DEVPROPKEY PKEY_Device_DeviceDesc = new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 2);
        private static DEVPROPKEY PKEY_Device_FriendlyName = new DEVPROPKEY(new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
        private static DEVPROPKEY PKEY_Device_BusReportedDesc = new DEVPROPKEY(new Guid("540B947E-8B40-45BC-A8A2-6A0B894CBDA2"), 4);
        private static DEVPROPKEY PKEY_Device_IsConnected = new DEVPROPKEY(new Guid("83DA6326-97A6-4088-9453-A1923F573B29"), 15);
        private static DEVPROPKEY PKEY_Bluetooth_Battery = new DEVPROPKEY(new Guid("104EA319-6EE2-4701-BD47-8DDBF425BBE5"), 2);

        private static string GetDevNodeStringProp(uint devInst, ref DEVPROPKEY key)
        {
            uint propType;
            uint size = 512;
            byte[] buf = new byte[512];
            if (CM_Get_DevNode_PropertyW(devInst, ref key, out propType, buf, ref size, 0) == 0 && propType == 18 && size >= 2)
            {
                string s = Encoding.Unicode.GetString(buf, 0, (int)size);
                int nul = s.IndexOf('\0');
                return nul >= 0 ? s.Substring(0, nul) : s;
            }
            return null;
        }

        private static bool? GetDevNodeConnectedProp(uint devInst)
        {
            uint propType;
            uint size = 8;
            byte[] buf = new byte[8];
            if (CM_Get_DevNode_PropertyW(devInst, ref PKEY_Device_IsConnected, out propType, buf, ref size, 0) == 0 && propType == 17 && size >= 1)
            {
                return buf[0] != 0;
            }
            return null;
        }

        private static int GetDevNodeBleBatteryProp(uint devInst)
        {
            uint propType;
            uint size = 8;
            byte[] buf = new byte[8];
            if (CM_Get_DevNode_PropertyW(devInst, ref PKEY_Bluetooth_Battery, out propType, buf, ref size, 0) == 0 && size >= 1)
            {
                if (propType == 3 && buf[0] <= 100)
                    return (int)buf[0];
                if (propType == 7 && size >= 4)
                {
                    int val = BitConverter.ToInt32(buf, 0);
                    if (val >= 0 && val <= 100) return val;
                }
            }
            return -1;
        }

        public static RazerDeviceStatus TryGetBluetoothStatus(RazerDeviceStatus previous)
        {
            // DIGCF_PRESENT (0x02) | DIGCF_ALLCLASSES (0x04)
            IntPtr devInfo = SetupDiGetClassDevs(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0x06);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1))
                return null;

            try
            {
                SP_DEVINFO_DATA devData = new SP_DEVINFO_DATA();
                devData.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVINFO_DATA));
                StringBuilder idSb = new StringBuilder(512);
                uint idx = 0;

                int bestBattery = -1;
                string matchedName = null;
                bool foundConnectedBle = false;

                while (SetupDiEnumDeviceInfo(devInfo, idx++, ref devData))
                {
                    idSb.Length = 0;
                    if (CM_Get_Device_IDW(devData.DevInst, idSb, idSb.Capacity, 0) != 0)
                        continue;

                    string instId = idSb.ToString();
                    bool isBleNode = instId.IndexOf("BTHLE", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     instId.IndexOf("BTHENUM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                     instId.IndexOf("00001812-", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!isBleNode)
                        continue;

                    // Walk this node + up to 3 parent devnodes to gather friendly name, connection state, and BLE battery
                    uint cur = devData.DevInst;
                    string foundName = null;
                    bool? isConnected = null;
                    int bat = -1;
                    bool hasRazerBleId = instId.IndexOf("1532", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         instId.IndexOf("VID&02068E_PID&00D2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                         instId.IndexOf("VID&02068E_PID&00C9", StringComparison.OrdinalIgnoreCase) >= 0;

                    for (int depth = 0; depth < 4 && cur != 0; depth++)
                    {
                        if (foundName == null)
                        {
                            string fn = GetDevNodeStringProp(cur, ref PKEY_Device_FriendlyName) ??
                                        GetDevNodeStringProp(cur, ref PKEY_Device_BusReportedDesc) ??
                                        GetDevNodeStringProp(cur, ref PKEY_Device_DeviceDesc);
                            if (!string.IsNullOrEmpty(fn) &&
                                (fn.IndexOf("Pro Click", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 fn.IndexOf("PCV2", StringComparison.OrdinalIgnoreCase) >= 0))
                            {
                                foundName = fn;
                            }
                        }
                        if (!isConnected.HasValue)
                            isConnected = GetDevNodeConnectedProp(cur);
                        if (bat < 0)
                            bat = GetDevNodeBleBatteryProp(cur);

                        if (!hasRazerBleId)
                        {
                            idSb.Length = 0;
                            if (CM_Get_Device_IDW(cur, idSb, idSb.Capacity, 0) == 0)
                            {
                                string curId = idSb.ToString();
                                if (curId.IndexOf("1532", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    curId.IndexOf("VID&02068E_PID&00D2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    curId.IndexOf("VID&02068E_PID&00C9", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    hasRazerBleId = true;
                                }
                            }
                        }

                        uint parent;
                        if (CM_Get_Parent(out parent, cur, 0) != 0)
                            break;
                        cur = parent;
                    }

                    if (foundName == null && !hasRazerBleId)
                        continue;

                    if (foundName == null)
                        foundName = instId.IndexOf("PID&00C9", StringComparison.OrdinalIgnoreCase) >= 0 ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2";

                    // Ignore paired Bluetooth entries that Windows reports as currently disconnected
                    if (isConnected.HasValue && !isConnected.Value)
                        continue;

                    foundConnectedBle = true;
                    if (matchedName == null)
                        matchedName = foundName;
                    if (bat >= 0 && bat > bestBattery)
                        bestBattery = bat;
                }

                if (!foundConnectedBle)
                    return null;

                int pct = bestBattery >= 0 ? bestBattery : (previous != null ? previous.BatteryPercent : 0);
                bool isVert = matchedName != null && matchedName.IndexOf("Vertical", StringComparison.OrdinalIgnoreCase) >= 0;

                RazerDeviceStatus st = new RazerDeviceStatus
                {
                    DeviceName = isVert ? "Razer Pro Click V2 Vertical" : "Razer Pro Click V2",
                    ConnectionMode = "Bluetooth LE",
                    ProductId = 0xB71E,
                    DevicePath = "BTHLE",
                    BatteryPercent = pct,
                    BatteryRaw = (int)Math.Round((pct / 100.0) * 255.0),
                    IsCharging = false,
                    PollingRateHz = 125,
                    PollingRateCode = 0x08,
                    DpiX = previous != null && previous.DpiX > 0 ? previous.DpiX : 1600,
                    DpiY = previous != null && previous.DpiY > 0 ? previous.DpiY : 1600,
                    ActiveDpiStage = previous != null && previous.ActiveDpiStage > 0 ? previous.ActiveDpiStage : 3,
                    DpiStageCount = previous != null && previous.DpiStageCount > 0 ? previous.DpiStageCount : 5,
                    IdleTimeSeconds = previous != null && previous.IdleTimeSeconds > 0 ? previous.IdleTimeSeconds : 60,
                    LowBatteryThresholdPercent = previous != null && previous.LowBatteryThresholdPercent > 0 ? previous.LowBatteryThresholdPercent : 15,
                    FirmwareVersion = previous != null && !string.IsNullOrEmpty(previous.FirmwareVersion) ? previous.FirmwareVersion : "BLE",
                    IsAwake = true,
                    IsBluetooth = true,
                    ThumbButtonsMode = previous != null ? previous.ThumbButtonsMode : 3,
                    ThumbButtonsReversed = previous != null && previous.ThumbButtonsReversed,
                    TiltWheelMode = previous != null ? previous.TiltWheelMode : 1,
                    TiltWheelReversed = previous != null && previous.TiltWheelReversed
                };
                if (previous != null && previous.DpiStageCount > 0)
                    Array.Copy(previous.DpiStages, st.DpiStages, 5);
                else
                    st.DpiStages = new int[] { 400, 800, 1600, 3200, 6400 };
                return st;
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        private static SafeFileHandle OpenControlHandleLocked(out ushort pid, out string resolvedPath, bool rescanIfWireless = false)
        {
            // If currently on Wireless dongle and caller requested rescan, check if Wired USB-C was plugged in
            if (rescanIfWireless && (cachedPid == 0x00D1 || cachedPid == 0x00C8))
            {
                cachedDevicePath = null;
                cachedPid = 0;
            }

            // Fast path: reuse cached device path without SetupDi enumeration
            if (cachedDevicePath != null && cachedPid != 0)
            {
                SafeFileHandle fastHandle = CreateFile(cachedDevicePath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                if (!fastHandle.IsInvalid)
                {
                    pid = cachedPid;
                    resolvedPath = cachedDevicePath;
                    return fastHandle;
                }
                fastHandle.Dispose();
                cachedDevicePath = null;
                cachedPid = 0;
            }

            resolvedPath = FindControlInterface(out pid);
            if (resolvedPath == null)
                return null;

            SafeFileHandle h = CreateFile(resolvedPath, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                h.Dispose();
                return null;
            }

            cachedDevicePath = resolvedPath;
            cachedPid = pid;
            return h;
        }

        public static void InvalidateCachedDevice()
        {
            lock (HidLock)
            {
                cachedDevicePath = null;
                cachedPid = 0;
            }
        }

        public static string FindControlInterface(out ushort foundPid)
        {
            foundPid = 0;
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1))
                return null;

            string wirelessFallbackPath = null;
            ushort wirelessFallbackPid = 0;

            try
            {
                SP_DEVICE_INTERFACE_DATA ifData = new SP_DEVICE_INTERFACE_DATA();
                ifData.cbSize = Marshal.SizeOf(ifData);
                int idx = 0;

                while (SetupDiEnumDeviceInterfaces(devInfo, IntPtr.Zero, ref hidGuid, idx++, ref ifData))
                {
                    int reqSize = 0;
                    SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                    if (reqSize <= 0) continue;

                    IntPtr detailData = Marshal.AllocHGlobal(reqSize);
                    try
                    {
                        Marshal.WriteInt32(detailData, IntPtr.Size == 8 ? 8 : 6);
                        if (SetupDiGetDeviceInterfaceDetail(devInfo, ref ifData, detailData, reqSize, out reqSize, IntPtr.Zero))
                        {
                            string path = Marshal.PtrToStringAuto(new IntPtr(detailData.ToInt64() + 4));
                            if (string.IsNullOrEmpty(path) || path.IndexOf("vid_1532", StringComparison.OrdinalIgnoreCase) < 0)
                                continue;

                            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                            {
                                if (h.IsInvalid) continue;

                                HIDD_ATTRIBUTES attrs = new HIDD_ATTRIBUTES();
                                attrs.Size = Marshal.SizeOf(attrs);
                                if (!HidD_GetAttributes(h, ref attrs) || attrs.VendorID != VID_RAZER)
                                    continue;

                                if (!SupportedPids.ContainsKey(attrs.ProductID))
                                    continue;

                                IntPtr ppData;
                                if (HidD_GetPreparsedData(h, out ppData))
                                {
                                    try
                                    {
                                        HIDP_CAPS caps;
                                        HidP_GetCaps(ppData, out caps);
                                        if (caps.FeatureReportByteLength == 91)
                                        {
                                            // Prefer Wired USB-C (0x00D0 / 0x00C7) over Wireless dongle if both are plugged in
                                            if (attrs.ProductID == 0x00D0 || attrs.ProductID == 0x00C7)
                                            {
                                                foundPid = attrs.ProductID;
                                                return path;
                                            }
                                            if (wirelessFallbackPath == null)
                                            {
                                                wirelessFallbackPath = path;
                                                wirelessFallbackPid = attrs.ProductID;
                                            }
                                        }
                                    }
                                    finally
                                    {
                                        HidD_FreePreparsedData(ppData);
                                    }
                                }
                            }
                        }
                    }
                    finally
                    {
                        Marshal.FreeHGlobal(detailData);
                    }
                }
            }
            finally
            {
                SetupDiDestroyDeviceInfoList(devInfo);
            }

            foundPid = wirelessFallbackPid;
            return wirelessFallbackPath;
        }

        private static void FillReportLocked(byte txId, byte cmdClass, byte cmdId, byte dataSize, byte[] args)
        {
            Array.Clear(sharedReqBuf, 0, 91);
            sharedReqBuf[2] = txId;
            sharedReqBuf[6] = dataSize;
            sharedReqBuf[7] = cmdClass;
            sharedReqBuf[8] = cmdId;
            if (args != null && args.Length > 0)
            {
                Array.Copy(args, 0, sharedReqBuf, 9, Math.Min(args.Length, 80));
            }
            byte crc = 0;
            for (int i = 3; i < 89; i++)
            {
                crc ^= sharedReqBuf[i];
            }
            sharedReqBuf[89] = crc;
        }

        // Must be called while holding HidLock; populates sharedRespBuf
        private static bool TransactLocked(SafeFileHandle handle, byte cmdClass, byte cmdId, byte dataSize, byte[] args = null, int maxRetries = 4)
        {
            FillReportLocked(TX_ID, cmdClass, cmdId, dataSize, args);

            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                if (!HidD_SetFeature(handle, sharedReqBuf, 91))
                {
                    cachedDevicePath = null;
                    Thread.Sleep(40);
                    continue;
                }

                Thread.Sleep(75);

                Array.Clear(sharedRespBuf, 0, 91);
                if (!HidD_GetFeature(handle, sharedRespBuf, 91))
                {
                    cachedDevicePath = null;
                    Thread.Sleep(40);
                    continue;
                }

                byte status = sharedRespBuf[1];
                if (sharedRespBuf[2] == TX_ID && sharedRespBuf[7] == cmdClass && sharedRespBuf[8] == cmdId)
                {
                    if (status == 0x02)
                    {
                        byte calcCrc = 0;
                        for (int i = 3; i < 89; i++)
                        {
                            calcCrc ^= sharedRespBuf[i];
                        }
                        if (sharedRespBuf[89] == calcCrc)
                        {
                            return true;
                        }
                    }
                    else if (status == 0x04)
                    {
                        // Timeout (mouse wireless link is asleep) — abort retries immediately to save CPU & radio wakeups
                        return false;
                    }
                }

                Thread.Sleep(50);
            }
            return false;
        }

        public static int DecodePollingRate(byte code)
        {
            switch (code)
            {
                case 0x01: return 1000;
                case 0x02: return 500;
                case 0x04: return 250;
                case 0x08: return 125;
                default: return 0;
            }
        }

        public static byte EncodePollingRate(int hz)
        {
            switch (hz)
            {
                case 1000: return 0x01;
                case 500:  return 0x02;
                case 250:  return 0x04;
                case 125:  return 0x08;
                default:   return 0x04;
            }
        }

        public static int GetClosestSupportedRateForDisplay(int displayHz)
        {
            int[] std = new int[] { 125, 250, 500, 1000 };
            for (int i = 0; i < std.Length; i++)
            {
                if (std[i] >= displayHz)
                    return std[i];
            }
            return 1000;
        }

        public static bool SetPollingRate(int hz, out int verifiedHz)
        {
            lock (HidLock)
            {
                verifiedHz = 0;
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;
                    byte code = EncodePollingRate(hz);
                    bool setOk = TransactLocked(h, 0x00, 0x05, 0x01, new byte[] { code });
                    if (TransactLocked(h, 0x00, 0x85, 0x01))
                    {
                        verifiedHz = DecodePollingRate(sharedRespBuf[9]);
                        return setOk && sharedRespBuf[9] == code;
                    }
                    return false;
                }
            }
        }

        public static bool SetDpi(int dpi)
        {
            lock (HidLock)
            {
                if (dpi < 100) dpi = 100;
                if (dpi > 30000) dpi = 30000;
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;
                    byte hi = (byte)((dpi >> 8) & 0xFF);
                    byte lo = (byte)(dpi & 0xFF);
                    return TransactLocked(h, 0x04, 0x05, 0x07, new byte[] { 0x01, hi, lo, hi, lo, 0x00, 0x00 });
                }
            }
        }

        public static bool SetDpiStages(int activeStageOneBased, int[] stageValues)
        {
            if (stageValues == null || stageValues.Length == 0 || stageValues.Length > 5)
                return false;

            lock (HidLock)
            {
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;

                    int count = stageValues.Length;
                    if (activeStageOneBased < 1) activeStageOneBased = 1;
                    if (activeStageOneBased > count) activeStageOneBased = count;

                    byte[] args = new byte[0x26];
                    args[0] = 0x01;
                    args[1] = (byte)activeStageOneBased;
                    args[2] = (byte)count;

                    for (int i = 0; i < count; i++)
                    {
                        int val = Math.Max(100, Math.Min(30000, stageValues[i]));
                        int offset = 3 + i * 7;
                        args[offset] = (byte)(i + 1);
                        args[offset + 1] = (byte)((val >> 8) & 0xFF);
                        args[offset + 2] = (byte)(val & 0xFF);
                        args[offset + 3] = (byte)((val >> 8) & 0xFF);
                        args[offset + 4] = (byte)(val & 0xFF);
                    }

                    bool ok = TransactLocked(h, 0x04, 0x06, 0x26, args);
                    int activeDpi = Math.Max(100, Math.Min(30000, stageValues[activeStageOneBased - 1]));
                    byte hi = (byte)((activeDpi >> 8) & 0xFF);
                    byte lo = (byte)(activeDpi & 0xFF);
                    TransactLocked(h, 0x04, 0x05, 0x07, new byte[] { 0x01, hi, lo, hi, lo, 0x00, 0x00 });
                    return ok;
                }
            }
        }

        public static bool SetIdleTime(int seconds)
        {
            lock (HidLock)
            {
                if (seconds < 60) seconds = 60;
                if (seconds > 900) seconds = 900;
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;
                    byte hi = (byte)((seconds >> 8) & 0xFF);
                    byte lo = (byte)(seconds & 0xFF);
                    return TransactLocked(h, 0x07, 0x03, 0x02, new byte[] { hi, lo });
                }
            }
        }

        public static bool SetLowBatteryThreshold(int percent)
        {
            lock (HidLock)
            {
                if (percent < 5) percent = 5;
                if (percent > 30) percent = 30;
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;
                    byte raw = (byte)Math.Round((percent / 100.0) * 255.0);
                    return TransactLocked(h, 0x07, 0x01, 0x01, new byte[] { raw });
                }
            }
        }

        public static bool SetChromaLighting(int mode, Color color, byte brightness)
        {
            lock (HidLock)
            {
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;

                    TransactLocked(h, 0x0F, 0x04, 0x03, new byte[] { 0x01, 0x00, brightness });

                    byte[] args;
                    byte size;
                    if (mode == 0)
                    {
                        size = 0x06;
                        args = new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00 };
                    }
                    else if (mode == 1)
                    {
                        size = 0x06;
                        args = new byte[] { 0x01, 0x00, 0x03, 0x00, 0x00, 0x00 };
                    }
                    else if (mode == 2)
                    {
                        size = 0x06;
                        args = new byte[] { 0x01, 0x00, 0x04, 0x01, 0x28, 0x00 };
                    }
                    else if (mode == 3)
                    {
                        size = 0x09;
                        args = new byte[] { 0x01, 0x00, 0x01, 0x00, 0x00, 0x01, color.R, color.G, color.B };
                    }
                    else
                    {
                        size = 0x09;
                        args = new byte[] { 0x01, 0x00, 0x02, 0x01, 0x00, 0x01, color.R, color.G, color.B };
                    }

                    return TransactLocked(h, 0x0F, 0x02, size, args);
                }
            }
        }

        public static readonly string[] ButtonPairLabels = new string[]
        {
            "Horizontal: Scroll Left / Right",
            "Vertical: Scroll Down / Up",
            "Browser: Back / Forward (Default)",
            "Keyboard: Page Up / Page Down",
            "Keyboard: Home / End",
            "Keyboard: Arrow Up / Arrow Down",
            "Keyboard: Arrow Left / Arrow Right",
            "Media: Volume Down / Volume Up",
            "Media: Previous / Next Track",
            "Browser: Zoom Out / Zoom In (Ctrl - / +)"
        };

        private static void GetButtonPairPayloads(int mode, bool reversed, out byte[] actionA, out byte[] actionB)
        {
            switch (mode)
            {
                case 1: // Horizontal Scroll Left / Right (0x68 / 0x69)
                    actionA = new byte[] { 0x0E, 0x03, 0x68, 0x00, 0x14 };
                    actionB = new byte[] { 0x0E, 0x03, 0x69, 0x00, 0x14 };
                    break;
                case 2: // Vertical Scroll Down / Up (0x0A / 0x09)
                    actionA = new byte[] { 0x01, 0x01, 0x0A, 0x00, 0x00 };
                    actionB = new byte[] { 0x01, 0x01, 0x09, 0x00, 0x00 };
                    break;
                case 3: // Browser Back / Forward (0x04 / 0x05)
                    actionA = new byte[] { 0x01, 0x01, 0x04, 0x00, 0x00 };
                    actionB = new byte[] { 0x01, 0x01, 0x05, 0x00, 0x00 };
                    break;
                case 4: // Keyboard Page Up (0x4B) / Page Down (0x4E)
                    actionA = new byte[] { 0x02, 0x02, 0x00, 0x4B, 0x00 };
                    actionB = new byte[] { 0x02, 0x02, 0x00, 0x4E, 0x00 };
                    break;
                case 5: // Keyboard Home (0x4A) / End (0x4D)
                    actionA = new byte[] { 0x02, 0x02, 0x00, 0x4A, 0x00 };
                    actionB = new byte[] { 0x02, 0x02, 0x00, 0x4D, 0x00 };
                    break;
                case 6: // Keyboard Arrow Up (0x52) / Arrow Down (0x51)
                    actionA = new byte[] { 0x02, 0x02, 0x00, 0x52, 0x00 };
                    actionB = new byte[] { 0x02, 0x02, 0x00, 0x51, 0x00 };
                    break;
                case 7: // Keyboard Arrow Left (0x50) / Arrow Right (0x4F)
                    actionA = new byte[] { 0x02, 0x02, 0x00, 0x50, 0x00 };
                    actionB = new byte[] { 0x02, 0x02, 0x00, 0x4F, 0x00 };
                    break;
                case 8: // Media Volume Down (0x00EA) / Volume Up (0x00E9)
                    actionA = new byte[] { 0x0A, 0x02, 0x00, 0xEA, 0x00 };
                    actionB = new byte[] { 0x0A, 0x02, 0x00, 0xE9, 0x00 };
                    break;
                case 9: // Media Previous Track (0x00B6) / Next Track (0x00B5)
                    actionA = new byte[] { 0x0A, 0x02, 0x00, 0xB6, 0x00 };
                    actionB = new byte[] { 0x0A, 0x02, 0x00, 0xB5, 0x00 };
                    break;
                case 10: // Browser Zoom Out (Ctrl + Numpad '-') / Zoom In (Ctrl + Numpad '+') - layout-independent
                    actionA = new byte[] { 0x02, 0x02, 0x01, 0x56, 0x00 };
                    actionB = new byte[] { 0x02, 0x02, 0x01, 0x57, 0x00 };
                    break;
                default:
                    actionA = new byte[] { 0x01, 0x01, 0x04, 0x00, 0x00 };
                    actionB = new byte[] { 0x01, 0x01, 0x05, 0x00, 0x00 };
                    break;
            }

            if (reversed)
            {
                byte[] tmp = actionA;
                actionA = actionB;
                actionB = tmp;
            }
        }

        public static bool SetButtonPairMode(bool isThumbSidePair, int mode, bool reversed)
        {
            lock (HidLock)
            {
                ushort pid;
                string path;
                using (SafeFileHandle h = OpenControlHandleLocked(out pid, out path))
                {
                    if (h == null) return false;

                    byte btnA = isThumbSidePair ? (byte)0x04 : (byte)0x34;
                    byte btnB = isThumbSidePair ? (byte)0x05 : (byte)0x35;

                    byte[] actionA;
                    byte[] actionB;
                    GetButtonPairPayloads(mode, reversed, out actionA, out actionB);

                    bool ok = true;
                    byte[] args = new byte[10];
                    foreach (byte prof in new byte[] { 0x01, 0x00 })
                    {
                        foreach (byte layer in new byte[] { 0x00, 0x01 })
                        {
                            Array.Clear(args, 0, 10);
                            args[0] = prof;
                            args[1] = btnA;
                            args[2] = layer;
                            Array.Copy(actionA, 0, args, 3, actionA.Length);
                            bool r1 = TransactLocked(h, 0x02, 0x0C, 0x0A, args);

                            Array.Clear(args, 0, 10);
                            args[0] = prof;
                            args[1] = btnB;
                            args[2] = layer;
                            Array.Copy(actionB, 0, args, 3, actionB.Length);
                            bool r2 = TransactLocked(h, 0x02, 0x0C, 0x0A, args);

                            if (prof == 0x01 && layer == 0x00)
                                ok = r1 && r2;
                        }
                    }
                    return ok;
                }
            }
        }

        private static int DecodeButtonPairMode(byte catA, byte b2A, byte b3A, byte catB, byte b2B, byte b3B, out bool reversed)
        {
            reversed = false;
            if ((catA == 0x0E || catA == 0x01) && (catB == 0x0E || catB == 0x01))
            {
                if (b2A == 0x68 && b2B == 0x69) { reversed = false; return 1; }
                if (b2A == 0x69 && b2B == 0x68) { reversed = true; return 1; }
                if (b2A == 0x0A && b2B == 0x09) { reversed = false; return 2; }
                if (b2A == 0x09 && b2B == 0x0A) { reversed = true; return 2; }
                if (b2A == 0x04 && b2B == 0x05) { reversed = false; return 3; }
                if (b2A == 0x05 && b2B == 0x04) { reversed = true; return 3; }
            }
            if (catA == 0x02 && catB == 0x02)
            {
                if (b2A == 0x00 && b2B == 0x00)
                {
                    if (b3A == 0x4B && b3B == 0x4E) { reversed = false; return 4; }
                    if (b3A == 0x4E && b3B == 0x4B) { reversed = true; return 4; }
                    if (b3A == 0x4A && b3B == 0x4D) { reversed = false; return 5; }
                    if (b3A == 0x4D && b3B == 0x4A) { reversed = true; return 5; }
                    if (b3A == 0x52 && b3B == 0x51) { reversed = false; return 6; }
                    if (b3A == 0x51 && b3B == 0x52) { reversed = true; return 6; }
                    if (b3A == 0x50 && b3B == 0x4F) { reversed = false; return 7; }
                    if (b3A == 0x4F && b3B == 0x50) { reversed = true; return 7; }
                }
                if (b2A == 0x01 && b2B == 0x01)
                {
                    if ((b3A == 0x56 || b3A == 0x2D) && (b3B == 0x57 || b3B == 0x2E)) { reversed = false; return 10; }
                    if ((b3A == 0x57 || b3A == 0x2E) && (b3B == 0x56 || b3B == 0x2D)) { reversed = true; return 10; }
                }
            }
            if (catA == 0x0A && catB == 0x0A && b2A == 0x00 && b2B == 0x00)
            {
                if (b3A == 0xEA && b3B == 0xE9) { reversed = false; return 8; }
                if (b3A == 0xE9 && b3B == 0xEA) { reversed = true; return 8; }
                if (b3A == 0xB6 && b3B == 0xB5) { reversed = false; return 9; }
                if (b3A == 0xB5 && b3B == 0xB6) { reversed = true; return 9; }
            }
            return 0;
        }

        // fullTelemetry = false: fast 3-command tray poll (Battery, Charging, Active DPI) — minimal radio & CPU activity
        // fullTelemetry = true : full query when opening or refreshing Control Center GUI
        public static RazerDeviceStatus GetStatus(bool fullTelemetry, RazerDeviceStatus previous)
        {
            lock (HidLock)
            {
                ushort pid;
                string path;
                SafeFileHandle h = OpenControlHandleLocked(out pid, out path, fullTelemetry);
                if (h == null)
                {
                    return TryGetBluetoothStatus(previous);
                }

                using (h)
                {
                    string[] info = SupportedPids[pid];
                    RazerDeviceStatus status = new RazerDeviceStatus
                    {
                        DeviceName = info[0],
                        ConnectionMode = info[1],
                        ProductId = pid,
                        DevicePath = path
                    };

                    // Carry forward static/rarely-changing fields from previous snapshot when doing a slim background poll
                    if (previous != null && previous.ProductId == pid)
                    {
                        status.PollingRateHz = previous.PollingRateHz;
                        status.PollingRateCode = previous.PollingRateCode;
                        status.DpiX = previous.DpiX;
                        status.DpiY = previous.DpiY;
                        status.ActiveDpiStage = previous.ActiveDpiStage;
                        status.DpiStageCount = previous.DpiStageCount;
                        Array.Copy(previous.DpiStages, status.DpiStages, 5);
                        status.IdleTimeSeconds = previous.IdleTimeSeconds;
                        status.LowBatteryThresholdPercent = previous.LowBatteryThresholdPercent;
                        status.FirmwareVersion = previous.FirmwareVersion;
                        status.ThumbButtonsMode = previous.ThumbButtonsMode;
                        status.ThumbButtonsReversed = previous.ThumbButtonsReversed;
                        status.TiltWheelMode = previous.TiltWheelMode;
                        status.TiltWheelReversed = previous.TiltWheelReversed;
                        status.BatteryMillivolts = previous.BatteryMillivolts;
                    }

                    // 1. Battery Level
                    bool batOk = TransactLocked(h, 0x07, 0x80, 0x02);
                    status.BatteryRaw = batOk ? sharedRespBuf[10] : (byte)0;
                    status.BatteryPercent = (int)Math.Round((status.BatteryRaw / 255.0) * 100.0);
                    status.IsAwake = (batOk && status.BatteryRaw > 0) || pid == 0x00D0 || pid == 0x00C7;

                    // If mouse wireless link is asleep, check if user switched to Wired USB-C or Bluetooth LE!
                    if (!status.IsAwake)
                    {
                        if (!fullTelemetry && (pid == 0x00D1 || pid == 0x00C8))
                        {
                            ushort rescanPid;
                            string rescanPath = FindControlInterface(out rescanPid);
                            if (rescanPath != null && (rescanPid == 0x00D0 || rescanPid == 0x00C7))
                            {
                                cachedDevicePath = null;
                                cachedPid = 0;
                                return GetStatus(true, previous);
                            }
                        }

                        RazerDeviceStatus bleFallback = TryGetBluetoothStatus(previous);
                        if (bleFallback != null)
                        {
                            return bleFallback;
                        }

                        return status;
                    }

                    // 2. Charging Status
                    if (TransactLocked(h, 0x07, 0x84, 0x02))
                    {
                        status.IsCharging = sharedRespBuf[10] != 0;
                    }

                    // 3. Active DPI (tracks physical DPI button presses)
                    if (TransactLocked(h, 0x04, 0x85, 0x07, new byte[] { 0x00 }))
                    {
                        status.DpiX = (sharedRespBuf[10] << 8) | sharedRespBuf[11];
                        status.DpiY = (sharedRespBuf[12] << 8) | sharedRespBuf[13];
                    }

                    if (!fullTelemetry && previous != null && previous.ProductId == pid && !string.IsNullOrEmpty(previous.FirmwareVersion))
                    {
                        return status;
                    }

                    // Full Telemetry (only on startup or when Control Center GUI is open / refreshed)
                    if (TransactLocked(h, 0x07, 0x85, 0x04))
                    {
                        int adc = (sharedRespBuf[10] << 8) | sharedRespBuf[11];
                        status.BatteryMillivolts = adc * 2;
                    }

                    if (TransactLocked(h, 0x00, 0x85, 0x01))
                    {
                        status.PollingRateCode = sharedRespBuf[9];
                        status.PollingRateHz = DecodePollingRate(sharedRespBuf[9]);
                    }

                    if (TransactLocked(h, 0x04, 0x86, 0x26, new byte[] { 0x01 }))
                    {
                        status.ActiveDpiStage = sharedRespBuf[10];
                        int cnt = Math.Min(5, (int)sharedRespBuf[11]);
                        status.DpiStageCount = cnt;
                        for (int i = 0; i < cnt; i++)
                        {
                            int off = 12 + i * 7;
                            status.DpiStages[i] = (sharedRespBuf[off + 1] << 8) | sharedRespBuf[off + 2];
                        }
                    }
                    if (status.DpiStageCount == 0)
                    {
                        status.DpiStageCount = 5;
                        status.ActiveDpiStage = 2;
                        status.DpiStages = new int[] { 400, 800, 1600, 3200, 6400 };
                    }

                    if (TransactLocked(h, 0x07, 0x83, 0x02))
                    {
                        status.IdleTimeSeconds = (sharedRespBuf[9] << 8) | sharedRespBuf[10];
                    }

                    if (TransactLocked(h, 0x07, 0x81, 0x01))
                    {
                        status.LowBatteryThresholdPercent = (int)Math.Round((sharedRespBuf[9] / 255.0) * 100.0 / 5.0) * 5;
                    }

                    if (TransactLocked(h, 0x00, 0x81, 0x02))
                    {
                        status.FirmwareVersion = string.Format("v{0}.{1:D2}", sharedRespBuf[9], sharedRespBuf[10]);
                    }

                    // Button bindings (0x04/0x05 and 0x34/0x35)
                    bool ok04 = TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, 0x04, 0x00 });
                    byte cat04 = sharedRespBuf[12], b2_04 = sharedRespBuf[14], b3_04 = sharedRespBuf[15];
                    bool ok05 = TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, 0x05, 0x00 });
                    byte cat05 = sharedRespBuf[12], b2_05 = sharedRespBuf[14], b3_05 = sharedRespBuf[15];
                    if (ok04 && ok05)
                        status.ThumbButtonsMode = DecodeButtonPairMode(cat04, b2_04, b3_04, cat05, b2_05, b3_05, out status.ThumbButtonsReversed);

                    bool ok34 = TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, 0x34, 0x00 });
                    byte cat34 = sharedRespBuf[12], b2_34 = sharedRespBuf[14], b3_34 = sharedRespBuf[15];
                    bool ok35 = TransactLocked(h, 0x02, 0x8C, 0x0A, new byte[] { 0x01, 0x35, 0x00 });
                    byte cat35 = sharedRespBuf[12], b2_35 = sharedRespBuf[14], b3_35 = sharedRespBuf[15];
                    if (ok34 && ok35)
                        status.TiltWheelMode = DecodeButtonPairMode(cat34, b2_34, b3_34, cat35, b2_35, b3_35, out status.TiltWheelReversed);

                    return status;
                }
            }
        }
    }

    public static class UiDrawHelper
    {
        public static GraphicsPath CreateRoundedRectPath(float x, float y, float w, float h, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float r = Math.Max(0.5f, Math.Min(radius, Math.Min(w, h) * 0.5f));
            float d = r * 2f;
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
        private Color fillNormal = Color.FromArgb(36, 40, 48);
        private Color borderNormal = Color.FromArgb(52, 58, 70);
        private bool isHovered = false;
        private bool isPressed = false;
        private int cornerRadius = 5;
        private Bitmap backdropImage = null;

        public Bitmap BackdropImage
        {
            get { return backdropImage; }
            set { backdropImage = value; Invalidate(); }
        }

        public Color FillColor
        {
            get { return fillNormal; }
            set { fillNormal = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return borderNormal; }
            set { borderNormal = value; Invalidate(); }
        }

        public int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = value; Invalidate(); }
        }

        public DarkRoundButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            this.FlatStyle = FlatStyle.Flat;
            this.FlatAppearance.BorderSize = 0;
            this.Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); isHovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); isHovered = false; isPressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs mevent) { base.OnMouseDown(mevent); if (mevent.Button == MouseButtons.Left) { isPressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs mevent) { base.OnMouseUp(mevent); isPressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (backdropImage != null && this.Left >= 0 && this.Top >= 0)
            {
                g.DrawImage(backdropImage, new Rectangle(0, 0, this.Width, this.Height), new Rectangle(this.Left, this.Top, this.Width, this.Height), GraphicsUnit.Pixel);
            }
            else
            {
                Color parentBg = this.Parent != null ? this.Parent.BackColor : Color.FromArgb(25, 28, 34);
                g.Clear(parentBg);
            }

            Color fill = fillNormal;
            if (!this.Enabled)
                fill = Color.FromArgb(30, 33, 40);
            else if (isPressed)
                fill = ControlPaint.Dark(fillNormal, 0.08f);
            else if (isHovered)
                fill = ControlPaint.Light(fillNormal, 0.08f);

            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, this.Width - 2f, this.Height - 2f, cornerRadius))
            using (SolidBrush br = new SolidBrush(fill))
            using (Pen pen = new Pen(borderNormal, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(pen, path);
            }

            Color fg = this.Enabled ? this.ForeColor : Color.FromArgb(110, 115, 125);
            TextRenderer.DrawText(g, this.Text, this.Font, new Rectangle(0, 0, this.Width, this.Height), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    public class DarkSlider : Control
    {
        private int minValue = 0;
        private int maxValue = 100;
        private int stepSize = 1;
        private int currentValue = 50;
        private bool isDragging = false;

        public event EventHandler ValueChanged;

        public int Minimum
        {
            get { return minValue; }
            set { minValue = value; if (currentValue < minValue) currentValue = minValue; Invalidate(); }
        }

        public int Maximum
        {
            get { return maxValue; }
            set { maxValue = Math.Max(minValue + 1, value); if (currentValue > maxValue) currentValue = maxValue; Invalidate(); }
        }

        public int Step
        {
            get { return stepSize; }
            set { stepSize = Math.Max(1, value); }
        }

        public int Value
        {
            get { return currentValue; }
            set
            {
                int clamped = Math.Max(minValue, Math.Min(maxValue, value));
                if (currentValue != clamped)
                {
                    currentValue = clamped;
                    Invalidate();
                }
            }
        }

        public DarkSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            this.Cursor = Cursors.Hand;
            this.TabStop = true;
        }

        private void SetValueFromUser(int rawVal)
        {
            int snapped = minValue + (int)Math.Round((rawVal - minValue) / (double)stepSize) * stepSize;
            int clamped = Math.Max(minValue, Math.Min(maxValue, snapped));
            if (clamped != currentValue)
            {
                currentValue = clamped;
                Invalidate();
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        private int XToValue(int x)
        {
            int pad = 8;
            int trackW = Math.Max(1, this.Width - pad * 2);
            double ratio = Math.Max(0.0, Math.Min(1.0, (x - pad) / (double)trackW));
            return minValue + (int)Math.Round(ratio * (maxValue - minValue));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left)
            {
                this.Focus();
                isDragging = true;
                SetValueFromUser(XToValue(e.X));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (isDragging && (e.Button & MouseButtons.Left) == MouseButtons.Left)
            {
                SetValueFromUser(XToValue(e.X));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            isDragging = false;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int deltaSteps = e.Delta > 0 ? 1 : -1;
            SetValueFromUser(currentValue + deltaSteps * stepSize);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(this.BackColor);

            int pad = 8;
            int trackW = Math.Max(2, this.Width - pad * 2);
            int cy = this.Height / 2;
            double ratio = (maxValue > minValue) ? (currentValue - minValue) / (double)(maxValue - minValue) : 0.0;
            int fillW = (int)Math.Round(ratio * trackW);
            int thumbX = pad + fillW;

            using (SolidBrush trackBg = new SolidBrush(Color.FromArgb(44, 49, 58)))
            using (SolidBrush trackFg = new SolidBrush(Color.FromArgb(68, 214, 44)))
            using (SolidBrush thumbFill = new SolidBrush(Color.FromArgb(240, 242, 245)))
            using (Pen thumbRing = new Pen(Color.FromArgb(68, 214, 44), 2f))
            {
                g.FillRectangle(trackBg, pad, cy - 3, trackW, 6);
                if (fillW > 0)
                    g.FillRectangle(trackFg, pad, cy - 3, fillW, 6);

                Rectangle thumbRect = new Rectangle(thumbX - 7, cy - 7, 14, 14);
                g.FillEllipse(thumbFill, thumbRect);
                g.DrawEllipse(thumbRing, thumbRect);
            }
        }
    }

    public class DarkComboBox : ComboBox
    {
        public DarkComboBox()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            this.DropDownStyle = ComboBoxStyle.DropDownList;
            this.DrawMode = DrawMode.OwnerDrawFixed;
            this.FlatStyle = FlatStyle.Flat;
            this.ItemHeight = 21;
            this.BackColor = Color.FromArgb(36, 40, 48);
            this.ForeColor = Color.FromArgb(240, 242, 245);
            this.Cursor = Cursors.Hand;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= this.Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color bg = selected ? Color.FromArgb(48, 64, 52) : Color.FromArgb(32, 36, 43);
            Color fg = selected ? Color.FromArgb(68, 214, 44) : Color.FromArgb(240, 242, 245);
            using (SolidBrush br = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(br, e.Bounds);
            }
            string txt = this.Items[e.Index].ToString();
            Rectangle textRect = new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, txt, this.Font, textRect, fg, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F) // WM_PAINT
            {
                using (Graphics g = Graphics.FromHwnd(this.Handle))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    Color parentBg = this.Parent != null ? this.Parent.BackColor : Color.FromArgb(25, 28, 34);
                    g.Clear(parentBg);

                    Color bg = Color.FromArgb(36, 40, 48);
                    Color border = (this.Focused || this.DroppedDown) ? Color.FromArgb(68, 214, 44) : Color.FromArgb(58, 64, 76);
                    using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, this.Width - 2f, this.Height - 2f, 5f))
                    using (SolidBrush br = new SolidBrush(bg))
                    using (Pen pen = new Pen(border, 1f))
                    using (SolidBrush arrowBr = new SolidBrush(Color.FromArgb(165, 172, 184)))
                    {
                        g.FillPath(br, path);
                        g.DrawPath(pen, path);

                        string txt = this.SelectedIndex >= 0 ? this.Items[this.SelectedIndex].ToString() : "";
                        Rectangle textRect = new Rectangle(8, 1, this.Width - 28, this.Height - 2);
                        TextRenderer.DrawText(g, txt, this.Font, textRect, this.ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                        int ax = this.Width - 15;
                        int ay = this.Height / 2 - 2;
                        Point[] tri = new Point[] { new Point(ax - 4, ay), new Point(ax + 4, ay), new Point(ax, ay + 5) };
                        g.FillPolygon(arrowBr, tri);
                    }
                }
            }
        }
    }

    public class DarkNumberBox : Panel
    {
        private readonly TextBox innerBox;
        private int minValue = 100;
        private int maxValue = 30000;
        private int stepSize = 50;
        private int currentValue = 1600;
        private bool suppressTextEvent = false;

        public event EventHandler ValueChanged;

        public int Value
        {
            get { return currentValue; }
            set
            {
                int clamped = Math.Max(minValue, Math.Min(maxValue, value));
                currentValue = clamped;
                suppressTextEvent = true;
                innerBox.Text = currentValue.ToString();
                suppressTextEvent = false;
            }
        }

        public DarkNumberBox(int min, int max, int step, int initial, Font font)
        {
            this.minValue = min;
            this.maxValue = max;
            this.stepSize = step;
            this.currentValue = initial;
            this.BackColor = Color.FromArgb(36, 40, 48);

            innerBox = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = Color.FromArgb(36, 40, 48),
                ForeColor = Color.FromArgb(240, 242, 245),
                Font = font,
                TextAlign = HorizontalAlignment.Center,
                Text = initial.ToString()
            };

            innerBox.GotFocus += (s, e) => this.Invalidate();
            innerBox.LostFocus += (s, e) => { CommitText(); this.Invalidate(); };
            innerBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    CommitText();
                }
                else if (e.KeyCode == Keys.Up)
                {
                    e.SuppressKeyPress = true;
                    SetUserValue(currentValue + stepSize);
                }
                else if (e.KeyCode == Keys.Down)
                {
                    e.SuppressKeyPress = true;
                    SetUserValue(currentValue - stepSize);
                }
            };
            innerBox.MouseWheel += (s, e) =>
            {
                SetUserValue(currentValue + (e.Delta > 0 ? stepSize : -stepSize));
            };

            this.Controls.Add(innerBox);
            this.Resize += (s, e) => LayoutInner();
        }

        private void LayoutInner()
        {
            int th = innerBox.PreferredHeight;
            int ty = Math.Max(2, (this.Height - th) / 2);
            innerBox.Location = new Point(4, ty);
            innerBox.Width = Math.Max(10, this.Width - 8);
        }

        private void SetUserValue(int raw)
        {
            int clamped = Math.Max(minValue, Math.Min(maxValue, raw));
            suppressTextEvent = true;
            innerBox.Text = clamped.ToString();
            suppressTextEvent = false;
            if (clamped != currentValue)
            {
                currentValue = clamped;
                if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        public void CommitText()
        {
            if (suppressTextEvent) return;
            int parsed;
            if (int.TryParse(innerBox.Text.Trim(), out parsed))
            {
                SetUserValue(parsed);
            }
            else
            {
                suppressTextEvent = true;
                innerBox.Text = currentValue.ToString();
                suppressTextEvent = false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color parentBg = this.Parent != null ? this.Parent.BackColor : Color.FromArgb(25, 28, 34);
            g.Clear(parentBg);
            Color border = innerBox.Focused ? Color.FromArgb(68, 214, 44) : Color.FromArgb(58, 64, 76);
            using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, this.Width - 2f, this.Height - 2f, 5f))
            using (SolidBrush br = new SolidBrush(this.BackColor))
            using (Pen p = new Pen(border, 1f))
            {
                g.FillPath(br, path);
                g.DrawPath(p, path);
            }
        }
    }

    // Click-through, non-activating OSD toast banner for Game Boost On/Off (never steals game focus or triggers Windows Focus Assist mute)
    public class GameBoostToastForm : Form
    {
        private static GameBoostToastForm activeToast = null;
        private readonly System.Windows.Forms.Timer closeTimer;
        private readonly string titleText;
        private readonly string subText;
        private readonly Color accentColor;
        private readonly Font fTitle = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        private readonly Font fSub = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private Bitmap toastIcon = null;

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                const int WS_EX_TOPMOST = 0x00000008;
                const int WS_EX_TRANSPARENT = 0x00000020;
                const int WS_EX_TOOLWINDOW = 0x00000080;
                const int WS_EX_NOACTIVATE = 0x08000000;
                cp.ExStyle |= WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                return cp;
            }
        }

        private GameBoostToastForm(string title, string subtitle, Color accent)
        {
            this.titleText = title;
            this.subText = subtitle;
            this.accentColor = accent;

            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.Manual;
            this.Size = new Size(320, 62);
            this.BackColor = Color.FromArgb(25, 28, 34);
            this.Opacity = 0.96;

            Rectangle work = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(work.Right - this.Width - 16, work.Top + 16);

            try
            {
                Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.icon256.png");
                if (rs != null)
                {
                    using (rs) { toastIcon = new Bitmap(rs); }
                }
            }
            catch { }

            using (GraphicsPath gp = UiDrawHelper.CreateRoundedRectPath(0, 0, this.Width, this.Height, 8f))
            {
                this.Region = new Region(gp);
            }

            closeTimer = new System.Windows.Forms.Timer();
            closeTimer.Interval = 2600;
            closeTimer.Tick += (s, e) =>
            {
                closeTimer.Stop();
                this.Close();
            };
            closeTimer.Start();
        }

        public static void ShowToast(string title, string subtitle, bool isActivated)
        {
            try
            {
                if (activeToast != null && !activeToast.IsDisposed)
                {
                    activeToast.Close();
                    activeToast.Dispose();
                    activeToast = null;
                }
                Color accent = isActivated ? Color.FromArgb(230, 90, 255) : Color.FromArgb(68, 214, 44);
                activeToast = new GameBoostToastForm(title, subtitle, accent);
                activeToast.Show();
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.FromArgb(25, 28, 34));

            using (SolidBrush stripeBr = new SolidBrush(accentColor))
            using (Pen borderPen = new Pen(Color.FromArgb(56, 62, 74), 1f))
            using (GraphicsPath borderPath = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, this.Width - 2f, this.Height - 2f, 8f))
            {
                g.FillRectangle(stripeBr, 0, 0, 5, this.Height);
                g.DrawPath(borderPen, borderPath);
            }

            int textX = 16;
            if (toastIcon != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(toastIcon, new Rectangle(14, 13, 36, 36));
                textX = 58;
            }

            TextRenderer.DrawText(g, titleText, fTitle, new Rectangle(textX, 10, this.Width - textX - 10, 22), accentColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, subText, fSub, new Rectangle(textX, 32, this.Width - textX - 10, 20), Color.FromArgb(215, 220, 228), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (closeTimer != null) closeTimer.Dispose();
                fTitle.Dispose();
                fSub.Dispose();
                if (toastIcon != null) { toastIcon.Dispose(); toastIcon = null; }
            }
            base.Dispose(disposing);
        }
    }

    public class DashboardForm : Form
    {
        private readonly TrayApplicationContext app;
        private bool isPopulating = false;
        private bool hasPendingChanges = false;

        private static readonly Color BgDark = Color.FromArgb(16, 18, 22);
        private static readonly Color CardBg = Color.FromArgb(25, 28, 34);
        private static readonly Color CardBorder = Color.FromArgb(46, 51, 61);
        private static readonly Color ControlBg = Color.FromArgb(36, 40, 48);
        private static readonly Color RazerGreen = Color.FromArgb(68, 214, 44);
        private static readonly Color AccentCyan = Color.FromArgb(0, 210, 255);
        private static readonly Color AccentMagenta = Color.FromArgb(230, 90, 255);
        private static readonly Color AccentAmber = Color.FromArgb(255, 195, 50);
        private static readonly Color TextPrimary = Color.FromArgb(240, 242, 245);
        private static readonly Color TextSecondary = Color.FromArgb(150, 157, 170);

        // Shared GDI resources for this form instance (disposed when window closes)
        private readonly Font fontTitle = new Font("Segoe UI", 14.5f, FontStyle.Bold);
        private readonly Font fontBigPct = new Font("Segoe UI", 22f, FontStyle.Bold);
        private readonly Font fontSection = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font fontBoldBtn = new Font("Segoe UI", 9f, FontStyle.Bold);
        private readonly Font fontRegular = new Font("Segoe UI", 9f, FontStyle.Regular);
        private readonly Font fontSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private readonly Font fontStage = new Font("Segoe UI", 8f, FontStyle.Bold);
        private readonly Pen penCardBorder = new Pen(Color.FromArgb(46, 51, 61), 1);
        private readonly Pen penDivider = new Pen(Color.FromArgb(42, 46, 55), 1);
        private Icon formAppIcon = null;
        private Icon titlebarIcon = null;
        private Bitmap headerIconBmp = null;
        private Bitmap bgCanvasBmp = null;

        private class FrostedCardPanel : Panel
        {
            public Bitmap BackdropImage { get; set; }
            public Pen BorderPen { get; set; }
            public Color CardFillColor { get; set; }

            public FrostedCardPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                if (BackdropImage != null)
                {
                    e.Graphics.DrawImage(BackdropImage, new Rectangle(0, 0, this.Width, this.Height), new Rectangle(this.Left, this.Top, this.Width, this.Height), GraphicsUnit.Pixel);
                }
                else
                {
                    base.OnPaintBackground(e);
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath path = UiDrawHelper.CreateRoundedRectPath(0.5f, 0.5f, this.Width - 2f, this.Height - 2f, 8f))
                using (SolidBrush br = new SolidBrush(CardFillColor))
                {
                    e.Graphics.FillPath(br, path);
                    if (BorderPen != null)
                        e.Graphics.DrawPath(BorderPen, path);
                }
            }
        }

        private Label lblDeviceTitle;
        private Label lblConnectionBadge;
        private Label lblBatteryBig;
        private Label lblBatterySub;
        private Label lblLastChargedCard;
        private Panel pnlBatteryBar;
        private int currentBarPct = 0;
        private bool currentBarCharging = false;

        private DarkRoundButton[] btnPollRates = new DarkRoundButton[4];
        private readonly int[] pollRateValues = new int[] { 125, 250, 500, 1000 };
        private int stagedPollingRate = 250;
        private CheckBox chkSyncMonitor;
        private CheckBox chkGameBoost;
        private CheckBox chkNotifyBoostOn;
        private CheckBox chkNotifyBoostOff;
        private Label lblGameBoostStatus;
        private HashSet<string> stagedCustomGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> stagedExcludedApps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private bool customGamesModified = false;
        private bool excludedAppsModified = false;

        private DarkSlider sldActiveDpi;
        private DarkNumberBox numActiveDpi;
        private DarkNumberBox[] numStages = new DarkNumberBox[5];
        private DarkRoundButton[] btnStages = new DarkRoundButton[5];
        private int selectedStageIndex = 2; // 0-based (Stage 3)
        private bool activeDpiEdited = false;
        private bool stagesEdited = false;

        private DarkComboBox cmbThumbMode;
        private CheckBox chkThumbReverse;
        private DarkComboBox cmbTiltMode;
        private CheckBox chkTiltReverse;

        private DarkComboBox cmbIdleMinutes;
        private DarkComboBox cmbLowBatPct;
        private DarkComboBox cmbChromaEffect;
        private DarkSlider sldChromaBrightness;
        private Label lblChromaBrightnessVal;
        private CheckBox chkLowBatRedRgb;
        private DarkRoundButton btnPickColor;
        private Color selectedChromaColor = Color.FromArgb(68, 214, 44);
        private bool chromaEdited = false;

        private CheckBox chkAutoStart;
        private CheckBox chkStartMinimized;
        private DarkComboBox cmbRefreshInterval;

        private Label lblApplyStatus;
        private DarkRoundButton btnApply;
        private DarkRoundButton btnDefaults;
        private DarkRoundButton btnRefreshNow;

        public DashboardForm(TrayApplicationContext context)
        {
            this.app = context;
            InitializeDashboardUi();
            RefreshFromContext(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fontTitle.Dispose();
                fontBigPct.Dispose();
                fontSection.Dispose();
                fontBoldBtn.Dispose();
                fontRegular.Dispose();
                fontSmall.Dispose();
                fontStage.Dispose();
                penCardBorder.Dispose();
                penDivider.Dispose();
                if (bgCanvasBmp != null)
                {
                    bgCanvasBmp.Dispose();
                    bgCanvasBmp = null;
                }
                if (headerIconBmp != null)
                {
                    headerIconBmp.Dispose();
                    headerIconBmp = null;
                }
                if (titlebarIcon != null)
                {
                    titlebarIcon.Dispose();
                    titlebarIcon = null;
                }
                if (formAppIcon != null)
                {
                    formAppIcon.Dispose();
                    formAppIcon = null;
                }
            }
            base.Dispose(disposing);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeWin32.EnableDarkTitleBar(this.Handle);
            if (titlebarIcon != null)
            {
                NativeWin32.SendMessage(this.Handle, 0x0080, IntPtr.Zero, titlebarIcon.Handle);
            }
            if (formAppIcon != null)
            {
                NativeWin32.SendMessage(this.Handle, 0x0080, (IntPtr)1, formAppIcon.Handle);
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (bgCanvasBmp != null)
            {
                e.Graphics.DrawImageUnscaled(bgCanvasBmp, 0, 0);
            }
            else
            {
                base.OnPaintBackground(e);
            }
        }

        private void LoadBackgroundCanvas()
        {
            try
            {
                Stream bgStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.bg.jpg");
                if (bgStream == null) return;
                using (bgStream)
                using (Image raw = Image.FromStream(bgStream))
                {
                    int w = 880, h = 708;
                    Bitmap canvas = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(canvas))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.Clear(BgDark);

                        float scale = Math.Max((float)w / raw.Width, (float)h / raw.Height);
                        float dw = raw.Width * scale;
                        float dh = raw.Height * scale;
                        float dx = (w - dw) / 2f;
                        float dy = (h - dh) / 2f;
                        g.DrawImage(raw, dx, dy, dw, dh);

                        using (SolidBrush scrim = new SolidBrush(Color.FromArgb(148, 14, 17, 22)))
                        {
                            g.FillRectangle(scrim, 0, 0, w, h);
                        }
                    }
                    bgCanvasBmp = canvas;
                }
            }
            catch { }
        }

        private void InitializeDashboardUi()
        {
            this.Text = "Razer Pro Click V2 \u2014 Hardware Control Center";
            this.ClientSize = new Size(880, 708);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgDark;
            this.ForeColor = TextPrimary;
            this.Font = fontRegular;
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.DoubleBuffered = true;
            LoadBackgroundCanvas();
            try
            {
                formAppIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (formAppIcon != null)
                {
                    this.Icon = formAppIcon;
                }
                Stream tbStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.titlebar.ico");
                if (tbStream != null)
                {
                    using (tbStream)
                    {
                        titlebarIcon = new Icon(tbStream, 16, 16);
                    }
                }
                Stream resStream = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.icon256.png");
                if (resStream != null)
                {
                    using (resStream)
                    {
                        headerIconBmp = new Bitmap(resStream);
                    }
                }
                else if (formAppIcon != null)
                {
                    headerIconBmp = formAppIcon.ToBitmap();
                }
            }
            catch { }

            int leftX = 16;
            int rightX = 446;
            int halfW = 418;
            int fullW = 848;

            // =========================================================================
            // 1. HERO HEADER CARD (x=16, y=14, w=848, h=102)
            // =========================================================================
            Panel cardHero = CreateCard(leftX, 14, fullW, 102);
            this.Controls.Add(cardHero);

            Panel pnlHeroIcon = new Panel
            {
                Location = new Point(16, 14),
                Size = new Size(44, 44),
                BackColor = CardBg
            };
            pnlHeroIcon.Paint += (s, e) =>
            {
                if (headerIconBmp != null)
                {
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.DrawImage(headerIconBmp, new Rectangle(0, 0, 44, 44));
                }
            };
            cardHero.Controls.Add(pnlHeroIcon);

            lblDeviceTitle = new Label
            {
                Text = "Razer Pro Click V2",
                Font = fontTitle,
                ForeColor = RazerGreen,
                Location = new Point(72, 11),
                Size = new Size(340, 28),
                UseMnemonic = false
            };
            cardHero.Controls.Add(lblDeviceTitle);

            lblConnectionBadge = new Label
            {
                Text = "2.4GHz Wireless  \u2022  PID_00D1  \u2022  FW v1.00",
                Font = fontSmall,
                ForeColor = TextSecondary,
                Location = new Point(74, 41),
                Size = new Size(340, 18),
                UseMnemonic = false
            };
            cardHero.Controls.Add(lblConnectionBadge);

            lblBatterySub = new Label
            {
                Text = "Reading telemetry...",
                Font = fontSmall,
                ForeColor = TextPrimary,
                Location = new Point(416, 15),
                Size = new Size(300, 18),
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
            cardHero.Controls.Add(lblBatterySub);

            lblLastChargedCard = new Label
            {
                Text = "Last Charged: --",
                Font = fontSmall,
                ForeColor = TextSecondary,
                Location = new Point(416, 41),
                Size = new Size(300, 18),
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
            cardHero.Controls.Add(lblLastChargedCard);

            lblBatteryBig = new Label
            {
                Text = "--%",
                Font = fontBigPct,
                ForeColor = RazerGreen,
                Location = new Point(720, 11),
                Size = new Size(112, 46),
                TextAlign = ContentAlignment.MiddleRight,
                UseMnemonic = false
            };
            cardHero.Controls.Add(lblBatteryBig);

            pnlBatteryBar = new Panel
            {
                Location = new Point(16, 74),
                Size = new Size(fullW - 32, 12),
                BackColor = CardBg
            };
            pnlBatteryBar.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                int w = pnlBatteryBar.Width;
                int h = pnlBatteryBar.Height;
                using (GraphicsPath bgPath = UiDrawHelper.CreateRoundedRectPath(0, 0, w - 1, h - 1, 5f))
                using (SolidBrush bgBr = new SolidBrush(Color.FromArgb(38, 43, 52)))
                {
                    e.Graphics.FillPath(bgBr, bgPath);
                }
                int fillW = Math.Max(0, Math.Min(w, (int)Math.Round((currentBarPct / 100.0) * w)));
                Color barCol = currentBarCharging ? AccentCyan : (currentBarPct <= 15 ? Color.FromArgb(255, 75, 75) : (currentBarPct <= 35 ? Color.FromArgb(255, 200, 40) : RazerGreen));
                if (fillW > 2)
                {
                    using (GraphicsPath fgPath = UiDrawHelper.CreateRoundedRectPath(0, 0, fillW - 1, h - 1, 5f))
                    using (SolidBrush br = new SolidBrush(barCol))
                    {
                        e.Graphics.FillPath(br, fgPath);
                    }
                }
            };
            cardHero.Controls.Add(pnlBatteryBar);

            // =========================================================================
            // 2A. TOP-LEFT CARD: POLLING RATE & GAME BOOST (x=16, y=128, w=418, h=226)
            // =========================================================================
            Panel cardPoll = CreateCard(leftX, 128, halfW, 226);
            this.Controls.Add(cardPoll);

            cardPoll.Controls.Add(CreateSectionHeader("POLLING RATE & GAME BOOST", 16, 12));

            for (int i = 0; i < 4; i++)
            {
                int rate = pollRateValues[i];
                DarkRoundButton btn = new DarkRoundButton
                {
                    Text = rate + " Hz",
                    Tag = rate,
                    Location = new Point(16 + i * 98, 36),
                    Size = new Size(92, 32),
                    FillColor = ControlBg,
                    BorderColor = CardBorder,
                    ForeColor = TextPrimary,
                    Font = fontBoldBtn,
                    UseMnemonic = false
                };
                btn.Click += (s, e) =>
                {
                    if (isPopulating) return;
                    stagedPollingRate = (int)((DarkRoundButton)s).Tag;
                    isPopulating = true;
                    chkSyncMonitor.Checked = false;
                    isPopulating = false;
                    UpdatePollButtonHighlights();
                    MarkPending("Pending polling rate change \u2014 click Apply Changes to save");
                };
                cardPoll.Controls.Add(btn);
                btnPollRates[i] = btn;
            }

            int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
            int syncHz = RazerHid.GetClosestSupportedRateForDisplay(dispHz);

            chkSyncMonitor = new CheckBox
            {
                Text = string.Format("Sync Desktop Rate with Display ({0} Hz \u2192 {1} Hz)", dispHz, syncHz),
                Location = new Point(16, 78),
                AutoSize = true,
                ForeColor = TextPrimary,
                UseMnemonic = false
            };
            chkSyncMonitor.CheckedChanged += (s, e) =>
            {
                if (isPopulating) return;
                if (chkSyncMonitor.Checked)
                {
                    int curDisp = NativeWin32.GetPrimaryDisplayRefreshRate();
                    stagedPollingRate = RazerHid.GetClosestSupportedRateForDisplay(curDisp);
                    UpdatePollButtonHighlights();
                }
                MarkPending();
            };
            cardPoll.Controls.Add(chkSyncMonitor);

            chkGameBoost = new CheckBox
            {
                Text = "Auto-Boost to 1000 Hz in Games (Desktop Apps Excluded)",
                Location = new Point(16, 103),
                AutoSize = true,
                ForeColor = TextPrimary,
                UseMnemonic = false
            };
            chkGameBoost.CheckedChanged += (s, e) =>
            {
                if (isPopulating) return;
                MarkPending();
            };
            cardPoll.Controls.Add(chkGameBoost);

            chkNotifyBoostOn = new CheckBox
            {
                Text = "Notify When Activated",
                Location = new Point(16, 128),
                AutoSize = true,
                ForeColor = TextSecondary,
                UseMnemonic = false
            };
            chkNotifyBoostOn.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPoll.Controls.Add(chkNotifyBoostOn);

            chkNotifyBoostOff = new CheckBox
            {
                Text = "Notify When Disabled",
                Location = new Point(214, 128),
                AutoSize = true,
                ForeColor = TextSecondary,
                UseMnemonic = false
            };
            chkNotifyBoostOff.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPoll.Controls.Add(chkNotifyBoostOff);

            lblGameBoostStatus = new Label
            {
                Text = "Game Boost: Standby",
                Location = new Point(16, 156),
                Size = new Size(386, 18),
                AutoEllipsis = true,
                Font = fontSection,
                ForeColor = RazerGreen,
                UseMnemonic = false
            };
            cardPoll.Controls.Add(lblGameBoostStatus);

            DarkRoundButton btnAddGame = CreateSecondaryButton("+ Add Game", 16, 184, 124, 28);
            btnAddGame.Font = fontSmall;
            btnAddGame.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Select a Game Executable to Trigger 1000 Hz Polling Rate";
                    ofd.Filter = "Executable Files (*.exe)|*.exe";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        string procName = Path.GetFileNameWithoutExtension(ofd.FileName);
                        if (!string.IsNullOrEmpty(procName))
                        {
                            stagedExcludedApps.Remove(procName);
                            stagedCustomGames.Add(procName);
                            customGamesModified = true;
                            excludedAppsModified = true;
                            MarkPending("Added '" + procName + ".exe' to games \u2014 click Apply Changes");
                        }
                    }
                }
            };
            cardPoll.Controls.Add(btnAddGame);

            DarkRoundButton btnExcludeApp = CreateSecondaryButton("Exclude App", 147, 184, 124, 28);
            btnExcludeApp.Font = fontSmall;
            btnExcludeApp.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog())
                {
                    ofd.Title = "Select a Desktop App (.exe) to Never Trigger Game Boost";
                    ofd.Filter = "Executable Files (*.exe)|*.exe";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        string procName = Path.GetFileNameWithoutExtension(ofd.FileName);
                        if (!string.IsNullOrEmpty(procName))
                        {
                            stagedCustomGames.Remove(procName);
                            stagedExcludedApps.Add(procName);
                            customGamesModified = true;
                            excludedAppsModified = true;
                            MarkPending("Excluded '" + procName + ".exe' \u2014 click Apply Changes");
                        }
                    }
                }
            };
            cardPoll.Controls.Add(btnExcludeApp);

            DarkRoundButton btnClearGames = CreateSecondaryButton("Reset Lists", 278, 184, 124, 28);
            btnClearGames.Font = fontSmall;
            btnClearGames.Click += (s, e) =>
            {
                stagedCustomGames.Clear();
                stagedExcludedApps.Clear();
                customGamesModified = true;
                excludedAppsModified = true;
                MarkPending("Reset custom game & excluded app lists \u2014 click Apply Changes");
            };
            cardPoll.Controls.Add(btnClearGames);

            // =========================================================================
            // 2B. TOP-RIGHT CARD: DPI SENSITIVITY & 5 STAGES (x=446, y=128, w=418, h=226)
            // =========================================================================
            Panel cardDpi = CreateCard(rightX, 128, halfW, 226);
            this.Controls.Add(cardDpi);

            cardDpi.Controls.Add(CreateSectionHeader("DPI SENSITIVITY & ONBOARD STAGES", 16, 12));

            cardDpi.Controls.Add(new Label
            {
                Text = "Active Sensitivity (100 \u2013 30,000 DPI):",
                Location = new Point(16, 44),
                Size = new Size(280, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            numActiveDpi = new DarkNumberBox(100, 30000, 50, 1600, fontBoldBtn)
            {
                Location = new Point(312, 39),
                Size = new Size(90, 28)
            };
            cardDpi.Controls.Add(numActiveDpi);

            sldActiveDpi = new DarkSlider
            {
                Minimum = 100,
                Maximum = 30000,
                Step = 50,
                Value = 1600,
                BackColor = CardBg,
                Location = new Point(12, 78),
                Size = new Size(394, 24)
            };
            cardDpi.Controls.Add(sldActiveDpi);

            sldActiveDpi.ValueChanged += (s, e) =>
            {
                if (isPopulating) return;
                isPopulating = true;
                numActiveDpi.Value = sldActiveDpi.Value;
                isPopulating = false;
                activeDpiEdited = true;
                MarkPending();
            };

            numActiveDpi.ValueChanged += (s, e) =>
            {
                if (isPopulating) return;
                isPopulating = true;
                sldActiveDpi.Value = numActiveDpi.Value;
                isPopulating = false;
                activeDpiEdited = true;
                MarkPending();
            };

            cardDpi.Controls.Add(new Label
            {
                Text = "Onboard Hardware Stages (click stage to activate):",
                Font = fontSmall,
                Location = new Point(16, 116),
                Size = new Size(386, 18),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            int[] defaultStg = new int[] { 400, 800, 1600, 3200, 6400 };
            for (int i = 0; i < 5; i++)
            {
                int idx = i;
                int stgX = 16 + i * 78;

                DarkRoundButton btnStg = new DarkRoundButton
                {
                    Text = "Stage " + (i + 1),
                    Tag = idx,
                    Location = new Point(stgX, 142),
                    Size = new Size(74, 28),
                    FillColor = ControlBg,
                    BorderColor = CardBorder,
                    ForeColor = TextSecondary,
                    Font = fontStage,
                    UseMnemonic = false
                };
                btnStg.Click += (s, e) =>
                {
                    if (isPopulating) return;
                    selectedStageIndex = (int)((DarkRoundButton)s).Tag;
                    UpdateStageButtonHighlights();
                    int stageDpi = numStages[selectedStageIndex].Value;
                    isPopulating = true;
                    numActiveDpi.Value = stageDpi;
                    sldActiveDpi.Value = stageDpi;
                    isPopulating = false;
                    stagesEdited = true;
                    activeDpiEdited = true;
                    MarkPending();
                };
                cardDpi.Controls.Add(btnStg);
                btnStages[i] = btnStg;

                DarkNumberBox boxStg = new DarkNumberBox(100, 30000, 50, defaultStg[i], fontRegular)
                {
                    Location = new Point(stgX, 176),
                    Size = new Size(74, 28)
                };
                boxStg.ValueChanged += (s, e) =>
                {
                    if (isPopulating) return;
                    if (selectedStageIndex == idx)
                    {
                        isPopulating = true;
                        numActiveDpi.Value = boxStg.Value;
                        sldActiveDpi.Value = boxStg.Value;
                        isPopulating = false;
                        activeDpiEdited = true;
                    }
                    stagesEdited = true;
                    MarkPending();
                };
                cardDpi.Controls.Add(boxStg);
                numStages[i] = boxStg;
            }
            UpdateStageButtonHighlights();

            // =========================================================================
            // 3. MIDDLE FULL-WIDTH CARD: 2-COLUMN BUTTON REMAPPING (x=16, y=366, w=848, h=106)
            // =========================================================================
            Panel cardButtons = CreateCard(leftX, 366, fullW, 106);
            cardButtons.Paint += (s, e) =>
            {
                e.Graphics.DrawLine(penDivider, 424, 38, 424, 92);
            };
            this.Controls.Add(cardButtons);

            cardButtons.Controls.Add(CreateSectionHeader("ONBOARD HARDWARE BUTTON REMAPPING (STORED IN MOUSE FLASH)", 16, 12));

            cardButtons.Controls.Add(new Label
            {
                Text = "Thumb Side Buttons (Buttons 4 & 5)",
                Location = new Point(16, 38),
                Size = new Size(290, 20),
                ForeColor = TextPrimary,
                UseMnemonic = false
            });

            chkThumbReverse = new CheckBox
            {
                Text = "Reverse",
                Location = new Point(340, 38),
                Size = new Size(72, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            };
            chkThumbReverse.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardButtons.Controls.Add(chkThumbReverse);

            cmbThumbMode = new DarkComboBox
            {
                Location = new Point(16, 62),
                Size = new Size(392, 28)
            };
            cmbThumbMode.Items.AddRange(RazerHid.ButtonPairLabels);
            cmbThumbMode.SelectedIndexChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardButtons.Controls.Add(cmbThumbMode);

            cardButtons.Controls.Add(new Label
            {
                Text = "Scroll Wheel Tilt (Left & Right Tilt)",
                Location = new Point(440, 38),
                Size = new Size(290, 20),
                ForeColor = TextPrimary,
                UseMnemonic = false
            });

            chkTiltReverse = new CheckBox
            {
                Text = "Reverse",
                Location = new Point(764, 38),
                Size = new Size(72, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            };
            chkTiltReverse.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardButtons.Controls.Add(chkTiltReverse);

            cmbTiltMode = new DarkComboBox
            {
                Location = new Point(440, 62),
                Size = new Size(392, 28)
            };
            cmbTiltMode.Items.AddRange(RazerHid.ButtonPairLabels);
            cmbTiltMode.SelectedIndexChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardButtons.Controls.Add(cmbTiltMode);

            // =========================================================================
            // 4A. BOTTOM-LEFT CARD: CHROMA UNDERGLOW LIGHTING (x=16, y=484, w=418, h=158)
            // =========================================================================
            Panel cardChroma = CreateCard(leftX, 484, halfW, 158);
            this.Controls.Add(cardChroma);

            cardChroma.Controls.Add(CreateSectionHeader("CHROMA UNDERGLOW LIGHTING", 16, 12));

            cardChroma.Controls.Add(new Label
            {
                Text = "Effect:",
                Location = new Point(16, 44),
                Size = new Size(56, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            cmbChromaEffect = new DarkComboBox
            {
                Location = new Point(76, 39),
                Size = new Size(232, 28)
            };
            cmbChromaEffect.Items.AddRange(new object[] { "Off (Battery Saver)", "Spectrum Cycling", "Wave", "Static Color", "Breathing Color" });
            cmbChromaEffect.SelectedIndex = 1;
            cmbChromaEffect.SelectedIndexChanged += (s, e) =>
            {
                if (!isPopulating)
                {
                    chromaEdited = true;
                    MarkPending();
                }
            };
            cardChroma.Controls.Add(cmbChromaEffect);

            btnPickColor = new DarkRoundButton
            {
                Text = "Color",
                Location = new Point(316, 39),
                Size = new Size(86, 28),
                Font = fontSmall,
                UseMnemonic = false
            };
            UpdateColorSwatchButton();
            btnPickColor.Click += (s, e) =>
            {
                using (ColorDialog cd = new ColorDialog())
                {
                    cd.Color = selectedChromaColor;
                    cd.FullOpen = true;
                    if (cd.ShowDialog(this) == DialogResult.OK)
                    {
                        selectedChromaColor = cd.Color;
                        UpdateColorSwatchButton();
                        chromaEdited = true;
                        MarkPending("Chroma color selected \u2014 click Apply to save");
                    }
                }
            };
            cardChroma.Controls.Add(btnPickColor);

            cardChroma.Controls.Add(new Label
            {
                Text = "Brightness:",
                Location = new Point(16, 83),
                Size = new Size(74, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            sldChromaBrightness = new DarkSlider
            {
                Minimum = 0,
                Maximum = 100,
                Step = 5,
                Value = 100,
                BackColor = CardBg,
                Location = new Point(92, 80),
                Size = new Size(262, 24)
            };
            sldChromaBrightness.ValueChanged += (s, e) =>
            {
                if (isPopulating) return;
                lblChromaBrightnessVal.Text = sldChromaBrightness.Value + "%";
                chromaEdited = true;
                MarkPending();
            };
            cardChroma.Controls.Add(sldChromaBrightness);

            lblChromaBrightnessVal = new Label
            {
                Text = "100%",
                Location = new Point(356, 83),
                Size = new Size(46, 20),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = TextPrimary,
                UseMnemonic = false
            };
            cardChroma.Controls.Add(lblChromaBrightnessVal);

            chkLowBatRedRgb = new CheckBox
            {
                Text = "Red RGB Alert When Below Low-Battery Threshold",
                Location = new Point(16, 118),
                AutoSize = true,
                ForeColor = TextPrimary,
                UseMnemonic = false
            };
            chkLowBatRedRgb.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardChroma.Controls.Add(chkLowBatRedRgb);

            // =========================================================================
            // 4B. BOTTOM-RIGHT CARD: POWER SAVING & SYSTEM TRAY (x=446, y=484, w=418, h=158)
            // =========================================================================
            Panel cardPower = CreateCard(rightX, 484, halfW, 158);
            this.Controls.Add(cardPower);

            cardPower.Controls.Add(CreateSectionHeader("POWER SAVING & SYSTEM TRAY", 16, 12));

            cardPower.Controls.Add(new Label
            {
                Text = "Idle Sleep:",
                Location = new Point(16, 44),
                Size = new Size(68, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            cmbIdleMinutes = new DarkComboBox
            {
                Location = new Point(88, 39),
                Size = new Size(106, 28)
            };
            foreach (int m in new int[] { 1, 2, 3, 5, 10, 15 })
                cmbIdleMinutes.Items.Add(m + " min");
            cmbIdleMinutes.SelectedIndexChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPower.Controls.Add(cmbIdleMinutes);

            cardPower.Controls.Add(new Label
            {
                Text = "Low Bat Warn:",
                Location = new Point(210, 44),
                Size = new Size(88, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            cmbLowBatPct = new DarkComboBox
            {
                Location = new Point(302, 39),
                Size = new Size(100, 28)
            };
            foreach (int p in new int[] { 5, 10, 15, 20, 25, 30 })
                cmbLowBatPct.Items.Add(p + "%");
            cmbLowBatPct.SelectedIndexChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPower.Controls.Add(cmbLowBatPct);

            cardPower.Controls.Add(new Label
            {
                Text = "Telemetry Poll:",
                Location = new Point(16, 84),
                Size = new Size(98, 20),
                ForeColor = TextSecondary,
                UseMnemonic = false
            });

            cmbRefreshInterval = new DarkComboBox
            {
                Location = new Point(118, 79),
                Size = new Size(284, 28)
            };
            cmbRefreshInterval.Items.AddRange(new object[] { "Every 10 Seconds", "Every 30 Seconds", "Every 1 Minute", "Every 5 Minutes" });
            cmbRefreshInterval.SelectedIndexChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPower.Controls.Add(cmbRefreshInterval);

            chkAutoStart = new CheckBox
            {
                Text = "Start with Windows",
                Location = new Point(16, 118),
                AutoSize = true,
                ForeColor = TextPrimary,
                UseMnemonic = false
            };
            chkAutoStart.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPower.Controls.Add(chkAutoStart);

            chkStartMinimized = new CheckBox
            {
                Text = "Start Minimized to Tray",
                Location = new Point(204, 118),
                AutoSize = true,
                ForeColor = TextSecondary,
                UseMnemonic = false
            };
            chkStartMinimized.CheckedChanged += (s, e) => { if (!isPopulating) MarkPending(); };
            cardPower.Controls.Add(chkStartMinimized);

            // =========================================================================
            // 5. BOTTOM ACTION BAR (y=656, h=36)
            // =========================================================================
            int barY = 656;

            btnRefreshNow = CreateSecondaryButton("Refresh", leftX, barY, 104, 36);
            btnRefreshNow.BackdropImage = bgCanvasBmp;
            btnRefreshNow.Click += (s, e) =>
            {
                app.ForceRefreshStatusSync(true);
                RefreshFromContext(true);
                SetStatusLabel("Telemetry refreshed from mouse", TextSecondary);
            };
            this.Controls.Add(btnRefreshNow);

            lblApplyStatus = new Label
            {
                Text = "Synced with mouse",
                Location = new Point(leftX + 116, barY + 9),
                Size = new Size(465, 20),
                AutoEllipsis = true,
                BackColor = Color.Transparent,
                ForeColor = TextSecondary,
                Font = fontSmall,
                UseMnemonic = false
            };
            this.Controls.Add(lblApplyStatus);

            btnDefaults = CreateSecondaryButton("Defaults", leftX + fullW - 254, barY, 114, 36);
            btnDefaults.BackdropImage = bgCanvasBmp;
            btnDefaults.Font = fontBoldBtn;
            btnDefaults.Click += (s, e) => LoadDefaultsIntoForm();
            this.Controls.Add(btnDefaults);

            btnApply = new DarkRoundButton
            {
                Text = "Apply Changes",
                Location = new Point(leftX + fullW - 132, barY),
                Size = new Size(132, 36),
                BackdropImage = bgCanvasBmp,
                FillColor = RazerGreen,
                BorderColor = RazerGreen,
                ForeColor = Color.Black,
                Font = fontBoldBtn,
                UseMnemonic = false
            };
            btnApply.Click += (s, e) => ApplyAllSettings();
            this.Controls.Add(btnApply);

            // When closed, allow full disposal of all Win32 HWNDs, GDI resources & DWM VRAM surfaces, and trim working set
            this.FormClosed += (s, e) =>
            {
                app.OnDashboardClosed();
            };
        }

        private void UpdateColorSwatchButton()
        {
            if (btnPickColor == null) return;
            btnPickColor.FillColor = selectedChromaColor;
            double lum = 0.299 * selectedChromaColor.R + 0.587 * selectedChromaColor.G + 0.114 * selectedChromaColor.B;
            btnPickColor.ForeColor = lum > 140 ? Color.Black : Color.White;
            btnPickColor.BorderColor = CardBorder;
        }

        private void UpdateStageButtonHighlights()
        {
            for (int i = 0; i < 5; i++)
            {
                if (btnStages[i] == null) continue;
                bool active = (i == selectedStageIndex);
                btnStages[i].FillColor = active ? RazerGreen : ControlBg;
                btnStages[i].ForeColor = active ? Color.Black : TextSecondary;
                btnStages[i].BorderColor = active ? RazerGreen : CardBorder;
            }
        }

        private void SetStatusLabel(string text, Color color)
        {
            if (lblApplyStatus != null)
            {
                lblApplyStatus.Text = text;
                lblApplyStatus.ForeColor = color;
            }
        }

        private void MarkPending(string customMessage = null)
        {
            hasPendingChanges = true;
            SetStatusLabel(customMessage ?? "Unsaved changes \u2014 click Apply Changes to save", AccentAmber);
        }

        private void UpdatePollButtonHighlights()
        {
            for (int i = 0; i < 4; i++)
            {
                bool active = (pollRateValues[i] == stagedPollingRate);
                btnPollRates[i].FillColor = active ? RazerGreen : ControlBg;
                btnPollRates[i].ForeColor = active ? Color.Black : TextPrimary;
                btnPollRates[i].BorderColor = active ? RazerGreen : CardBorder;
            }
        }

        private void LoadDefaultsIntoForm()
        {
            isPopulating = true;
            try
            {
                stagedPollingRate = 250;
                chkSyncMonitor.Checked = false;
                chkGameBoost.Checked = true;
                chkNotifyBoostOn.Checked = true;
                chkNotifyBoostOff.Checked = true;
                UpdatePollButtonHighlights();

                stagedCustomGames.Clear();
                stagedExcludedApps.Clear();
                customGamesModified = true;
                excludedAppsModified = true;

                int[] defaultStg = new int[] { 400, 800, 1600, 3200, 6400 };
                for (int i = 0; i < 5; i++)
                {
                    numStages[i].Value = defaultStg[i];
                }
                selectedStageIndex = 2;
                UpdateStageButtonHighlights();
                numActiveDpi.Value = 1600;
                sldActiveDpi.Value = 1600;
                activeDpiEdited = true;
                stagesEdited = true;

                cmbThumbMode.SelectedIndex = 2; // Browser: Back / Forward (Default)
                chkThumbReverse.Checked = false;
                cmbTiltMode.SelectedIndex = 0;  // Horizontal: Scroll Left / Right
                chkTiltReverse.Checked = false;

                cmbIdleMinutes.SelectedIndex = 0;
                cmbLowBatPct.SelectedIndex = 2;
                cmbChromaEffect.SelectedIndex = 1;
                selectedChromaColor = RazerGreen;
                UpdateColorSwatchButton();
                sldChromaBrightness.Value = 100;
                lblChromaBrightnessVal.Text = "100%";
                chkLowBatRedRgb.Checked = true;
                chromaEdited = true;

                chkAutoStart.Checked = false;
                chkStartMinimized.Checked = true;
                cmbRefreshInterval.SelectedIndex = 1;
            }
            finally
            {
                isPopulating = false;
            }

            MarkPending("Defaults loaded \u2014 click Apply Changes to write to mouse");
        }

        private void ApplyAllSettings()
        {
            numActiveDpi.CommitText();
            for (int i = 0; i < 5; i++) numStages[i].CommitText();

            btnApply.Enabled = false;
            SetStatusLabel("Applying settings to mouse...", AccentCyan);
            Application.DoEvents();

            try
            {
                RazerDeviceStatus prev = app.CurrentStatus;

                if (customGamesModified)
                {
                    app.SetCustomGamesFromUi(stagedCustomGames);
                    customGamesModified = false;
                }
                if (excludedAppsModified)
                {
                    app.SetExcludedAppsFromUi(stagedExcludedApps);
                    excludedAppsModified = false;
                }

                app.SetGameBoostNotificationsFromUi(chkNotifyBoostOn.Checked, chkNotifyBoostOff.Checked);
                app.SetAutoGameBoostFromUi(chkGameBoost.Checked, false);
                app.SetSyncWithDisplayFromUi(chkSyncMonitor.Checked, false);
                if (!chkSyncMonitor.Checked)
                {
                    app.SetDesktopPollingRateFromUi(stagedPollingRate, false);
                }

                if (stagesEdited)
                {
                    int activeStg = selectedStageIndex + 1;
                    int[] vals = new int[5];
                    for (int i = 0; i < 5; i++)
                    {
                        vals[i] = numStages[i].Value;
                    }
                    RazerHid.SetDpiStages(activeStg, vals);
                    stagesEdited = false;
                }
                if (activeDpiEdited)
                {
                    RazerHid.SetDpi(numActiveDpi.Value);
                    activeDpiEdited = false;
                }

                if (cmbThumbMode.SelectedIndex >= 0)
                {
                    RazerHid.SetButtonPairMode(true, cmbThumbMode.SelectedIndex + 1, chkThumbReverse.Checked);
                }
                if (cmbTiltMode.SelectedIndex >= 0)
                {
                    RazerHid.SetButtonPairMode(false, cmbTiltMode.SelectedIndex + 1, chkTiltReverse.Checked);
                }

                if (cmbIdleMinutes.SelectedIndex >= 0)
                {
                    int[] mins = new int[] { 1, 2, 3, 5, 10, 15 };
                    int desiredIdleSecs = mins[cmbIdleMinutes.SelectedIndex] * 60;
                    if (prev == null || prev.IdleTimeSeconds != desiredIdleSecs)
                        RazerHid.SetIdleTime(desiredIdleSecs);
                }
                if (cmbLowBatPct.SelectedIndex >= 0)
                {
                    int[] pcts = new int[] { 5, 10, 15, 20, 25, 30 };
                    int desiredLowBat = pcts[cmbLowBatPct.SelectedIndex];
                    if (prev == null || prev.LowBatteryThresholdPercent != desiredLowBat)
                        RazerHid.SetLowBatteryThreshold(desiredLowBat);
                }

                app.SetLowBatRedRgbFromUi(chkLowBatRedRgb.Checked);
                if (chromaEdited && cmbChromaEffect.SelectedIndex >= 0)
                {
                    byte brightByte = (byte)Math.Round((sldChromaBrightness.Value / 100.0) * 255.0);
                    app.SetPreferredChromaFromUi(cmbChromaEffect.SelectedIndex, selectedChromaColor, sldChromaBrightness.Value);
                    RazerHid.SetChromaLighting(cmbChromaEffect.SelectedIndex, selectedChromaColor, brightByte);
                    chromaEdited = false;
                }

                app.SetStartMinimizedFromUi(chkStartMinimized.Checked, false);
                app.SetAutoStartFromUi(chkAutoStart.Checked);
                if (cmbRefreshInterval.SelectedIndex >= 0)
                {
                    int[] secs = new int[] { 10, 30, 60, 300 };
                    app.SetRefreshIntervalFromUi(secs[cmbRefreshInterval.SelectedIndex]);
                }

                hasPendingChanges = false;
                app.ForceRefreshStatusSync(true);
                RefreshFromContext(true);
                if (app.CurrentStatus != null && app.CurrentStatus.IsBluetooth)
                    SetStatusLabel("App preferences saved (use 2.4GHz or USB-C to write hardware settings)", AccentAmber);
                else
                    SetStatusLabel("All settings applied and saved", RazerGreen);
            }
            catch (Exception ex)
            {
                SetStatusLabel("Error applying settings: " + ex.Message, Color.FromArgb(255, 85, 85));
            }
            finally
            {
                btnApply.Enabled = true;
            }
        }

        private Panel CreateCard(int x, int y, int w, int h)
        {
            FrostedCardPanel p = new FrostedCardPanel
            {
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = Color.FromArgb(22, 25, 31),
                BackdropImage = bgCanvasBmp,
                BorderPen = penCardBorder,
                CardFillColor = Color.FromArgb(218, 22, 25, 31)
            };
            return p;
        }

        private Label CreateSectionHeader(string title, int x, int y)
        {
            return new Label
            {
                Text = title,
                Location = new Point(x, y),
                AutoSize = true,
                Font = fontSection,
                ForeColor = RazerGreen,
                UseMnemonic = false
            };
        }

        private DarkRoundButton CreateSecondaryButton(string text, int x, int y, int w, int h)
        {
            return new DarkRoundButton
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                FillColor = Color.FromArgb(40, 45, 55),
                BorderColor = CardBorder,
                ForeColor = TextPrimary,
                Font = fontBoldBtn,
                UseMnemonic = false
            };
        }

        public void RefreshFromContext(bool forceReloadSettings = false)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                try { this.BeginInvoke(new Action(() => RefreshFromContext(forceReloadSettings))); } catch { }
                return;
            }

            isPopulating = true;
            try
            {
                RazerDeviceStatus st = app.CurrentStatus;

                if (!app.AutoGameBoostEnabled)
                {
                    lblGameBoostStatus.Text = "Game Boost: Disabled";
                    lblGameBoostStatus.ForeColor = TextSecondary;
                }
                else if (app.IsGameBoostActive)
                {
                    lblGameBoostStatus.Text = "Game Boost: ACTIVE (1000 Hz \u2014 " + app.ActiveGameName + ")";
                    lblGameBoostStatus.ForeColor = AccentMagenta;
                }
                else
                {
                    lblGameBoostStatus.Text = string.Format("Game Boost: Standby ({0} Hz Desktop \u2192 1000 Hz In-Game)", app.DesktopPollingRate);
                    lblGameBoostStatus.ForeColor = RazerGreen;
                }

                lblLastChargedCard.Text = "Last Charged: " + (!string.IsNullOrEmpty(app.LastChargedTime) ? app.LastChargedTime : "Not recorded yet");

                if (st == null)
                {
                    lblDeviceTitle.Text = "Razer Pro Click V2 (Disconnected)";
                    lblConnectionBadge.Text = "Connect via 2.4GHz USB receiver, USB-C cable, or Bluetooth LE";
                    lblBatteryBig.Text = "--%";
                    lblBatterySub.Text = "Device not found";
                    currentBarPct = 0;
                    pnlBatteryBar.Invalidate();
                }
                else
                {
                    lblDeviceTitle.Text = st.DeviceName;
                    lblConnectionBadge.Text = st.IsBluetooth
                        ? "Bluetooth LE (HOGP)  \u2022  Onboard Profile Active"
                        : string.Format("{0}  \u2022  PID_{1:X4}  \u2022  FW {2}", st.ConnectionMode, st.ProductId, st.FirmwareVersion);

                    int shownPct = app.DisplayedBatteryPercent;
                    currentBarPct = shownPct;
                    currentBarCharging = st.IsCharging;
                    pnlBatteryBar.Invalidate();

                    lblBatteryBig.Text = shownPct + "%";
                    lblBatteryBig.ForeColor = st.IsCharging ? AccentCyan : (shownPct <= 15 ? Color.FromArgb(255, 80, 80) : RazerGreen);

                    if (st.IsBluetooth)
                    {
                        lblBatterySub.Text = "Bluetooth Battery Service  \u2022  ~125 Hz BLE";
                    }
                    else
                    {
                        string stateStr = (!st.IsAwake && st.BatteryRaw == 0) ? "Sleeping (Idle)" : (st.IsCharging ? "Charging" : "Discharging");
                        string mvStr = st.BatteryMillivolts > 0 ? string.Format("  \u2022  {0:F2} V ({1} mV)", st.BatteryMillivolts / 1000.0, st.BatteryMillivolts) : "";
                        lblBatterySub.Text = string.Format("{0}{1}  \u2022  Raw {2}/255", stateStr, mvStr, st.BatteryRaw);
                    }
                }

                if (!forceReloadSettings && hasPendingChanges)
                {
                    return;
                }

                hasPendingChanges = false;
                activeDpiEdited = false;
                stagesEdited = false;
                chromaEdited = false;
                customGamesModified = false;
                excludedAppsModified = false;

                stagedCustomGames = app.GetCustomGamesCopy();
                stagedExcludedApps = app.GetExcludedAppsCopy();
                chkAutoStart.Checked = app.IsAutoStartEnabled();
                chkStartMinimized.Checked = app.StartMinimized;
                chkSyncMonitor.Checked = app.SyncWithDisplayRefreshRate;
                chkGameBoost.Checked = app.AutoGameBoostEnabled;
                chkNotifyBoostOn.Checked = app.NotifyGameBoostOn;
                chkNotifyBoostOff.Checked = app.NotifyGameBoostOff;

                if (app.PreferredChromaEffect >= 0 && app.PreferredChromaEffect < cmbChromaEffect.Items.Count)
                    cmbChromaEffect.SelectedIndex = app.PreferredChromaEffect;
                selectedChromaColor = app.PreferredChromaColor;
                UpdateColorSwatchButton();
                sldChromaBrightness.Value = Math.Max(0, Math.Min(100, app.PreferredChromaBrightness));
                lblChromaBrightnessVal.Text = sldChromaBrightness.Value + "%";
                chkLowBatRedRgb.Checked = app.LowBatRedRgbEnabled;

                int[] secs = new int[] { 10, 30, 60, 300 };
                int rIdx = Array.IndexOf(secs, app.RefreshSeconds);
                cmbRefreshInterval.SelectedIndex = rIdx >= 0 ? rIdx : 1;

                stagedPollingRate = st != null && !app.IsGameBoostActive && st.PollingRateHz > 0
                    ? st.PollingRateHz
                    : app.DesktopPollingRate;
                UpdatePollButtonHighlights();

                if (st != null)
                {
                    if (st.DpiX >= 100 && st.DpiX <= 30000)
                    {
                        sldActiveDpi.Value = st.DpiX;
                        numActiveDpi.Value = st.DpiX;
                    }

                    if (st.DpiStageCount > 0)
                    {
                        for (int i = 0; i < 5; i++)
                        {
                            int v = i < st.DpiStageCount ? st.DpiStages[i] : 1600;
                            if (v >= 100 && v <= 30000)
                                numStages[i].Value = v;
                        }
                        if (st.ActiveDpiStage >= 1 && st.ActiveDpiStage <= 5)
                            selectedStageIndex = st.ActiveDpiStage - 1;
                        UpdateStageButtonHighlights();
                    }

                    if (st.ThumbButtonsMode >= 1 && st.ThumbButtonsMode <= RazerHid.ButtonPairLabels.Length)
                        cmbThumbMode.SelectedIndex = st.ThumbButtonsMode - 1;
                    chkThumbReverse.Checked = st.ThumbButtonsReversed;

                    if (st.TiltWheelMode >= 1 && st.TiltWheelMode <= RazerHid.ButtonPairLabels.Length)
                        cmbTiltMode.SelectedIndex = st.TiltWheelMode - 1;
                    chkTiltReverse.Checked = st.TiltWheelReversed;

                    int idleMin = (int)Math.Round(st.IdleTimeSeconds / 60.0);
                    int[] mins = new int[] { 1, 2, 3, 5, 10, 15 };
                    int mIdx = Array.IndexOf(mins, idleMin);
                    if (mIdx >= 0) cmbIdleMinutes.SelectedIndex = mIdx;

                    int[] pcts = new int[] { 5, 10, 15, 20, 25, 30 };
                    int pIdx = Array.IndexOf(pcts, st.LowBatteryThresholdPercent);
                    if (pIdx >= 0) cmbLowBatPct.SelectedIndex = pIdx;
                }
            }
            finally
            {
                isPopulating = false;
            }
        }
    }

    public class TrayApplicationContext : ApplicationContext
    {
        private const string RunRegPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "RazerProClickV2Tray";
        private const string AppConfigRegPath = @"Software\RazerProClickV2Tray";

        private NotifyIcon notifyIcon;
        private ContextMenuStrip contextMenu;
        private ToolStripMenuItem lblHeader;
        private ToolStripMenuItem lblBattery;
        private ToolStripMenuItem lblLastCharged;
        private ToolStripMenuItem lblDetails;
        private ToolStripMenuItem lblGameState;
        private ToolStripMenuItem autoStartTopItem;
        private ToolStripMenuItem autoStartSubItem;
        private ToolStripMenuItem startMinimizedSubItem;
        private ToolStripMenuItem gameBoostToggleItem;
        private ToolStripMenuItem notifyBoostOnItem;
        private ToolStripMenuItem notifyBoostOffItem;
        private ToolStripMenuItem fullscreenFallbackItem;
        private ToolStripMenuItem syncDisplayRateItem;

        private readonly Dictionary<int, ToolStripMenuItem> rateItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> dpiItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> idleItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> lowBatItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> thumbBtnItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> tiltWheelItems = new Dictionary<int, ToolStripMenuItem>();
        private readonly Dictionary<int, ToolStripMenuItem> refreshItems = new Dictionary<int, ToolStripMenuItem>();

        private System.Windows.Forms.Timer refreshTimer;
        private IntPtr winEventHook = IntPtr.Zero;
        private NativeWin32.WinEventDelegate winEventDelegate;
        private IntPtr lastCheckedFgHwnd = IntPtr.Zero;
        private int isPollingInFlight = 0;

        // Cached Tray Icon GDI state (only redraws 16x16 icon when battery %, charge, sleep, or boost state changes)
        private IntPtr lastIconHandle = IntPtr.Zero;
        private Icon currentManagedIcon = null;
        private int lastIconPct = -999;
        private bool lastIconCharging = false;
        private bool lastIconAwake = false;
        private bool lastIconBoost = false;
        private readonly Font trayIconFont = new Font("Tahoma", 8f, FontStyle.Bold, GraphicsUnit.Pixel);

        private RazerDeviceStatus lastStatus = null;
        private int lastValidBattery = -1;
        private SynchronizationContext uiSyncContext;
        private DashboardForm dashboardForm = null;

        private int desktopPollingRate = 250;
        private int refreshSeconds = 30;
        private bool autoGameBoostEnabled = true;
        private bool notifyGameBoostOn = true;
        private bool notifyGameBoostOff = true;
        private bool allowFullscreenFallback = false;
        private bool syncWithDisplayRefreshRate = false;
        private bool startMinimized = true;
        private int preferredChromaEffect = 1;
        private Color preferredChromaColor = Color.FromArgb(68, 214, 44);
        private int preferredChromaBrightness = 100;
        private bool lowBatRedRgbEnabled = true;
        private bool isLowBatteryRgbActive = false;
        private bool cachedAutoStartEnabled = false;
        private string lastChargedTime = "";
        private DateTime lastChargedWriteUtc = DateTime.MinValue;
        private HashSet<string> customGameExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> excludedAppExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private bool isGameBoostActive = false;
        private string activeGameName = null;
        private int currentAppliedPollingRate = 0;

        public RazerDeviceStatus CurrentStatus { get { return lastStatus; } }
        public int DisplayedBatteryPercent { get { return (lastStatus != null && (lastStatus.IsAwake || lastValidBattery < 0)) ? lastStatus.BatteryPercent : Math.Max(0, lastValidBattery); } }
        public int DesktopPollingRate { get { return desktopPollingRate; } }
        public int RefreshSeconds { get { return refreshSeconds; } }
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

        public TrayApplicationContext(bool? forceShowGui)
        {
            WindowsFormsSynchronizationContext.AutoInstall = true;
            uiSyncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(uiSyncContext);

            LoadPreferences();
            cachedAutoStartEnabled = QueryAutoStartRegistry();

            if (syncWithDisplayRefreshRate)
            {
                int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
                desktopPollingRate = RazerHid.GetClosestSupportedRateForDisplay(dispHz);
            }

            int verifiedHz;
            if (RazerHid.SetPollingRate(desktopPollingRate, out verifiedHz))
            {
                currentAppliedPollingRate = verifiedHz;
            }

            BuildTrayMenu();
            ForceRefreshStatusSync(true);

            refreshTimer = new System.Windows.Forms.Timer();
            refreshTimer.Interval = Math.Max(5, refreshSeconds) * 1000;
            refreshTimer.Tick += (s, e) => TriggerAsyncBackgroundPoll();
            refreshTimer.Start();

            const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
            const uint WINEVENT_OUTOFCONTEXT = 0x0000;
            const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
            winEventDelegate = new NativeWin32.WinEventDelegate(OnForegroundWindowChanged);
            winEventHook = NativeWin32.SetWinEventHook(
                EVENT_SYSTEM_FOREGROUND,
                EVENT_SYSTEM_FOREGROUND,
                IntPtr.Zero,
                winEventDelegate,
                0,
                0,
                WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

            bool shouldShowGui = forceShowGui.HasValue ? forceShowGui.Value : !startMinimized;
            if (shouldShowGui)
            {
                ShowDashboard();
            }
            else
            {
                NativeWin32.TrimProcessMemory();
            }
        }

        public void OnDashboardClosed()
        {
            dashboardForm = null;
            NativeWin32.TrimProcessMemory();
        }

        public void ShowDashboardThreadSafe()
        {
            if (uiSyncContext != null)
            {
                uiSyncContext.Post(state => ShowDashboard(), null);
            }
        }

        public void ShowDashboard()
        {
            if (dashboardForm == null || dashboardForm.IsDisposed)
            {
                ForceRefreshStatusSync(true);
                dashboardForm = new DashboardForm(this);
            }
            else
            {
                dashboardForm.RefreshFromContext(true);
            }

            if (!dashboardForm.Visible)
            {
                dashboardForm.Show();
            }
            if (dashboardForm.WindowState == FormWindowState.Minimized)
            {
                dashboardForm.WindowState = FormWindowState.Normal;
            }
            dashboardForm.Activate();
            dashboardForm.BringToFront();
        }

        private void TriggerAsyncBackgroundPoll()
        {
            if (Interlocked.CompareExchange(ref isPollingInFlight, 1, 0) != 0)
                return;

            bool guiOpen = (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible);
            RazerDeviceStatus prev = lastStatus;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RazerDeviceStatus st = RazerHid.GetStatus(guiOpen, prev);
                    if (uiSyncContext != null)
                    {
                        uiSyncContext.Post(__ => ApplyPolledStatusToUi(st), null);
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref isPollingInFlight, 0);
                }
            });
        }

        public void ForceRefreshStatusSync(bool fullTelemetry)
        {
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
            RazerDeviceStatus st = RazerHid.GetStatus(fullTelemetry, lastStatus);
            ApplyPolledStatusToUi(st);
        }

        public HashSet<string> GetCustomGamesCopy()
        {
            return new HashSet<string>(customGameExecutables, StringComparer.OrdinalIgnoreCase);
        }

        public HashSet<string> GetExcludedAppsCopy()
        {
            return new HashSet<string>(excludedAppExecutables, StringComparer.OrdinalIgnoreCase);
        }

        public void SetCustomGamesFromUi(HashSet<string> games)
        {
            customGameExecutables = new HashSet<string>(games, StringComparer.OrdinalIgnoreCase);
            GameDetector.ClearCache();
            lastCheckedFgHwnd = IntPtr.Zero;
            SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
        }

        public void SetExcludedAppsFromUi(HashSet<string> apps)
        {
            excludedAppExecutables = new HashSet<string>(apps, StringComparer.OrdinalIgnoreCase);
            GameDetector.ClearCache();
            lastCheckedFgHwnd = IntPtr.Zero;
            SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
        }

        public void SetGameBoostNotificationsFromUi(bool notifyOn, bool notifyOff)
        {
            notifyGameBoostOn = notifyOn;
            notifyGameBoostOff = notifyOff;
            if (notifyBoostOnItem != null) notifyBoostOnItem.Checked = notifyOn;
            if (notifyBoostOffItem != null) notifyBoostOffItem.Checked = notifyOff;
            SavePreferences();
        }

        public void SetDesktopPollingRateFromUi(int rate, bool refreshUi = true)
        {
            SetManualDesktopPollingRate(rate, refreshUi);
        }

        public void SetSyncWithDisplayFromUi(bool enabled, bool refreshUi = true)
        {
            syncWithDisplayRefreshRate = enabled;
            if (syncDisplayRateItem != null) syncDisplayRateItem.Checked = enabled;
            if (enabled)
            {
                int curDisp = NativeWin32.GetPrimaryDisplayRefreshRate();
                desktopPollingRate = RazerHid.GetClosestSupportedRateForDisplay(curDisp);
                SavePreferences();
                if (!isGameBoostActive)
                {
                    int v;
                    if (RazerHid.SetPollingRate(desktopPollingRate, out v))
                    {
                        currentAppliedPollingRate = v;
                        if (lastStatus != null) lastStatus.PollingRateHz = v;
                        if (refreshUi) TriggerAsyncBackgroundPoll();
                    }
                }
            }
            else
            {
                SavePreferences();
            }
        }

        public void SetAutoGameBoostFromUi(bool enabled, bool refreshUi = true)
        {
            autoGameBoostEnabled = enabled;
            if (gameBoostToggleItem != null) gameBoostToggleItem.Checked = enabled;
            lastCheckedFgHwnd = IntPtr.Zero;
            SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
            if (refreshUi) TriggerAsyncBackgroundPoll();
        }

        public void SetAutoStartFromUi(bool enabled)
        {
            SetAutoStart(enabled);
        }

        public void SetStartMinimizedFromUi(bool enabled, bool updateRegistry = true)
        {
            startMinimized = enabled;
            if (startMinimizedSubItem != null) startMinimizedSubItem.Checked = enabled;
            SavePreferences();
            if (updateRegistry && cachedAutoStartEnabled)
            {
                SetAutoStart(true);
            }
        }

        public void SetPreferredChromaFromUi(int effectIdx, Color col, int brightnessPct)
        {
            preferredChromaEffect = effectIdx;
            preferredChromaColor = col;
            preferredChromaBrightness = Math.Max(0, Math.Min(100, brightnessPct));
            isLowBatteryRgbActive = false;
            SavePreferences();
        }

        public void SetLowBatRedRgbFromUi(bool enabled)
        {
            lowBatRedRgbEnabled = enabled;
            if (!enabled && isLowBatteryRgbActive)
            {
                isLowBatteryRgbActive = false;
                byte b = (byte)Math.Round((preferredChromaBrightness / 100.0) * 255.0);
                RazerHid.SetChromaLighting(preferredChromaEffect, preferredChromaColor, b);
            }
            SavePreferences();
        }

        public void SetRefreshIntervalFromUi(int newSec)
        {
            refreshSeconds = newSec;
            refreshTimer.Interval = newSec * 1000;
            foreach (KeyValuePair<int, ToolStripMenuItem> kv in refreshItems)
            {
                kv.Value.Checked = (kv.Key == newSec);
            }
            SavePreferences();
        }

        public void PromptAddCustomGameFromUi(IWin32Window owner)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Select a Game Executable to Trigger 1000 Hz Polling Rate";
                ofd.Filter = "Executable Files (*.exe)|*.exe";
                if (ofd.ShowDialog(owner) == DialogResult.OK)
                {
                    string procName = Path.GetFileNameWithoutExtension(ofd.FileName);
                    if (!string.IsNullOrEmpty(procName))
                    {
                        excludedAppExecutables.Remove(procName);
                        customGameExecutables.Add(procName);
                        GameDetector.ClearCache();
                        lastCheckedFgHwnd = IntPtr.Zero;
                        SavePreferences();
                        CheckGameAndDisplayActivity(IntPtr.Zero, true);
                    }
                }
            }
        }

        public void PromptExcludeAppFromUi(IWin32Window owner)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Select a Desktop App (.exe) to Never Trigger Game Boost";
                ofd.Filter = "Executable Files (*.exe)|*.exe";
                if (ofd.ShowDialog(owner) == DialogResult.OK)
                {
                    string procName = Path.GetFileNameWithoutExtension(ofd.FileName);
                    if (!string.IsNullOrEmpty(procName))
                    {
                        customGameExecutables.Remove(procName);
                        excludedAppExecutables.Add(procName);
                        GameDetector.ClearCache();
                        lastCheckedFgHwnd = IntPtr.Zero;
                        SavePreferences();
                        CheckGameAndDisplayActivity(IntPtr.Zero, true);
                    }
                }
            }
        }

        public void ClearCustomGamesFromUi()
        {
            customGameExecutables.Clear();
            excludedAppExecutables.Clear();
            GameDetector.ClearCache();
            lastCheckedFgHwnd = IntPtr.Zero;
            SavePreferences();
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
        }

        private void OnForegroundWindowChanged(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            // Ignore non-window child object events and duplicate focus notifications for the same HWND
            if (idObject != 0 || hwnd == IntPtr.Zero || hwnd == lastCheckedFgHwnd)
                return;

            lastCheckedFgHwnd = hwnd;
            CheckGameAndDisplayActivity(hwnd, false);
        }

        private void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            CheckGameAndDisplayActivity(IntPtr.Zero, true);
        }

        private void LoadPreferences()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(AppConfigRegPath, false))
                {
                    if (key != null)
                    {
                        object pr = key.GetValue("PreferredPollingRate");
                        if (pr is int && ((int)pr == 125 || (int)pr == 250 || (int)pr == 500 || (int)pr == 1000))
                            desktopPollingRate = (int)pr;

                        object rs = key.GetValue("RefreshSeconds");
                        if (rs is int && (int)rs >= 5)
                            refreshSeconds = (int)rs;

                        object gb = key.GetValue("AutoGameBoost");
                        if (gb is int)
                            autoGameBoostEnabled = ((int)gb != 0);

                        object ngon = key.GetValue("NotifyGameBoostOn");
                        if (ngon is int)
                            notifyGameBoostOn = ((int)ngon != 0);

                        object ngoff = key.GetValue("NotifyGameBoostOff");
                        if (ngoff is int)
                            notifyGameBoostOff = ((int)ngoff != 0);

                        object fsfb = key.GetValue("Fullscreen3dFallback");
                        if (fsfb is int)
                            allowFullscreenFallback = ((int)fsfb != 0);

                        object sd = key.GetValue("SyncDisplayRefresh");
                        if (sd is int)
                            syncWithDisplayRefreshRate = ((int)sd != 0);

                        object sm = key.GetValue("StartMinimized");
                        if (sm is int)
                            startMinimized = ((int)sm != 0);

                        object ce = key.GetValue("ChromaEffect");
                        if (ce is int)
                            preferredChromaEffect = (int)ce;

                        object cc = key.GetValue("ChromaColor");
                        if (cc is int)
                            preferredChromaColor = Color.FromArgb((int)cc);

                        object cb = key.GetValue("ChromaBrightness");
                        if (cb is int)
                            preferredChromaBrightness = Math.Max(0, Math.Min(100, (int)cb));

                        object lbr = key.GetValue("LowBatRedRgb");
                        if (lbr is int)
                            lowBatRedRgbEnabled = ((int)lbr != 0);

                        string lct = key.GetValue("LastChargedTime") as string;
                        if (!string.IsNullOrEmpty(lct))
                            lastChargedTime = lct;

                        string customList = key.GetValue("CustomGames") as string;
                        if (!string.IsNullOrEmpty(customList))
                        {
                            foreach (string part in customList.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                customGameExecutables.Add(part.Trim());
                            }
                        }

                        string excludedList = key.GetValue("ExcludedApps") as string;
                        if (!string.IsNullOrEmpty(excludedList))
                        {
                            foreach (string part in excludedList.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                            {
                                excludedAppExecutables.Add(part.Trim());
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void SavePreferences()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(AppConfigRegPath))
                {
                    if (key != null)
                    {
                        key.SetValue("PreferredPollingRate", desktopPollingRate, RegistryValueKind.DWord);
                        key.SetValue("RefreshSeconds", refreshSeconds, RegistryValueKind.DWord);
                        key.SetValue("AutoGameBoost", autoGameBoostEnabled ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("NotifyGameBoostOn", notifyGameBoostOn ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("NotifyGameBoostOff", notifyGameBoostOff ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("Fullscreen3dFallback", allowFullscreenFallback ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("SyncDisplayRefresh", syncWithDisplayRefreshRate ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("StartMinimized", startMinimized ? 1 : 0, RegistryValueKind.DWord);
                        key.SetValue("ChromaEffect", preferredChromaEffect, RegistryValueKind.DWord);
                        key.SetValue("ChromaColor", preferredChromaColor.ToArgb(), RegistryValueKind.DWord);
                        key.SetValue("ChromaBrightness", preferredChromaBrightness, RegistryValueKind.DWord);
                        key.SetValue("LowBatRedRgb", lowBatRedRgbEnabled ? 1 : 0, RegistryValueKind.DWord);
                        if (!string.IsNullOrEmpty(lastChargedTime))
                            key.SetValue("LastChargedTime", lastChargedTime, RegistryValueKind.String);

                        string[] arr = new string[customGameExecutables.Count];
                        customGameExecutables.CopyTo(arr);
                        key.SetValue("CustomGames", string.Join(";", arr), RegistryValueKind.String);

                        string[] exArr = new string[excludedAppExecutables.Count];
                        excludedAppExecutables.CopyTo(exArr);
                        key.SetValue("ExcludedApps", string.Join(";", exArr), RegistryValueKind.String);
                    }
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
                    currentAppliedPollingRate = v;
                    if (lastStatus != null) lastStatus.PollingRateHz = v;
                    if (uiSyncContext != null)
                    {
                        uiSyncContext.Post(__ => ApplyPolledStatusToUi(lastStatus), null);
                    }
                }
            });
        }

        private void ShowGameBoostNotification(bool activated, string gameName)
        {
            if (activated && !notifyGameBoostOn) return;
            if (!activated && !notifyGameBoostOff) return;
            if (uiSyncContext != null)
            {
                uiSyncContext.Post(_ =>
                {
                    if (activated)
                    {
                        GameBoostToastForm.ShowToast("Game Boost ON \u2022 1000 Hz", "Active game: " + gameName, true);
                    }
                    else
                    {
                        GameBoostToastForm.ShowToast("Game Boost OFF \u2022 " + desktopPollingRate + " Hz", "Restored desktop polling rate", false);
                    }
                }, null);
            }
        }

        private void CheckGameAndDisplayActivity(IntPtr fgHwndHint, bool checkDisplay)
        {
            try
            {
                if (checkDisplay && syncWithDisplayRefreshRate && !isGameBoostActive)
                {
                    int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
                    int syncedTarget = RazerHid.GetClosestSupportedRateForDisplay(dispHz);
                    if (syncedTarget != desktopPollingRate)
                    {
                        desktopPollingRate = syncedTarget;
                        ApplyPollingRateAsync(desktopPollingRate);
                    }
                }

                if (!autoGameBoostEnabled)
                {
                    if (isGameBoostActive)
                    {
                        isGameBoostActive = false;
                        activeGameName = null;
                        ApplyPollingRateAsync(desktopPollingRate);
                        ShowGameBoostNotification(false, null);
                    }
                    return;
                }

                string detectedGame;
                bool gameRunning = GameDetector.IsForegroundGameActive(customGameExecutables, excludedAppExecutables, allowFullscreenFallback, out detectedGame);

                if (gameRunning && !isGameBoostActive)
                {
                    isGameBoostActive = true;
                    activeGameName = detectedGame;
                    ApplyPollingRateAsync(1000);
                    ShowGameBoostNotification(true, detectedGame);
                }
                else if (gameRunning && isGameBoostActive)
                {
                    activeGameName = detectedGame;
                    if (lblGameState != null)
                        lblGameState.Text = "Game Boost: ACTIVE (1000 Hz - " + activeGameName + ")";
                }
                else if (!gameRunning && isGameBoostActive)
                {
                    isGameBoostActive = false;
                    activeGameName = null;
                    ApplyPollingRateAsync(desktopPollingRate);
                    ShowGameBoostNotification(false, null);
                }
            }
            catch { }
        }

        private bool QueryAutoStartRegistry()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    string val = key.GetValue(RunValueName) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public bool IsAutoStartEnabled()
        {
            return cachedAutoStartEnabled;
        }

        private void SetAutoStart(bool enable)
        {
            string desiredValue = "\"" + Application.ExecutablePath + "\"" + (startMinimized ? " --tray" : "");
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
                {
                    if (key == null) return;
                    if (enable)
                    {
                        string existing = key.GetValue(RunValueName) as string;
                        if (!string.Equals(existing, desiredValue, StringComparison.Ordinal))
                        {
                            key.SetValue(RunValueName, desiredValue, RegistryValueKind.String);
                        }
                    }
                    else
                    {
                        key.DeleteValue(RunValueName, false);
                    }
                }
                cachedAutoStartEnabled = QueryAutoStartRegistry();
                if (autoStartTopItem != null) autoStartTopItem.Checked = cachedAutoStartEnabled;
                if (autoStartSubItem != null) autoStartSubItem.Checked = cachedAutoStartEnabled;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update Auto-Start setting:\n" + ex.Message, "Razer Pro Click V2 Tool", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ToggleAutoStart(object sender, EventArgs e)
        {
            SetAutoStart(!cachedAutoStartEnabled);
        }

        private void SetManualDesktopPollingRate(int rate, bool refreshUi = true)
        {
            syncWithDisplayRefreshRate = false;
            if (syncDisplayRateItem != null) syncDisplayRateItem.Checked = false;

            desktopPollingRate = rate;
            SavePreferences();

            if (!isGameBoostActive)
            {
                int verified;
                if (RazerHid.SetPollingRate(rate, out verified))
                {
                    currentAppliedPollingRate = verified;
                    if (lastStatus != null) lastStatus.PollingRateHz = verified;
                }
            }

            if (refreshUi)
            {
                ApplyPolledStatusToUi(lastStatus);
            }
        }

        private void BuildTrayMenu()
        {
            notifyIcon = new NotifyIcon();
            notifyIcon.Visible = true;

            contextMenu = new ContextMenuStrip();
            contextMenu.ShowImageMargin = true;

            ToolStripMenuItem openGuiItem = new ToolStripMenuItem("Open Control Center...");
            openGuiItem.Font = new Font(contextMenu.Font, FontStyle.Bold);
            openGuiItem.Click += (s, e) => ShowDashboard();
            contextMenu.Items.Add(openGuiItem);

            contextMenu.Items.Add(new ToolStripSeparator());

            lblHeader = new ToolStripMenuItem("Razer Pro Click V2");
            lblHeader.Enabled = false;
            contextMenu.Items.Add(lblHeader);

            lblBattery = new ToolStripMenuItem("Battery: Reading...");
            lblBattery.Enabled = false;
            contextMenu.Items.Add(lblBattery);

            lblLastCharged = new ToolStripMenuItem("Last Charged: --");
            lblLastCharged.Enabled = false;
            contextMenu.Items.Add(lblLastCharged);

            lblDetails = new ToolStripMenuItem("Polling: -- Hz | DPI: ----");
            lblDetails.Enabled = false;
            contextMenu.Items.Add(lblDetails);

            lblGameState = new ToolStripMenuItem("Game Boost: Standby");
            lblGameState.Enabled = false;
            contextMenu.Items.Add(lblGameState);

            contextMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem pollMenu = new ToolStripMenuItem("Polling Rate");
            int dispHz = NativeWin32.GetPrimaryDisplayRefreshRate();
            int nearestStdHz = RazerHid.GetClosestSupportedRateForDisplay(dispHz);

            syncDisplayRateItem = new ToolStripMenuItem(string.Format("Match Display Refresh ({0} Hz Monitor -> {1} Hz)", dispHz, nearestStdHz));
            syncDisplayRateItem.Checked = syncWithDisplayRefreshRate;
            syncDisplayRateItem.Click += (s, e) => SetSyncWithDisplayFromUi(!syncWithDisplayRefreshRate);
            pollMenu.DropDownItems.Add(syncDisplayRateItem);
            pollMenu.DropDownItems.Add(new ToolStripSeparator());

            foreach (int rate in new int[] { 125, 250, 500, 1000 })
            {
                int ms = 1000 / rate;
                string label = rate == 250
                    ? string.Format("250 Hz ({0}ms - Recommended / 240Hz Sync)", ms)
                    : string.Format("{0} Hz ({1}ms)", rate, ms);
                ToolStripMenuItem item = new ToolStripMenuItem(label);
                item.Tag = rate;
                item.Click += (s, e) => SetManualDesktopPollingRate((int)((ToolStripMenuItem)s).Tag);
                pollMenu.DropDownItems.Add(item);
                rateItems[rate] = item;
            }
            contextMenu.Items.Add(pollMenu);

            ToolStripMenuItem gameMenu = new ToolStripMenuItem("Gaming Activity Boost (Auto 1000 Hz)");
            gameBoostToggleItem = new ToolStripMenuItem("Auto-Maximize to 1000 Hz When Any Game Launches");
            gameBoostToggleItem.Checked = autoGameBoostEnabled;
            gameBoostToggleItem.Click += (s, e) => SetAutoGameBoostFromUi(!autoGameBoostEnabled);
            gameMenu.DropDownItems.Add(gameBoostToggleItem);

            notifyBoostOnItem = new ToolStripMenuItem("Notify When Game Boost Activates");
            notifyBoostOnItem.Checked = notifyGameBoostOn;
            notifyBoostOnItem.Click += (s, e) => SetGameBoostNotificationsFromUi(!notifyGameBoostOn, notifyGameBoostOff);
            gameMenu.DropDownItems.Add(notifyBoostOnItem);

            notifyBoostOffItem = new ToolStripMenuItem("Notify When Game Boost Disables");
            notifyBoostOffItem.Checked = notifyGameBoostOff;
            notifyBoostOffItem.Click += (s, e) => SetGameBoostNotificationsFromUi(notifyGameBoostOn, !notifyGameBoostOff);
            gameMenu.DropDownItems.Add(notifyBoostOffItem);

            fullscreenFallbackItem = new ToolStripMenuItem("Also Detect Unlisted Fullscreen 3D Apps");
            fullscreenFallbackItem.Checked = allowFullscreenFallback;
            fullscreenFallbackItem.Click += (s, e) =>
            {
                allowFullscreenFallback = !allowFullscreenFallback;
                fullscreenFallbackItem.Checked = allowFullscreenFallback;
                lastCheckedFgHwnd = IntPtr.Zero;
                SavePreferences();
                CheckGameAndDisplayActivity(IntPtr.Zero, true);
            };
            gameMenu.DropDownItems.Add(fullscreenFallbackItem);

            gameMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem addGameItem = new ToolStripMenuItem("Add Custom Game Executable (.exe)...");
            addGameItem.Click += (s, e) => PromptAddCustomGameFromUi(null);
            gameMenu.DropDownItems.Add(addGameItem);

            ToolStripMenuItem excludeAppItem = new ToolStripMenuItem("Exclude Desktop App (.exe)...");
            excludeAppItem.Click += (s, e) => PromptExcludeAppFromUi(null);
            gameMenu.DropDownItems.Add(excludeAppItem);

            ToolStripMenuItem clearCustomGamesItem = new ToolStripMenuItem("Reset Custom & Excluded App Lists");
            clearCustomGamesItem.Click += (s, e) => ClearCustomGamesFromUi();
            gameMenu.DropDownItems.Add(clearCustomGamesItem);
            contextMenu.Items.Add(gameMenu);

            ToolStripMenuItem dpiMenu = new ToolStripMenuItem("DPI Sensitivity");
            foreach (int dpi in new int[] { 400, 800, 1200, 1600, 2400, 2600, 3200, 6400 })
            {
                ToolStripMenuItem item = new ToolStripMenuItem(dpi + " DPI");
                item.Tag = dpi;
                item.Click += (s, e) =>
                {
                    int d = (int)((ToolStripMenuItem)s).Tag;
                    if (RazerHid.SetDpi(d))
                        TriggerAsyncBackgroundPoll();
                };
                dpiMenu.DropDownItems.Add(item);
                dpiItems[dpi] = item;
            }
            contextMenu.Items.Add(dpiMenu);

            ToolStripMenuItem idleMenu = new ToolStripMenuItem("Sleep Timeout (Idle)");
            foreach (int mins in new int[] { 1, 2, 3, 5, 10, 15 })
            {
                int secs = mins * 60;
                string label = mins == 1 ? "1 Minute" : mins + " Minutes";
                ToolStripMenuItem item = new ToolStripMenuItem(label);
                item.Tag = secs;
                item.Click += (s, e) =>
                {
                    int targetSecs = (int)((ToolStripMenuItem)s).Tag;
                    if (RazerHid.SetIdleTime(targetSecs))
                    {
                        if (lastStatus != null) lastStatus.IdleTimeSeconds = targetSecs;
                        ApplyPolledStatusToUi(lastStatus);
                    }
                };
                idleMenu.DropDownItems.Add(item);
                idleItems[secs] = item;
            }
            contextMenu.Items.Add(idleMenu);

            ToolStripMenuItem lowBatMenu = new ToolStripMenuItem("Low Battery Threshold");
            foreach (int pct in new int[] { 5, 10, 15, 20, 25, 30 })
            {
                ToolStripMenuItem item = new ToolStripMenuItem(pct + "%");
                item.Tag = pct;
                item.Click += (s, e) =>
                {
                    int p = (int)((ToolStripMenuItem)s).Tag;
                    if (RazerHid.SetLowBatteryThreshold(p))
                    {
                        if (lastStatus != null) lastStatus.LowBatteryThresholdPercent = p;
                        ApplyPolledStatusToUi(lastStatus);
                    }
                };
                lowBatMenu.DropDownItems.Add(item);
                lowBatItems[pct] = item;
            }
            contextMenu.Items.Add(lowBatMenu);

            ToolStripMenuItem thumbBtnMenu = new ToolStripMenuItem("Thumb Side Buttons (Buttons 4 & 5)");
            for (int i = 0; i < RazerHid.ButtonPairLabels.Length; i++)
            {
                int modeId = i + 1;
                ToolStripMenuItem item = new ToolStripMenuItem(RazerHid.ButtonPairLabels[i]);
                item.Tag = modeId;
                item.Click += (s, e) =>
                {
                    int m = (int)((ToolStripMenuItem)s).Tag;
                    bool rev = lastStatus != null && lastStatus.ThumbButtonsReversed;
                    if (RazerHid.SetButtonPairMode(true, m, rev))
                    {
                        if (lastStatus != null) lastStatus.ThumbButtonsMode = m;
                        ApplyPolledStatusToUi(lastStatus);
                    }
                };
                thumbBtnMenu.DropDownItems.Add(item);
                thumbBtnItems[modeId] = item;
            }
            contextMenu.Items.Add(thumbBtnMenu);

            ToolStripMenuItem tiltBtnMenu = new ToolStripMenuItem("Wheel Tilt Buttons (Left & Right Tilt)");
            for (int i = 0; i < RazerHid.ButtonPairLabels.Length; i++)
            {
                int modeId = i + 1;
                ToolStripMenuItem item = new ToolStripMenuItem(RazerHid.ButtonPairLabels[i]);
                item.Tag = modeId;
                item.Click += (s, e) =>
                {
                    int m = (int)((ToolStripMenuItem)s).Tag;
                    bool rev = lastStatus != null && lastStatus.TiltWheelReversed;
                    if (RazerHid.SetButtonPairMode(false, m, rev))
                    {
                        if (lastStatus != null) lastStatus.TiltWheelMode = m;
                        ApplyPolledStatusToUi(lastStatus);
                    }
                };
                tiltBtnMenu.DropDownItems.Add(item);
                tiltWheelItems[modeId] = item;
            }
            contextMenu.Items.Add(tiltBtnMenu);

            contextMenu.Items.Add(new ToolStripSeparator());

            autoStartTopItem = new ToolStripMenuItem("Auto-Start with Windows");
            autoStartTopItem.Checked = cachedAutoStartEnabled;
            autoStartTopItem.Click += ToggleAutoStart;
            contextMenu.Items.Add(autoStartTopItem);

            ToolStripMenuItem settingsMenu = new ToolStripMenuItem("Tray Settings");
            ToolStripMenuItem refreshMenu = new ToolStripMenuItem("Battery Refresh Interval");
            foreach (int sec in new int[] { 10, 30, 60, 300 })
            {
                string label = sec < 60 ? sec + " Seconds" : (sec == 60 ? "1 Minute" : (sec / 60) + " Minutes");
                ToolStripMenuItem item = new ToolStripMenuItem(label);
                item.Tag = sec;
                item.Checked = (sec == refreshSeconds);
                item.Click += (s, e) => SetRefreshIntervalFromUi((int)((ToolStripMenuItem)s).Tag);
                refreshMenu.DropDownItems.Add(item);
                refreshItems[sec] = item;
            }
            settingsMenu.DropDownItems.Add(refreshMenu);

            autoStartSubItem = new ToolStripMenuItem("Auto-Start with Windows");
            autoStartSubItem.Checked = cachedAutoStartEnabled;
            autoStartSubItem.Click += ToggleAutoStart;
            settingsMenu.DropDownItems.Add(autoStartSubItem);

            startMinimizedSubItem = new ToolStripMenuItem("Start Minimized (Tray Only)");
            startMinimizedSubItem.Checked = startMinimized;
            startMinimizedSubItem.Click += (s, e) => SetStartMinimizedFromUi(!startMinimized, true);
            settingsMenu.DropDownItems.Add(startMinimizedSubItem);

            contextMenu.Items.Add(settingsMenu);

            ToolStripMenuItem refreshNowItem = new ToolStripMenuItem("Refresh Status Now");
            refreshNowItem.Click += (s, e) => ForceRefreshStatusSync(true);
            contextMenu.Items.Add(refreshNowItem);

            contextMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => ExitApplication();
            contextMenu.Items.Add(exitItem);

            notifyIcon.ContextMenuStrip = contextMenu;

            notifyIcon.MouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ShowDashboard();
                }
            };
        }

        private IntPtr CreateBatteryIcon(int percent, bool charging, bool awake)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;

                    Color color;
                    if (!awake && percent <= 0)
                        color = Color.FromArgb(160, 160, 160);
                    else if (charging)
                        color = Color.FromArgb(0, 220, 255);
                    else if (percent <= 15)
                        color = Color.FromArgb(255, 75, 75);
                    else if (percent <= 35)
                        color = Color.FromArgb(255, 200, 40);
                    else
                        color = Color.FromArgb(40, 230, 90);

                    Color topBarColor = isGameBoostActive ? Color.FromArgb(255, 110, 255) : color;

                    using (SolidBrush brush = new SolidBrush(color))
                    using (SolidBrush barBrush = new SolidBrush(topBarColor))
                    using (SolidBrush bgBrush = new SolidBrush(Color.FromArgb(60, 60, 60)))
                    using (StringFormat sf = new StringFormat())
                    {
                        g.FillRectangle(bgBrush, 0, 0, 16, 2);
                        int displayPct = percent > 0 ? percent : 0;
                        int barWidth = Math.Max(2, Math.Min(16, (int)Math.Round((displayPct / 100.0) * 16)));
                        if (displayPct > 0)
                            g.FillRectangle(barBrush, 0, 0, barWidth, 2);

                        string txt = (!awake && percent <= 0) ? "Zz" : (percent >= 100 ? "FL" : percent.ToString());
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        RectangleF rect = new RectangleF(0, 3, 16, 13);
                        g.DrawString(txt, trayIconFont, brush, rect, sf);
                    }
                }
                return bmp.GetHicon();
            }
        }

        private void UpdateIconIfChanged(int percent, bool charging, bool awake)
        {
            if (lastIconHandle != IntPtr.Zero &&
                percent == lastIconPct &&
                charging == lastIconCharging &&
                awake == lastIconAwake &&
                isGameBoostActive == lastIconBoost)
            {
                return; // Zero GDI allocations when icon visual state hasn't changed
            }

            lastIconPct = percent;
            lastIconCharging = charging;
            lastIconAwake = awake;
            lastIconBoost = isGameBoostActive;

            IntPtr newH = CreateBatteryIcon(percent, charging, awake);
            Icon newManaged = (Icon)Icon.FromHandle(newH).Clone();
            NativeWin32.DestroyIcon(newH);

            Icon oldManaged = currentManagedIcon;
            currentManagedIcon = newManaged;
            notifyIcon.Icon = currentManagedIcon;
            if (oldManaged != null)
            {
                oldManaged.Dispose();
            }
            lastIconHandle = currentManagedIcon.Handle;
        }

        private void ApplyPolledStatusToUi(RazerDeviceStatus st)
        {
            try
            {
                ushort prevPid = lastStatus != null ? lastStatus.ProductId : (ushort)0;
                lastStatus = st;

                // If connection type changed (e.g. Bluetooth LE / 2.4GHz Wireless <-> Wired USB-C), re-apply active polling rate
                if (st != null && !st.IsBluetooth && prevPid != 0 && st.ProductId != prevPid)
                {
                    int targetRate = isGameBoostActive ? 1000 : desktopPollingRate;
                    ApplyPollingRateAsync(targetRate);
                }

                if (autoStartTopItem != null) autoStartTopItem.Checked = cachedAutoStartEnabled;
                if (autoStartSubItem != null) autoStartSubItem.Checked = cachedAutoStartEnabled;
                if (startMinimizedSubItem != null) startMinimizedSubItem.Checked = startMinimized;
                if (gameBoostToggleItem != null) gameBoostToggleItem.Checked = autoGameBoostEnabled;

                if (lblGameState != null)
                {
                    if (!autoGameBoostEnabled)
                        lblGameState.Text = "Game Boost: Disabled";
                    else if (isGameBoostActive)
                        lblGameState.Text = "Game Boost: ACTIVE (1000 Hz - " + activeGameName + ")";
                    else
                        lblGameState.Text = "Game Boost: Standby (Desktop " + desktopPollingRate + " Hz -> Game 1000 Hz)";
                }

                if (st == null)
                {
                    notifyIcon.Text = "Razer Pro Click V2: Disconnected";
                    lblHeader.Text = "Razer Pro Click V2 (Disconnected)";
                    lblBattery.Text = "Battery: --";
                    lblDetails.Text = "Plug in receiver or USB-C cable";
                    UpdateIconIfChanged(0, false, false);
                    if (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible)
                        dashboardForm.RefreshFromContext(false);
                    return;
                }

                if (st.IsAwake && st.BatteryRaw > 0)
                {
                    if (!st.IsCharging && lastValidBattery > 0 && st.BatteryPercent > lastValidBattery)
                    {
                        if ((st.BatteryPercent - lastValidBattery) <= 1)
                            st.BatteryPercent = lastValidBattery;
                        else
                            lastValidBattery = st.BatteryPercent;
                    }
                    else
                    {
                        lastValidBattery = st.BatteryPercent;
                    }
                }
                int shownPct = (st.IsAwake || lastValidBattery < 0) ? st.BatteryPercent : lastValidBattery;

                // Save Last Charged Date & Time when charging is detected (throttled to 1 registry write per minute)
                if (st.IsAwake && st.IsCharging)
                {
                    DateTime nowUtc = DateTime.UtcNow;
                    if ((nowUtc - lastChargedWriteUtc).TotalSeconds >= 60)
                    {
                        lastChargedTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                        lastChargedWriteUtc = nowUtc;
                        SavePreferences();
                    }
                }

                // Automatic Red RGB when battery is at or below the set Low Battery Threshold
                if (lowBatRedRgbEnabled && !st.IsBluetooth && st.IsAwake && st.BatteryRaw > 0 && st.LowBatteryThresholdPercent > 0)
                {
                    if (!st.IsCharging && shownPct <= st.LowBatteryThresholdPercent)
                    {
                        if (!isLowBatteryRgbActive)
                        {
                            isLowBatteryRgbActive = true;
                            ThreadPool.QueueUserWorkItem(_ => RazerHid.SetChromaLighting(3, Color.Red, 255));
                        }
                    }
                    else if (isLowBatteryRgbActive)
                    {
                        isLowBatteryRgbActive = false;
                        int eff = preferredChromaEffect;
                        Color col = preferredChromaColor;
                        byte b = (byte)Math.Round((preferredChromaBrightness / 100.0) * 255.0);
                        ThreadPool.QueueUserWorkItem(_ => RazerHid.SetChromaLighting(eff, col, b));
                    }
                }

                string chg = st.IsCharging ? "Charging" : "Discharging";
                string batStr = (!st.IsAwake && st.BatteryRaw == 0)
                    ? (lastValidBattery > 0 ? (lastValidBattery + "% (Sleeping)") : "Sleeping")
                    : string.Format("{0}% ({1}, raw {2}/255)", st.BatteryPercent, chg, st.BatteryRaw);

                int idleMins = (int)Math.Round(st.IdleTimeSeconds / 60.0);
                lblHeader.Text = st.DeviceName + " [" + st.ConnectionMode + "]";
                lblBattery.Text = "Battery: " + batStr + "  (FW " + st.FirmwareVersion + ")";
                lblLastCharged.Text = "Last Charged: " + (!string.IsNullOrEmpty(lastChargedTime) ? lastChargedTime : "--");
                lblDetails.Text = string.Format("Poll: {0} Hz | {1} DPI | Sleep: {2}m", st.PollingRateHz, st.DpiX, idleMins);

                string tipBat = (!st.IsAwake && st.BatteryRaw == 0)
                    ? (lastValidBattery > 0 ? (lastValidBattery + "% (Sleep)") : "Sleeping")
                    : (st.BatteryPercent + "% (" + chg + ")");
                string boostTag = isGameBoostActive ? " [GAME]" : "";
                string tip = string.Format("Pro Click V2: {0}\n{1}Hz{2} | {3} DPI", tipBat, st.PollingRateHz, boostTag, st.DpiX);
                if (tip.Length > 63) tip = tip.Substring(0, 63);
                if (notifyIcon.Text != tip)
                    notifyIcon.Text = tip;

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in rateItems)
                    kv.Value.Checked = (kv.Key == st.PollingRateHz);

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in dpiItems)
                    kv.Value.Checked = (kv.Key == st.DpiX);

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in idleItems)
                    kv.Value.Checked = (kv.Key == st.IdleTimeSeconds);

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in lowBatItems)
                    kv.Value.Checked = (kv.Key == st.LowBatteryThresholdPercent);

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in thumbBtnItems)
                    kv.Value.Checked = (kv.Key == st.ThumbButtonsMode);

                foreach (KeyValuePair<int, ToolStripMenuItem> kv in tiltWheelItems)
                    kv.Value.Checked = (kv.Key == st.TiltWheelMode);

                UpdateIconIfChanged(shownPct, st.IsCharging, st.IsAwake);

                if (dashboardForm != null && !dashboardForm.IsDisposed && dashboardForm.Visible)
                {
                    dashboardForm.RefreshFromContext(false);
                }
            }
            catch
            {
                notifyIcon.Text = "Razer Pro Click V2: HID Error";
            }
        }

        private void ExitApplication()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            if (winEventHook != IntPtr.Zero)
            {
                NativeWin32.UnhookWinEvent(winEventHook);
                winEventHook = IntPtr.Zero;
            }
            if (refreshTimer != null)
            {
                refreshTimer.Stop();
                refreshTimer.Dispose();
            }
            if (dashboardForm != null && !dashboardForm.IsDisposed)
            {
                dashboardForm.Dispose();
            }
            if (notifyIcon != null)
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
            }
            if (currentManagedIcon != null)
            {
                currentManagedIcon.Dispose();
                currentManagedIcon = null;
            }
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
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "-tray", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a, "/tray", StringComparison.OrdinalIgnoreCase))
                    {
                        forceShowGui = false;
                    }
                    else if (string.Equals(a, "--gui", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(a, "-gui", StringComparison.OrdinalIgnoreCase))
                    {
                        forceShowGui = true;
                    }
                }
            }

            bool createdNew;
            using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Global\RazerProClickV2ShowGuiEvent"))
            using (Mutex mutex = new Mutex(true, @"Global\RazerProClickV2TrayToolMutex", out createdNew))
            {
                if (!createdNew)
                {
                    showEvent.Set();
                    return;
                }

                try { NativeWin32.SetProcessDPIAware(); } catch { }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                TrayApplicationContext ctx = new TrayApplicationContext(forceShowGui);

                ThreadPool.RegisterWaitForSingleObject(showEvent, (state, timedOut) =>
                {
                    if (!timedOut)
                    {
                        ctx.ShowDashboardThreadSafe();
                    }
                }, null, -1, false);

                Application.Run(ctx);
            }
        }
    }
}
