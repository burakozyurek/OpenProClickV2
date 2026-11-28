<#
.SYNOPSIS
    Headless System Tray Battery Tracker & Hardware Controller for Razer Pro Click V2.
    Operates 100% independently of Razer Synapse or any official Razer software.

.DESCRIPTION
    Communicates directly with the Razer Pro Click V2 over Windows native HID Feature
    Reports (hid.dll / setupapi.dll). Detaches from any console window immediately and
    lives purely in the Windows System Tray with all device & app settings accessible
    from the right-click context menu.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [ValidateSet(125, 250, 500, 1000)]
    [int]$InitialPollingRate = 250,

    [Parameter(Mandatory = $false)]
    [int]$InitialRefreshSeconds = 30
)

$ErrorActionPreference = "Stop"

$CSharpSource = @"
using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RazerProClickTray
{
    public static class NativeWin32
    {
        [DllImport("kernel32.dll")]
        public static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern bool DestroyIcon(IntPtr handle);

        public static void HideConsole()
        {
            IntPtr hWnd = GetConsoleWindow();
            if (hWnd != IntPtr.Zero)
            {
                ShowWindow(hWnd, 0); // SW_HIDE
            }
        }
    }

    public class RazerDeviceStatus
    {
        public string DeviceName { get; set; }
        public string ConnectionMode { get; set; }
        public ushort ProductId { get; set; }
        public string DevicePath { get; set; }
        public int BatteryRaw { get; set; }
        public int BatteryPercent { get; set; }
        public bool IsCharging { get; set; }
        public int PollingRateHz { get; set; }
        public byte PollingRateCode { get; set; }
        public int DpiX { get; set; }
        public int DpiY { get; set; }
        public int IdleTimeSeconds { get; set; }
        public int LowBatteryThresholdPercent { get; set; }
        public string FirmwareVersion { get; set; }
        public bool IsAwake { get; set; }
    }

    public static class RazerHid
    {
        public const ushort VID_RAZER = 0x1532;
        public const byte TX_ID = 0x1F;

        public static readonly Dictionary<ushort, string[]> SupportedPids = new Dictionary<ushort, string[]>
        {
            { 0x00D0, new string[] { "Razer Pro Click V2", "Wired" } },
            { 0x00D1, new string[] { "Razer Pro Click V2", "2.4GHz Wireless" } },
            { 0x00C7, new string[] { "Razer Pro Click V2 Vertical", "Wired" } },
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

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid, int MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

        [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData, IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize, out int RequiredSize, IntPtr DeviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern SafeFileHandle CreateFile(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        public static string FindControlInterface(out ushort foundPid)
        {
            foundPid = 0;
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr devInfo = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
            if (devInfo == IntPtr.Zero || devInfo == new IntPtr(-1))
                return null;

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
                            string path = Marshal.PtrToStringAuto(detailData + 4);
                            if (string.IsNullOrEmpty(path) || !path.ToLowerInvariant().Contains("vid_1532"))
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
                                            foundPid = attrs.ProductID;
                                            return path;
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
            return null;
        }

        private static byte[] BuildReport(byte txId, byte cmdClass, byte cmdId, byte dataSize, byte[] args)
        {
            byte[] buf = new byte[91];
            buf[0] = 0x00; // HID Report ID
            buf[1] = 0x00; // Status (New Command)
            buf[2] = txId; // Transaction ID (0x1F)
            buf[3] = 0x00;
            buf[4] = 0x00;
            buf[5] = 0x00;
            buf[6] = dataSize;
            buf[7] = cmdClass;
            buf[8] = cmdId;
            if (args != null && args.Length > 0)
            {
                Array.Copy(args, 0, buf, 9, Math.Min(args.Length, 80));
            }
            byte crc = 0;
            for (int i = 3; i < 89; i++)
            {
                crc ^= buf[i];
            }
            buf[89] = crc;
            buf[90] = 0x00;
            return buf;
        }

        public static byte[] SendCommand(SafeFileHandle handle, byte cmdClass, byte cmdId, byte dataSize, byte[] args = null, int maxRetries = 4)
        {
            byte[] req = BuildReport(TX_ID, cmdClass, cmdId, dataSize, args);
            byte[] resp = new byte[91];

            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                if (!HidD_SetFeature(handle, req, req.Length))
                {
                    Thread.Sleep(40);
                    continue;
                }

                Thread.Sleep(65);

                Array.Clear(resp, 0, resp.Length);
                resp[0] = 0x00;
                if (!HidD_GetFeature(handle, resp, resp.Length))
                {
                    Thread.Sleep(40);
                    continue;
                }

                if (resp[7] == cmdClass && resp[8] == cmdId && resp[1] == 0x02)
                {
                    return resp;
                }

                Thread.Sleep(50);
            }
            return resp;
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
                default: return 0x04;
            }
        }

        public static bool SetPollingRate(int hz, out int verifiedHz)
        {
            verifiedHz = 0;
            ushort pid;
            string path = FindControlInterface(out pid);
            if (path == null) return false;

            byte code = EncodePollingRate(hz);
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                byte[] setResp = SendCommand(h, 0x00, 0x05, 0x01, new byte[] { code });
                byte[] getResp = SendCommand(h, 0x00, 0x85, 0x01);
                verifiedHz = DecodePollingRate(getResp[9]);
                return verifiedHz == hz && setResp[1] == 0x02;
            }
        }

        public static bool SetDpi(int dpi)
        {
            if (dpi < 100) dpi = 100;
            if (dpi > 30000) dpi = 30000;
            ushort pid;
            string path = FindControlInterface(out pid);
            if (path == null) return false;

            byte hi = (byte)((dpi >> 8) & 0xFF);
            byte lo = (byte)(dpi & 0xFF);
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                // Class 0x04, Cmd 0x05, Size 0x07: [VARSTORE=0x01, dpiX_hi, dpiX_lo, dpiY_hi, dpiY_lo, 0, 0]
                byte[] resp = SendCommand(h, 0x04, 0x05, 0x07, new byte[] { 0x01, hi, lo, hi, lo, 0x00, 0x00 });
                return resp[1] == 0x02;
            }
        }

        public static bool SetIdleTime(int seconds)
        {
            if (seconds < 60) seconds = 60;
            if (seconds > 900) seconds = 900;
            ushort pid;
            string path = FindControlInterface(out pid);
            if (path == null) return false;

            byte hi = (byte)((seconds >> 8) & 0xFF);
            byte lo = (byte)(seconds & 0xFF);
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                // Class 0x07, Cmd 0x03, Size 0x02
                byte[] resp = SendCommand(h, 0x07, 0x03, 0x02, new byte[] { hi, lo });
                return resp[1] == 0x02;
            }
        }

        public static bool SetLowBatteryThreshold(int percent)
        {
            if (percent < 5) percent = 5;
            if (percent > 30) percent = 30;
            ushort pid;
            string path = FindControlInterface(out pid);
            if (path == null) return false;

            byte raw = (byte)Math.Round((percent / 100.0) * 255.0);
            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                // Class 0x07, Cmd 0x01, Size 0x01
                byte[] resp = SendCommand(h, 0x07, 0x01, 0x01, new byte[] { raw });
                return resp[1] == 0x02;
            }
        }

        public static RazerDeviceStatus GetStatus()
        {
            ushort pid;
            string path = FindControlInterface(out pid);
            if (path == null) return null;

            string[] info = SupportedPids[pid];
            var status = new RazerDeviceStatus
            {
                DeviceName = info[0],
                ConnectionMode = info[1],
                ProductId = pid,
                DevicePath = path
            };

            using (SafeFileHandle h = CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;

                // 1. Battery Level (Class 0x07, Cmd 0x80)
                byte[] batResp = SendCommand(h, 0x07, 0x80, 0x02);
                status.BatteryRaw = batResp[10];
                status.BatteryPercent = (int)Math.Round((batResp[10] / 255.0) * 100.0);
                status.IsAwake = (batResp[1] == 0x02 && batResp[10] > 0) || pid == 0x00D0 || pid == 0x00C7;

                // 2. Charging Status (Class 0x07, Cmd 0x84)
                byte[] chgResp = SendCommand(h, 0x07, 0x84, 0x02);
                status.IsCharging = chgResp[10] != 0;

                // 3. Polling Rate (Class 0x00, Cmd 0x85)
                byte[] pollResp = SendCommand(h, 0x00, 0x85, 0x01);
                status.PollingRateCode = pollResp[9];
                status.PollingRateHz = DecodePollingRate(pollResp[9]);

                // 4. Current DPI (Class 0x04, Cmd 0x85)
                byte[] dpiResp = SendCommand(h, 0x04, 0x85, 0x07, new byte[] { 0x00 });
                if (dpiResp[1] == 0x02)
                {
                    status.DpiX = (dpiResp[10] << 8) | dpiResp[11];
                    status.DpiY = (dpiResp[12] << 8) | dpiResp[13];
                }

                // 5. Sleep / Idle Timeout (Class 0x07, Cmd 0x83)
                byte[] idleResp = SendCommand(h, 0x07, 0x83, 0x02);
                if (idleResp[1] == 0x02)
                {
                    status.IdleTimeSeconds = (idleResp[9] << 8) | idleResp[10];
                }

                // 6. Low Battery Threshold (Class 0x07, Cmd 0x81)
                byte[] thrResp = SendCommand(h, 0x07, 0x81, 0x01);
                if (thrResp[1] == 0x02)
                {
                    status.LowBatteryThresholdPercent = (int)Math.Round((thrResp[9] / 255.0) * 100.0 / 5.0) * 5;
                }

                // 7. Firmware Version (Class 0x00, Cmd 0x81)
                byte[] fwResp = SendCommand(h, 0x00, 0x81, 0x02);
                status.FirmwareVersion = string.Format("v{0}.{1:D2}", fwResp[9], fwResp[10]);
            }

            return status;
        }
    }
}
"@

