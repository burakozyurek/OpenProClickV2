using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32;

[assembly: AssemblyTitle("OpenProClickV2 Setup")]
[assembly: AssemblyDescription("Installer & Uninstaller for OpenProClickV2")]
[assembly: AssemblyCompany("OpenProClickV2")]
[assembly: AssemblyProduct("OpenProClickV2")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace OpenProClickSetup
{
    internal static class SetupWin32
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int sz);

        public static void EnableDarkTitleBar(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                int dark = 1, sz = Marshal.SizeOf(typeof(int));
                if (DwmSetWindowAttribute(hwnd, 20, ref dark, sz) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref dark, sz);
            }
            catch { }
        }

        public static GraphicsPath RoundedRect(float x, float y, float w, float h, float r)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(0.5f, Math.Min(r, Math.Min(w, h) * 0.5f)) * 2f;
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    internal class SetupButton : Button
    {
        public Color FillColor = Color.FromArgb(35, 38, 43);
        public Color BorderColor = Color.FromArgb(49, 53, 60);
        private bool hovered, pressed;

        public SetupButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = pressed = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); pressed = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(20, 21, 23));
            Color fill = !Enabled ? Color.FromArgb(28, 30, 34) : (pressed ? ControlPaint.Dark(FillColor, 0.05f) : (hovered ? ControlPaint.Light(FillColor, 0.06f) : FillColor));
            using (GraphicsPath gp = SetupWin32.RoundedRect(0.5f, 0.5f, Width - 2f, Height - 2f, 6f))
            using (SolidBrush br = new SolidBrush(fill))
            using (Pen pen = new Pen(BorderColor, 1f))
            {
                e.Graphics.FillPath(br, gp);
                e.Graphics.DrawPath(pen, gp);
            }
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 0, Width, Height), Enabled ? ForeColor : Color.FromArgb(104, 111, 122), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    internal class SetupCheckBox : Control
    {
        private bool isChecked, hovered;
        public bool Checked { get { return isChecked; } set { isChecked = value; Invalidate(); } }

        public SetupCheckBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            Height = 22;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
        protected override void OnMouseClick(MouseEventArgs e) { base.OnMouseClick(e); if (e.Button == MouseButtons.Left) { isChecked = !isChecked; Invalidate(); } }
        protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Space) { isChecked = !isChecked; Invalidate(); e.Handled = true; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Color.FromArgb(27, 29, 32));
            float by = (Height - 15f) * 0.5f;
            Color fill = isChecked ? Color.FromArgb(46, 160, 67) : (hovered ? Color.FromArgb(42, 46, 52) : Color.FromArgb(35, 38, 43));
            Color border = isChecked ? Color.FromArgb(46, 160, 67) : (hovered ? Color.FromArgb(74, 80, 90) : Color.FromArgb(55, 60, 68));
            using (GraphicsPath bp = SetupWin32.RoundedRect(0.5f, by, 14.5f, 14.5f, 3.5f))
            using (SolidBrush br = new SolidBrush(fill))
            using (Pen pen = new Pen(border, 1f))
            {
                g.FillPath(br, bp);
                g.DrawPath(pen, bp);
            }
            if (isChecked)
            {
                using (Pen cp = new Pen(Color.White, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(cp, new[] { new PointF(4.2f, by + 7.6f), new PointF(6.8f, by + 10.3f), new PointF(11.4f, by + 4.8f) });
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(23, 0, Math.Max(10, Width - 23), Height), ForeColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    internal static class InstallerEngine
    {
        public const string AppName = "OpenProClickV2";
        public const string AppVersion = "1.1.0";
        public const string UninstallRegKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OpenProClickV2";
        public const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public const string PrefsRegKey = @"Software\RazerProClickV2Tray";

        public static string DefaultInstallDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\OpenProClickV2"); }
        }

        public static string StartMenuShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "OpenProClickV2.lnk"); }
        }

        public static string DesktopShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "OpenProClickV2.lnk"); }
        }

        public static void StopRunningInstances()
        {
            int selfId = Process.GetCurrentProcess().Id;
            foreach (string name in new[] { "OpenProClickV2", "RazerProClickV2Tray" })
            {
                try
                {
                    foreach (Process p in Process.GetProcessesByName(name))
                    {
                        using (p)
                        {
                            if (p.Id == selfId) continue;
                            try { p.Kill(); p.WaitForExit(2000); } catch { }
                        }
                    }
                }
                catch { }
            }
            Thread.Sleep(250);
        }

        private static void ExtractResource(string resName, string destPath)
        {
            using (Stream rs = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName))
            {
                if (rs == null) throw new InvalidOperationException("Missing embedded resource: " + resName);
                using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None))
                    rs.CopyTo(fs);
            }
        }

        private static void CreateShortcut(string lnkPath, string targetExe, string args, string workDir, string desc)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null) return;
                object shell = Activator.CreateInstance(shellType);
                object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type scType = sc.GetType();
                scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args });
                scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetExe + ",0" });
                scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            catch { }
        }

        public static string Install(string installDir, bool startMenuShortcut, bool desktopShortcut, bool autoStart)
        {
            StopRunningInstances();
            Directory.CreateDirectory(installDir);

            string exePath = Path.Combine(installDir, "OpenProClickV2.exe");
            string readmePath = Path.Combine(installDir, "README.md");
            string uninstallPath = Path.Combine(installDir, "Uninstall.exe");

            ExtractResource("OpenProClickV2.payload.exe", exePath);
            try { ExtractResource("OpenProClickV2.readme.md", readmePath); } catch { }

            string selfPath = Application.ExecutablePath;
            if (!string.Equals(Path.GetFullPath(selfPath), Path.GetFullPath(uninstallPath), StringComparison.OrdinalIgnoreCase))
                File.Copy(selfPath, uninstallPath, true);

            if (startMenuShortcut)
                CreateShortcut(StartMenuShortcutPath, exePath, "--gui", installDir, "OpenProClickV2 Control Center for Razer Pro Click V2");
            if (desktopShortcut)
                CreateShortcut(DesktopShortcutPath, exePath, "--gui", installDir, "OpenProClickV2 Control Center for Razer Pro Click V2");

            using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
            {
                if (runKey != null)
                {
                    runKey.DeleteValue("RazerProClickV2Tray", false);
                    if (autoStart) runKey.SetValue(AppName, "\"" + exePath + "\" --tray", RegistryValueKind.String);
                    else runKey.DeleteValue(AppName, false);
                }
            }

            using (RegistryKey uninst = Registry.CurrentUser.CreateSubKey(UninstallRegKey))
            {
                if (uninst != null)
                {
                    uninst.SetValue("DisplayName", AppName, RegistryValueKind.String);
                    uninst.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
                    uninst.SetValue("Publisher", "OpenProClickV2", RegistryValueKind.String);
                    uninst.SetValue("DisplayIcon", exePath + ",0", RegistryValueKind.String);
                    uninst.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    uninst.SetValue("UninstallString", "\"" + uninstallPath + "\" --uninstall", RegistryValueKind.String);
                    uninst.SetValue("QuietUninstallString", "\"" + uninstallPath + "\" --uninstall --silent", RegistryValueKind.String);
                    uninst.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"), RegistryValueKind.String);
                    uninst.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    uninst.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                    uninst.SetValue("EstimatedSize", 820, RegistryValueKind.DWord);
                }
            }

            return exePath;
        }

        public static void Uninstall(bool removePreferences)
        {
            StopRunningInstances();

            string installDir = null;
            try
            {
                using (RegistryKey uninst = Registry.CurrentUser.OpenSubKey(UninstallRegKey, false))
                    if (uninst != null) installDir = uninst.GetValue("InstallLocation") as string;
            }
            catch { }

            if (string.IsNullOrEmpty(installDir))
            {
                string curDir = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(curDir) && File.Exists(Path.Combine(curDir, "OpenProClickV2.exe")))
                    installDir = curDir;
                else
                    installDir = DefaultInstallDir;
            }

            try { if (File.Exists(StartMenuShortcutPath)) File.Delete(StartMenuShortcutPath); } catch { }
            try { if (File.Exists(DesktopShortcutPath)) File.Delete(DesktopShortcutPath); } catch { }

            try
            {
                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (runKey != null)
                    {
                        runKey.DeleteValue(AppName, false);
                        runKey.DeleteValue("RazerProClickV2Tray", false);
                    }
                }
            }
            catch { }

            try { Registry.CurrentUser.DeleteSubKeyTree(UninstallRegKey, false); } catch { }
            if (removePreferences)
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(PrefsRegKey, false); } catch { }
            }

            if (!string.IsNullOrEmpty(installDir) && Directory.Exists(installDir))
            {
                foreach (string fn in new[] { "OpenProClickV2.exe", "RazerProClickV2Tray.exe", "README.md" })
                {
                    string fp = Path.Combine(installDir, fn);
                    try { if (File.Exists(fp)) File.Delete(fp); } catch { }
                }

                string selfPath = Path.GetFullPath(Application.ExecutablePath);
                string uninstExe = Path.Combine(installDir, "Uninstall.exe");
                if (string.Equals(selfPath, Path.GetFullPath(uninstExe), StringComparison.OrdinalIgnoreCase))
                {
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe",
                        string.Format("/c ping 127.0.0.1 -n 2 >nul & del /f /q \"{0}\" & rmdir \"{1}\"", selfPath, installDir))
                    {
                        CreateNoWindow = true,
                        UseShellExecute = false,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    try { Process.Start(psi); } catch { }
                }
                else
                {
                    try { if (File.Exists(uninstExe)) File.Delete(uninstExe); } catch { }
                    try { Directory.Delete(installDir, false); } catch { }
                }
            }
        }
    }

    internal class SetupWizardForm : Form
    {
        private static readonly Color BgDark = Color.FromArgb(20, 21, 23), CardBg = Color.FromArgb(27, 29, 32), CardBorder = Color.FromArgb(39, 42, 47);
        private static readonly Color ControlBg = Color.FromArgb(35, 38, 43), ControlBorder = Color.FromArgb(49, 53, 60);
        private static readonly Color AccentGreen = Color.FromArgb(46, 160, 67), AccentRed = Color.FromArgb(229, 83, 75);
        private static readonly Color TextPrimary = Color.FromArgb(236, 238, 242), TextSecondary = Color.FromArgb(142, 149, 160), TextMuted = Color.FromArgb(104, 111, 122);

        private readonly bool isUninstall;
        private readonly Font fTitle = new Font("Segoe UI Semibold", 13.5f, FontStyle.Bold);
        private readonly Font fBold = new Font("Segoe UI Semibold", 9.25f, FontStyle.Bold);
        private readonly Font fReg = new Font("Segoe UI", 9f, FontStyle.Regular);
        private readonly Font fSmall = new Font("Segoe UI", 8.5f, FontStyle.Regular);
        private Bitmap appBmp;
        private Icon appIcon;

        private TextBox txtDir;
        private SetupCheckBox chkStartMenu, chkDesktop, chkAutoStart, chkLaunchNow, chkRemovePrefs;
        private SetupButton btnAction, btnCancel;
        private Label lblStatus;

        public SetupWizardForm(bool uninstallMode)
        {
            isUninstall = uninstallMode;
            Text = isUninstall ? "Uninstall OpenProClickV2" : "OpenProClickV2 Setup";
            ClientSize = isUninstall ? new Size(450, 224) : new Size(500, 356);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = BgDark;
            ForeColor = TextPrimary;
            Font = fReg;

            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null) Icon = appIcon;
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("OpenProClickV2.icon256.png"))
                    appBmp = s != null ? new Bitmap(s) : (appIcon != null ? appIcon.ToBitmap() : null);
            }
            catch { }

            BuildUi();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            SetupWin32.EnableDarkTitleBar(Handle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                fTitle.Dispose(); fBold.Dispose(); fReg.Dispose(); fSmall.Dispose();
                if (appBmp != null) appBmp.Dispose();
                if (appIcon != null) appIcon.Dispose();
            }
            base.Dispose(disposing);
        }

        private Panel MakeCard(int x, int y, int w, int h)
        {
            Panel p = new Panel { Location = new Point(x, y), Size = new Size(w, h), BackColor = CardBg };
            p.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(BgDark);
                using (GraphicsPath gp = SetupWin32.RoundedRect(0.5f, 0.5f, p.Width - 2f, p.Height - 2f, 10f))
                using (SolidBrush br = new SolidBrush(CardBg))
                using (Pen pen = new Pen(CardBorder, 1f))
                {
                    e.Graphics.FillPath(br, gp);
                    e.Graphics.DrawPath(pen, gp);
                }
            };
            Controls.Add(p);
            return p;
        }

        private void BuildUi()
        {
            int cw = ClientSize.Width - 36;
            Panel header = MakeCard(18, 16, cw, 72);
            Panel iconBox = new Panel { Location = new Point(16, 16), Size = new Size(40, 40), BackColor = CardBg };
            iconBox.Paint += (s, e) =>
            {
                if (appBmp != null)
                {
                    e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    e.Graphics.DrawImage(appBmp, 0, 0, 40, 40);
                }
            };
            header.Controls.Add(iconBox);

            header.Controls.Add(new Label
            {
                Text = isUninstall ? "Uninstall OpenProClickV2" : "Install OpenProClickV2",
                Location = new Point(68, 14),
                Size = new Size(cw - 84, 24),
                ForeColor = TextPrimary,
                Font = fTitle
            });
            header.Controls.Add(new Label
            {
                Text = isUninstall ? "Remove the app, shortcuts, and background tray monitor" : "v1.1.0 \u00B7 Control Center & Battery Monitor for Razer Pro Click V2",
                Location = new Point(68, 40),
                Size = new Size(cw - 84, 18),
                ForeColor = TextSecondary,
                Font = fSmall
            });

            if (isUninstall)
            {
                Panel body = MakeCard(18, 100, cw, 64);
                chkRemovePrefs = new SetupCheckBox
                {
                    Text = "Also delete saved preferences and custom game rules",
                    Location = new Point(16, 21),
                    Size = new Size(cw - 32, 22),
                    ForeColor = TextPrimary,
                    Font = fReg,
                    Checked = false
                };
                body.Controls.Add(chkRemovePrefs);

                lblStatus = new Label { Text = "", Location = new Point(18, 182), Size = new Size(210, 20), ForeColor = TextMuted, Font = fSmall };
                Controls.Add(lblStatus);

                btnCancel = new SetupButton { Text = "Cancel", Location = new Point(cw - 176, 176), Size = new Size(88, 32), Font = fReg, ForeColor = TextPrimary };
                btnCancel.Click += (s, e) => Close();
                Controls.Add(btnCancel);

                btnAction = new SetupButton { Text = "Uninstall", Location = new Point(cw - 78, 176), Size = new Size(96, 32), FillColor = AccentRed, BorderColor = AccentRed, ForeColor = Color.White, Font = fBold };
                btnAction.Click += OnUninstallClicked;
                Controls.Add(btnAction);
                return;
            }

            Panel opts = MakeCard(18, 100, cw, 194);
            opts.Controls.Add(new Label { Text = "Destination folder", Location = new Point(16, 14), Size = new Size(200, 18), ForeColor = TextSecondary, Font = fSmall });

            Panel dirBox = new Panel { Location = new Point(16, 36), Size = new Size(cw - 118, 28), BackColor = ControlBg };
            dirBox.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(CardBg);
                using (GraphicsPath gp = SetupWin32.RoundedRect(0.5f, 0.5f, dirBox.Width - 2f, dirBox.Height - 2f, 6f))
                using (SolidBrush br = new SolidBrush(ControlBg))
                using (Pen pen = new Pen(ControlBorder, 1f))
                {
                    e.Graphics.FillPath(br, gp);
                    e.Graphics.DrawPath(pen, gp);
                }
            };
            txtDir = new TextBox
            {
                Text = InstallerEngine.DefaultInstallDir,
                BorderStyle = BorderStyle.None,
                BackColor = ControlBg,
                ForeColor = TextPrimary,
                Font = fSmall,
                Location = new Point(8, 6),
                Width = dirBox.Width - 16
            };
            dirBox.Controls.Add(txtDir);
            opts.Controls.Add(dirBox);

            SetupButton btnBrowse = new SetupButton { Text = "Browse\u2026", Location = new Point(cw - 94, 36), Size = new Size(78, 28), Font = fSmall, ForeColor = TextPrimary };
            btnBrowse.Click += (s, e) =>
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog { SelectedPath = txtDir.Text, Description = "Choose install folder for OpenProClickV2" })
                    if (fbd.ShowDialog(this) == DialogResult.OK) txtDir.Text = fbd.SelectedPath;
            };
            opts.Controls.Add(btnBrowse);

            chkStartMenu = new SetupCheckBox { Text = "Create Start Menu shortcut", Location = new Point(16, 78), Size = new Size(cw - 32, 22), ForeColor = TextPrimary, Checked = true };
            chkDesktop = new SetupCheckBox { Text = "Create Desktop shortcut", Location = new Point(16, 104), Size = new Size(cw - 32, 22), ForeColor = TextPrimary, Checked = true };
            chkAutoStart = new SetupCheckBox { Text = "Launch automatically at Windows login", Location = new Point(16, 130), Size = new Size(cw - 32, 22), ForeColor = TextPrimary, Checked = true };
            chkLaunchNow = new SetupCheckBox { Text = "Open OpenProClickV2 after installation", Location = new Point(16, 156), Size = new Size(cw - 32, 22), ForeColor = TextPrimary, Checked = true };
            opts.Controls.Add(chkStartMenu);
            opts.Controls.Add(chkDesktop);
            opts.Controls.Add(chkAutoStart);
            opts.Controls.Add(chkLaunchNow);

            lblStatus = new Label { Text = "No administrator permissions required", Location = new Point(18, 314), Size = new Size(260, 20), ForeColor = TextMuted, Font = fSmall };
            Controls.Add(lblStatus);

            btnCancel = new SetupButton { Text = "Cancel", Location = new Point(cw - 186, 308), Size = new Size(88, 34), Font = fReg, ForeColor = TextPrimary };
            btnCancel.Click += (s, e) => Close();
            Controls.Add(btnCancel);

            btnAction = new SetupButton { Text = "Install", Location = new Point(cw - 88, 308), Size = new Size(106, 34), FillColor = AccentGreen, BorderColor = AccentGreen, ForeColor = Color.White, Font = fBold };
            btnAction.Click += OnInstallClicked;
            Controls.Add(btnAction);
        }

        private void OnInstallClicked(object sender, EventArgs e)
        {
            string targetDir = (txtDir.Text ?? "").Trim();
            if (string.IsNullOrEmpty(targetDir)) targetDir = InstallerEngine.DefaultInstallDir;
            btnAction.Enabled = btnCancel.Enabled = false;
            lblStatus.Text = "Installing OpenProClickV2\u2026";
            lblStatus.ForeColor = TextSecondary;
            Application.DoEvents();

            try
            {
                string installedExe = InstallerEngine.Install(targetDir, chkStartMenu.Checked, chkDesktop.Checked, chkAutoStart.Checked);
                lblStatus.Text = "Installation complete";
                lblStatus.ForeColor = Color.FromArgb(50, 199, 89);
                Application.DoEvents();

                if (chkLaunchNow.Checked)
                {
                    try { Process.Start(new ProcessStartInfo(installedExe, "--gui") { WorkingDirectory = targetDir, UseShellExecute = true }); }
                    catch { }
                }
                Close();
            }
            catch (Exception ex)
            {
                btnAction.Enabled = btnCancel.Enabled = true;
                lblStatus.Text = "Installation failed";
                lblStatus.ForeColor = AccentRed;
                MessageBox.Show(this, "Could not complete installation:\n\n" + ex.Message, "OpenProClickV2 Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUninstallClicked(object sender, EventArgs e)
        {
            btnAction.Enabled = btnCancel.Enabled = false;
            lblStatus.Text = "Removing OpenProClickV2\u2026";
            Application.DoEvents();
            try
            {
                InstallerEngine.Uninstall(chkRemovePrefs != null && chkRemovePrefs.Checked);
                MessageBox.Show(this, "OpenProClickV2 has been uninstalled.", "Uninstall OpenProClickV2", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }
            catch (Exception ex)
            {
                btnAction.Enabled = btnCancel.Enabled = true;
                MessageBox.Show(this, "Uninstall error:\n\n" + ex.Message, "Uninstall OpenProClickV2", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool uninstall = Path.GetFileNameWithoutExtension(Application.ExecutablePath).StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase);
            bool silent = false;
            string customDir = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/uninstall", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/x", StringComparison.OrdinalIgnoreCase))
                        uninstall = true;
                    else if (string.Equals(a, "--silent", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/silent", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/S", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "/q", StringComparison.OrdinalIgnoreCase))
                        silent = true;
                    else if (a.StartsWith("--dir=", StringComparison.OrdinalIgnoreCase))
                        customDir = a.Substring(6).Trim('"');
                }
            }

            if (silent)
            {
                try
                {
                    if (uninstall) InstallerEngine.Uninstall(false);
                    else InstallerEngine.Install(string.IsNullOrEmpty(customDir) ? InstallerEngine.DefaultInstallDir : customDir, true, false, true);
                    return 0;
                }
                catch { return 1; }
            }

            try { SetupWin32.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupWizardForm(uninstall));
            return 0;
        }
    }
}