if (-not ("RazerProClickTray.RazerHid" -as [type])) {
    Add-Type -TypeDefinition $CSharpSource -Language CSharp
}

# Hide console window immediately so the app is completely headless
[RazerProClickTray.NativeWin32]::HideConsole()

# Single-instance mutex so multiple tray icons aren't spawned accidentally
$createdNew = $false
$mutex = New-Object System.Threading.Mutex($true, "Global\RazerProClickV2TrayToolMutex", [ref]$createdNew)
if (-not $createdNew) {
    exit 0
}

# Ensure polling rate is set to InitialPollingRate (250 Hz by default) on startup
$verifiedStartupHz = 0
[RazerProClickTray.RazerHid]::SetPollingRate($InitialPollingRate, [ref]$verifiedStartupHz) | Out-Null

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[System.Windows.Forms.Application]::EnableVisualStyles()

$notifyIcon = New-Object System.Windows.Forms.NotifyIcon
$notifyIcon.Visible = $true

$contextMenu = New-Object System.Windows.Forms.ContextMenuStrip
$contextMenu.ShowImageMargin = $true

# --- Header Info Items ---
$lblHeader = New-Object System.Windows.Forms.ToolStripMenuItem("Razer Pro Click V2")
$lblHeader.Font = New-Object System.Drawing.Font($contextMenu.Font, [System.Drawing.FontStyle]::Bold)
$lblHeader.Enabled = $false
$contextMenu.Items.Add($lblHeader) | Out-Null

$lblBattery = New-Object System.Windows.Forms.ToolStripMenuItem("Battery: Reading...")
$lblBattery.Enabled = $false
$contextMenu.Items.Add($lblBattery) | Out-Null

$lblDetails = New-Object System.Windows.Forms.ToolStripMenuItem("Polling: -- Hz | DPI: ----")
$lblDetails.Enabled = $false
$contextMenu.Items.Add($lblDetails) | Out-Null

$contextMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

# --- 1. Polling Rate Submenu ---
$pollMenu = New-Object System.Windows.Forms.ToolStripMenuItem("Polling Rate")
$rateItems = @{}
foreach ($rate in @(125, 250, 500, 1000)) {
    $label = if ($rate -eq 250) { "250 Hz (Recommended)" } else { "$rate Hz" }
    $item = New-Object System.Windows.Forms.ToolStripMenuItem($label)
    $item.Tag = $rate
    $item.Add_Click({
        param($sender, $e)
        $target = [int]$sender.Tag
        $v = 0
        if ([RazerProClickTray.RazerHid]::SetPollingRate($target, [ref]$v)) {
            Update-TrayStatus
            $notifyIcon.ShowBalloonTip(2000, "Razer Pro Click V2", "Polling rate set to $v Hz.", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    })
    $pollMenu.DropDownItems.Add($item) | Out-Null
    $rateItems[$rate] = $item
}
$contextMenu.Items.Add($pollMenu) | Out-Null

# --- 2. DPI Presets Submenu ---
$dpiMenu = New-Object System.Windows.Forms.ToolStripMenuItem("DPI Sensitivity")
$dpiItems = @{}
foreach ($dpi in @(400, 800, 1200, 1600, 2400, 2600, 3200, 6400)) {
    $item = New-Object System.Windows.Forms.ToolStripMenuItem("$dpi DPI")
    $item.Tag = $dpi
    $item.Add_Click({
        param($sender, $e)
        $targetDpi = [int]$sender.Tag
        if ([RazerProClickTray.RazerHid]::SetDpi($targetDpi)) {
            Update-TrayStatus
            $notifyIcon.ShowBalloonTip(2000, "Razer Pro Click V2", "Sensitivity set to $targetDpi DPI.", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    })
    $dpiMenu.DropDownItems.Add($item) | Out-Null
    $dpiItems[$dpi] = $item
}
$contextMenu.Items.Add($dpiMenu) | Out-Null

# --- 3. Sleep / Idle Timeout Submenu ---
$idleMenu = New-Object System.Windows.Forms.ToolStripMenuItem("Sleep Timeout (Idle)")
$idleItems = @{}
foreach ($mins in @(1, 2, 3, 5, 10, 15)) {
    $secs = $mins * 60
    $label = if ($mins -eq 1) { "1 Minute" } else { "$mins Minutes" }
    $item = New-Object System.Windows.Forms.ToolStripMenuItem($label)
    $item.Tag = $secs
    $item.Add_Click({
        param($sender, $e)
        $targetSecs = [int]$sender.Tag
        if ([RazerProClickTray.RazerHid]::SetIdleTime($targetSecs)) {
            Update-TrayStatus
            $m = [int]($targetSecs / 60)
            $notifyIcon.ShowBalloonTip(2000, "Razer Pro Click V2", "Sleep timeout set to $m minute(s).", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    })
    $idleMenu.DropDownItems.Add($item) | Out-Null
    $idleItems[$secs] = $item
}
$contextMenu.Items.Add($idleMenu) | Out-Null

# --- 4. Low Battery Warning Threshold Submenu ---
$lowBatMenu = New-Object System.Windows.Forms.ToolStripMenuItem("Low Battery Threshold")
$lowBatItems = @{}
foreach ($pct in @(5, 10, 15, 20, 25, 30)) {
    $item = New-Object System.Windows.Forms.ToolStripMenuItem("$pct%")
    $item.Tag = $pct
    $item.Add_Click({
        param($sender, $e)
        $targetPct = [int]$sender.Tag
        if ([RazerProClickTray.RazerHid]::SetLowBatteryThreshold($targetPct)) {
            Update-TrayStatus
            $notifyIcon.ShowBalloonTip(2000, "Razer Pro Click V2", "Hardware low-battery threshold set to $targetPct%.", [System.Windows.Forms.ToolTipIcon]::Info)
        }
    })
    $lowBatMenu.DropDownItems.Add($item) | Out-Null
    $lowBatItems[$pct] = $item
}
$contextMenu.Items.Add($lowBatMenu) | Out-Null

$contextMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

# --- 5. Tray Settings Submenu (Refresh Interval & Run at Startup) ---
$settingsMenu = New-Object System.Windows.Forms.ToolStripMenuItem("Tray Settings")

$refreshMenu = New-Object System.Windows.Forms.ToolStripMenuItem("Refresh Interval")
$refreshItems = @{}
foreach ($sec in @(10, 30, 60, 300)) {
    $label = if ($sec -lt 60) { "$sec Seconds" } elseif ($sec -eq 60) { "1 Minute" } else { "$([int]($sec/60)) Minutes" }
    $item = New-Object System.Windows.Forms.ToolStripMenuItem($label)
    $item.Tag = $sec
    $item.Checked = ($sec -eq $InitialRefreshSeconds)
    $item.Add_Click({
        param($sender, $e)
        $newSec = [int]$sender.Tag
        $timer.Interval = $newSec * 1000
        foreach ($k in $refreshItems.Keys) {
            $refreshItems[$k].Checked = ($k -eq $newSec)
        }
    })
    $refreshMenu.DropDownItems.Add($item) | Out-Null
    $refreshItems[$sec] = $item
}
$settingsMenu.DropDownItems.Add($refreshMenu) | Out-Null

# Run at Windows Startup toggle (Registry Run key)
$RunRegPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
$RunRegName = "RazerProClickV2Tray"
$ScriptFullPath = $MyInvocation.MyCommand.Path
$VbsLauncherPath = Join-Path (Split-Path -Parent $ScriptFullPath) "start_tray_monitor.vbs"

function Test-StartupEnabled {
    try {
        $val = Get-ItemProperty -Path $RunRegPath -Name $RunRegName -ErrorAction SilentlyContinue
        return ($null -ne $val -and $null -ne $val.$RunRegName)
    } catch {
        return $false
    }
}

$startupItem = New-Object System.Windows.Forms.ToolStripMenuItem("Start with Windows")
$startupItem.Checked = (Test-StartupEnabled)
$startupItem.Add_Click({
    if (Test-StartupEnabled) {
        Remove-ItemProperty -Path $RunRegPath -Name $RunRegName -ErrorAction SilentlyContinue
        $startupItem.Checked = $false
    } else {
        $cmd = "wscript.exe `"$VbsLauncherPath`""
        Set-ItemProperty -Path $RunRegPath -Name $RunRegName -Value $cmd
        $startupItem.Checked = $true
    }
})
$settingsMenu.DropDownItems.Add($startupItem) | Out-Null

$contextMenu.Items.Add($settingsMenu) | Out-Null

# --- Refresh & Exit ---
$refreshNowItem = New-Object System.Windows.Forms.ToolStripMenuItem("Refresh Status Now")
$refreshNowItem.Add_Click({ Update-TrayStatus })
$contextMenu.Items.Add($refreshNowItem) | Out-Null

$contextMenu.Items.Add((New-Object System.Windows.Forms.ToolStripSeparator)) | Out-Null

$exitItem = New-Object System.Windows.Forms.ToolStripMenuItem("Exit")
$exitItem.Add_Click({
    $timer.Stop()
    $notifyIcon.Visible = $false
    if ($script:lastIconHandle -ne [IntPtr]::Zero) {
        [RazerProClickTray.NativeWin32]::DestroyIcon($script:lastIconHandle) | Out-Null
    }
    $notifyIcon.Dispose()
    $mutex.ReleaseMutex()
    $mutex.Dispose()
    [System.Windows.Forms.Application]::Exit()
})
$contextMenu.Items.Add($exitItem) | Out-Null

$notifyIcon.ContextMenuStrip = $contextMenu

# Double-click or left-click shows a balloon notification with full status
$notifyIcon.Add_MouseClick({
    param($sender, $e)
    if ($e.Button -eq [System.Windows.Forms.MouseButtons]::Left) {
        Update-TrayStatus
        if ($null -ne $script:lastStatus) {
            $st = $script:lastStatus
            $chg = if ($st.IsCharging) { "Charging" } else { "On Battery" }
            $bat = if (-not $st.IsAwake -and $st.BatteryRaw -eq 0) { "Sleeping (Move mouse to wake)" } else { "$($st.BatteryPercent)% ($chg)" }
            $msg = "Battery: $bat`nPolling Rate: $($st.PollingRateHz) Hz`nSensitivity: $($st.DpiX) DPI`nSleep Timeout: $([int]($st.IdleTimeSeconds/60)) min"
            $notifyIcon.ShowBalloonTip(2500, "$($st.DeviceName) [$($st.ConnectionMode)]", $msg, [System.Windows.Forms.ToolTipIcon]::Info)
        }
    }
})

$script:lastIconHandle = [IntPtr]::Zero
$script:lastStatus = $null
$script:lastValidBattery = -1

function New-BatteryIcon {
    param([int]$Percent, [bool]$Charging, [bool]$Awake)
    $bmp = New-Object System.Drawing.Bitmap(16, 16)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::SingleBitPerPixelGridFit

    $color = if (-not $Awake -and $Percent -le 0) {
        [System.Drawing.Color]::FromArgb(160, 160, 160)
    } elseif ($Charging) {
        [System.Drawing.Color]::FromArgb(0, 220, 255)
    } elseif ($Percent -le 15) {
        [System.Drawing.Color]::FromArgb(255, 75, 75)
    } elseif ($Percent -le 35) {
        [System.Drawing.Color]::FromArgb(255, 200, 40)
    } else {
        [System.Drawing.Color]::FromArgb(40, 230, 90)
    }

    $brush = New-Object System.Drawing.SolidBrush($color)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(60, 60, 60))

    # Top progress bar (2px height)
    $g.FillRectangle($bgBrush, 0, 0, 16, 2)
    $displayPct = if ($Percent -gt 0) { $Percent } else { 0 }
    $barWidth = [Math]::Max(2, [Math]::Min(16, [int][Math]::Round(($displayPct / 100.0) * 16)))
    if ($displayPct -gt 0) {
        $g.FillRectangle($brush, 0, 0, $barWidth, 2)
    }

    $txt = if (-not $Awake -and $Percent -le 0) { "Zz" } elseif ($Percent -ge 100) { "FL" } else { "$Percent" }
    $font = New-Object System.Drawing.Font("Tahoma", 8, [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = [System.Drawing.StringAlignment]::Center
    $sf.LineAlignment = [System.Drawing.StringAlignment]::Center
    $rect = New-Object System.Drawing.RectangleF(0, 3, 16, 13)
    $g.DrawString($txt, $font, $brush, $rect, $sf)

    $g.Dispose()
    $brush.Dispose()
    $bgBrush.Dispose()
    $font.Dispose()

    $hIcon = $bmp.GetHicon()
    $bmp.Dispose()
    return $hIcon
}

function Update-TrayStatus {
    try {
        $st = [RazerProClickTray.RazerHid]::GetStatus()
        $script:lastStatus = $st

        if ($null -eq $st) {
            $notifyIcon.Text = "Razer Pro Click V2: Disconnected"
            $lblHeader.Text = "Razer Pro Click V2 (Disconnected)"
            $lblBattery.Text = "Battery: --"
            $lblDetails.Text = "Plug in receiver or USB-C cable"
            $newH = New-BatteryIcon -Percent 0 -Charging $false -Awake $false
            $notifyIcon.Icon = [System.Drawing.Icon]::FromHandle($newH)
            if ($script:lastIconHandle -ne [IntPtr]::Zero) {
                [RazerProClickTray.NativeWin32]::DestroyIcon($script:lastIconHandle) | Out-Null
            }
            $script:lastIconHandle = $newH
            return
        }

        if ($st.IsAwake -and $st.BatteryRaw -gt 0) {
            $script:lastValidBattery = $st.BatteryPercent
        }
        $shownPct = if ($st.IsAwake -or $script:lastValidBattery -lt 0) { $st.BatteryPercent } else { $script:lastValidBattery }

        $chg = if ($st.IsCharging) { "Charging" } else { "Discharging" }
        $batStr = if (-not $st.IsAwake -and $st.BatteryRaw -eq 0) {
            if ($script:lastValidBattery -gt 0) { "$($script:lastValidBattery)% (Sleeping)" } else { "Sleeping" }
        } else {
            "$($st.BatteryPercent)% ($chg)"
        }

        $idleMins = [int][Math]::Round($st.IdleTimeSeconds / 60.0)
        $lblHeader.Text = "$($st.DeviceName) [$($st.ConnectionMode)]"
        $lblBattery.Text = "Battery: $batStr  (FW $($st.FirmwareVersion))"
        $lblDetails.Text = "Poll: $($st.PollingRateHz) Hz | $($st.DpiX) DPI | Sleep: ${idleMins}m"

        # NotifyIcon.Text is limited to 63 chars in standard WinForms NotifyIcon
        $tip = "Pro Click V2: $batStr`n$($st.PollingRateHz)Hz | $($st.DpiX) DPI"
        if ($tip.Length -gt 63) { $tip = $tip.Substring(0, 63) }
        $notifyIcon.Text = $tip

        foreach ($k in $rateItems.Keys) {
            $rateItems[$k].Checked = ($k -eq $st.PollingRateHz)
        }
        foreach ($k in $dpiItems.Keys) {
            $dpiItems[$k].Checked = ($k -eq $st.DpiX)
        }
        foreach ($k in $idleItems.Keys) {
            $idleItems[$k].Checked = ($k -eq $st.IdleTimeSeconds)
        }
        foreach ($k in $lowBatItems.Keys) {
            $lowBatItems[$k].Checked = ($k -eq $st.LowBatteryThresholdPercent)
        }

        $newH = New-BatteryIcon -Percent $shownPct -Charging $st.IsCharging -Awake $st.IsAwake
        $notifyIcon.Icon = [System.Drawing.Icon]::FromHandle($newH)
        if ($script:lastIconHandle -ne [IntPtr]::Zero) {
            [RazerProClickTray.NativeWin32]::DestroyIcon($script:lastIconHandle) | Out-Null
        }
        $script:lastIconHandle = $newH
    } catch {
        $notifyIcon.Text = "Razer Pro Click V2: HID Error"
    }
}

Update-TrayStatus

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = [Math]::Max(5, $InitialRefreshSeconds) * 1000
$timer.Add_Tick({ Update-TrayStatus })
$timer.Start()

[System.Windows.Forms.Application]::Run()
