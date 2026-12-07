// Copyright (c) 2026 funstryy. All Rights Reserved. Proprietary License (see LICENSE) - Personal use only; no reproduction, modification, or redistribution without written permission.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace CloudPCClient
{
    public class ClientForm : Form
    {
        // Baked in when compiled by build-apps.ps1 / CloudPC-Host.exe
        private const string FRIENDLY_NAME = "__FRIENDLY_NAME__";
        private const string WELCOME_SUB = "__WELCOME_SUB__";
        private const string HOST_IP = "__HOST_IP__";
        private const string APP_NAME = "__APP_NAME__";
        private const string SECRET_TOKEN = "__SECRET_TOKEN__";
        private const int ACCENT_R = __ACCENT_R__;
        private const int ACCENT_G = __ACCENT_G__;
        private const int ACCENT_B = __ACCENT_B__;
        private const int HOST_API_PORT = 4780;

        // Studio Theme Colors (matches CloudPC-Host.exe 1:1)
        private readonly Color BgDark = Color.FromArgb(10, 14, 23);
        private readonly Color CardBg = Color.FromArgb(18, 24, 38);
        private readonly Color CardBg2 = Color.FromArgb(25, 34, 52);
        private readonly Color AccentBlue = Color.FromArgb(ACCENT_R, ACCENT_G, ACCENT_B);
        private readonly Color AccentGreen = Color.FromArgb(22, 163, 74);
        private readonly Color AccentPurple = Color.FromArgb(124, 58, 237);
        private readonly Color AccentRed = Color.FromArgb(220, 38, 38);
        private readonly Color TextLight = Color.FromArgb(238, 244, 255);
        private readonly Color TextMuted = Color.FromArgb(142, 160, 189);

        // Layout & Navigation
        private Panel pnlContent;
        private Panel[] tabPanels;
        private Button[] navBtns;
        private Label lblTopStatus, lblFooter;

        // Home Tab Controls
        private Label lblTileServer, lblTileDisplay, lblTileViewer, lblHeroTitle, lblHeroDesc;
        private Panel pnlInstallCard;
        private ProgressBar prgInstall;
        private Button btnInstall, btnLaunch, btnPair, btnOpenMoonlightGui, btnWakeVm;
        private Button btnPresetLow, btnPresetSmooth, btnPresetHigh;
        private CheckBox chkAutoLaunch, chkDualMonitor;

        // Mic & Screen Share Controls
        private Label lblShareStatus, lblUsbStatus;
        private Button btnShareScreen, btnUsbPass;

        // File Drop Controls
        private ListBox lstFiles;
        private ProgressBar prgUpload;
        private Button btnSendFile, btnDownloadFile;

        // State
        private string selectedScreenTarget = APP_NAME;
        private Button btnTargetBoth, btnTargetS1, btnTargetS2;
        private string currentPreset = "smooth";
        private volatile bool isSharingScreen = false;
        private bool hasAutoLaunched = false;
        private bool wakeRequested = false;
        private int countdown = 0;
        private System.Windows.Forms.Timer autoTimer;
        private List<string> remoteFileNames = new List<string>();
        private Process moonlightProc = null;

        // Native Resolution Detection via EnumDisplaySettings (accurate even under 125%/150% DPI scaling without breaking WinForms UI!)
        private const int ENUM_CURRENT_SETTINGS = -1;
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
        private struct DEVMODE
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public int dmFields, dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public short dmLogPixels;
            public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }
        [DllImport("user32.dll", CharSet = CharSet.Ansi)]
        private static extern bool EnumDisplaySettings(string lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

        // Global Low-Level Keyboard Hook for Alt + Shift + Tab + " (minimize / restore Cloud PC)
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int VK_TAB = 0x09;
        private const int VK_LSHIFT = 0xA0;
        private const int VK_RSHIFT = 0xA1;
        private const int VK_LMENU = 0xA4;
        private const int VK_RMENU = 0xA5;
        private const int VK_OEM_7 = 0xDE; // ' / " key

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);
        private LowLevelKeyboardProc hookDelegate;
        private IntPtr hookId = IntPtr.Zero;
        private bool kAlt, kShift, kTab, kQuote;
        private DateTime lastToggleAt = DateTime.MinValue;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);
        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private const int SW_MINIMIZE = 6;
        private const int SW_RESTORE = 9;
        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_THICKFRAME = 0x00040000;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint SWP_FRAMECHANGED = 0x0020;

        public ClientForm()
        {
            ServicePointManager.Expect100Continue = false;
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2

            this.Text = FRIENDLY_NAME + " — Studio Client";
            this.Size = new Size(960, 680);
            this.MinimumSize = new Size(900, 620);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgDark;
            this.ForeColor = TextLight;
            this.Font = new Font("Segoe UI", 9.5f);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            this.FormClosing += delegate
            {
                isSharingScreen = false;
                UninstallKeyboardHook();
            };

            BuildUI();
            InstallKeyboardHook();

            autoTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            autoTimer.Tick += AutoTimer_Tick;

            System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 10000 };
            poll.Tick += delegate { RefreshStatusAsync(); };
            poll.Start();

            this.Shown += delegate
            {
                RefreshStatusAsync();
                RefreshFilesAsync();
            };
        }

        private Size GetNativeResolution(bool spanAllMonitors)
        {
            try
            {
                Screen[] screens = Screen.AllScreens;
                if (!spanAllMonitors || screens.Length <= 1)
                {
                    DEVMODE dm = new DEVMODE();
                    dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                    if (EnumDisplaySettings(Screen.PrimaryScreen.DeviceName, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmPelsWidth > 0)
                        return new Size(dm.dmPelsWidth, dm.dmPelsHeight);
                    return Screen.PrimaryScreen.Bounds.Size;
                }
                else
                {
                    int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
                    foreach (Screen sc in screens)
                    {
                        DEVMODE dm = new DEVMODE();
                        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                        if (EnumDisplaySettings(sc.DeviceName, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmPelsWidth > 0)
                        {
                            minX = Math.Min(minX, dm.dmPositionX);
                            minY = Math.Min(minY, dm.dmPositionY);
                            maxX = Math.Max(maxX, dm.dmPositionX + dm.dmPelsWidth);
                            maxY = Math.Max(maxY, dm.dmPositionY + dm.dmPelsHeight);
                        }
                    }
                    if (maxX > minX && maxY > minY) return new Size(maxX - minX, maxY - minY);
                    return SystemInformation.VirtualScreen.Size;
                }
            }
            catch
            {
                return Screen.PrimaryScreen.Bounds.Size;
            }
        }

        private void BuildUI()
        {
            // Top Studio Nav Bar (matches CloudPC-Host.exe)
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = CardBg };
            Label lblBrand = new Label
            {
                Text = "☁  " + FRIENDLY_NAME,
                Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor = TextLight,
                Location = new Point(16, 15),
                AutoSize = true
            };
            topBar.Controls.Add(lblBrand);

            string[] names = new string[] { "☁ Cloud PC", "🎹 FL CO-OP", "🎙 Mic & Screen", "📁 File Drop" };
            navBtns = new Button[names.Length];
            int nx = 250;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                int bw = (i == 2) ? 132 : 112;
                Button b = MakeButton(names[i], nx, 12, bw, 34, i == 0 ? AccentBlue : CardBg2);
                b.Click += delegate { SwitchTab(idx); };
                navBtns[i] = b;
                topBar.Controls.Add(b);
                nx += bw + 6;
            }

            lblTopStatus = new Label
            {
                Text = "● Checking...",
                ForeColor = Color.Gold,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(735, 19),
                Size = new Size(160, 20),
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            Button btnRef = MakeButton("↻", 902, 14, 34, 30, CardBg2);
            btnRef.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRef.Click += delegate { hasAutoLaunched = true; RefreshStatusAsync(); RefreshFilesAsync(); };
            topBar.Controls.Add(lblTopStatus);
            topBar.Controls.Add(btnRef);

            // Bottom Status Bar
            Panel statusBar = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = CardBg };
            lblFooter = new Label
            {
                Text = "●  Ready — Direct low-latency studio link to " + HOST_IP,
                ForeColor = Color.FromArgb(74, 222, 128),
                Location = new Point(14, 7),
                Size = new Size(910, 18),
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
            statusBar.Controls.Add(lblFooter);

            // Tab Container
            pnlContent = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, Padding = new Padding(20) };
            tabPanels = new Panel[4];
            tabPanels[0] = BuildCloudPcTab();
            tabPanels[1] = BuildFlCoopTab();
            tabPanels[2] = BuildMicAndScreenTab();
            tabPanels[3] = BuildFileDropTab();

            for (int i = 0; i < tabPanels.Length; i++)
            {
                tabPanels[i].Dock = DockStyle.Fill;
                tabPanels[i].Visible = (i == 0);
                pnlContent.Controls.Add(tabPanels[i]);
            }

            this.Controls.Add(pnlContent);
            this.Controls.Add(statusBar);
            this.Controls.Add(topBar);
        }

        private void SwitchTab(int idx)
        {
            for (int i = 0; i < tabPanels.Length; i++)
            {
                tabPanels[i].Visible = (i == idx);
                navBtns[i].BackColor = (i == idx) ? AccentBlue : CardBg2;
            }
        }

        private Label MakeStatTile(Panel parent, string caption, string val, int x, int y, int w)
        {
            Panel tile = new Panel { Location = new Point(x, y), Size = new Size(w, 54), BackColor = CardBg2 };
            tile.Controls.Add(new Label { Text = caption, Font = new Font("Segoe UI", 7.2f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(10, 8), AutoSize = true });
            Label lbl = new Label { Text = val, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = TextLight, Location = new Point(10, 26), Size = new Size(w - 16, 20) };
            tile.Controls.Add(lbl);
            parent.Controls.Add(tile);
            return lbl;
        }

        private Panel BuildCloudPcTab()
        {
            Panel p = new Panel { AutoScroll = true };
            int y = 4;

            int monCount = Screen.AllScreens.Length;
            Size natRes = GetNativeResolution(monCount >= 2);

            // 1. Top 4 Telemetry Tiles (matches HostApp)
            Panel strip = new Panel { Location = new Point(4, y), Size = new Size(896, 74), BackColor = CardBg };
            lblTileServer = MakeStatTile(strip, "CLOUD PC SERVER", "Checking...", 12, 10, 210);
            lblTileDisplay = MakeStatTile(strip, "AUTO-DETECTED DISPLAY", string.Format("{0} Screen{1} ({2}x{3})", monCount, monCount == 1 ? "" : "s", natRes.Width, natRes.Height), 232, 10, 216);
            lblTileViewer = MakeStatTile(strip, "CLOUDPC VIEWER", FindMoonlight() != null ? "● Installed & Ready" : "○ Needs 1-Click Setup", 458, 10, 210);
            MakeStatTile(strip, "EXIT / MINIMIZE KEYBIND", "Alt + Shift + Tab + \"", 678, 10, 206);
            p.Controls.Add(strip);
            y += 86;

            // 2. One-Time Viewer Setup Card (separate Y position — NEVER overlaps Hero!)
            pnlInstallCard = new Panel { Location = new Point(4, y), Size = new Size(896, 106), BackColor = Color.FromArgb(35, 28, 14), Visible = (FindMoonlight() == null) };
            pnlInstallCard.Controls.Add(new Label
            {
                Text = "⚡  Step 1 (One-Time Setup): Install CloudPC Viewer — Zero Admin / Zero Account Needed",
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(253, 230, 138),
                Location = new Point(16, 12),
                AutoSize = true
            });
            btnInstall = MakeButton("⬇  Download & Set Up CloudPC Viewer Automatically (~5 sec)", 16, 42, 540, 38, AccentBlue);
            btnInstall.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnInstall.Click += BtnInstall_Click;
            prgInstall = new ProgressBar { Location = new Point(570, 52), Size = new Size(308, 18), Visible = false };
            pnlInstallCard.Controls.Add(btnInstall);
            pnlInstallCard.Controls.Add(prgInstall);
            p.Controls.Add(pnlInstallCard);
            if (pnlInstallCard.Visible) y += 118;

            // 3. Main Cloud PC Launch Deck
            Panel hero = new Panel { Location = new Point(4, y), Size = new Size(896, 198), BackColor = CardBg, Name = "heroDeck" };
            lblHeroTitle = new Label
            {
                Text = "Connecting to " + FRIENDLY_NAME + "...",
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = TextLight,
                Location = new Point(20, 16),
                Size = new Size(600, 30)
            };
            lblHeroDesc = new Label
            {
                Text = WELCOME_SUB + " · Powered by AMD Radeon RX 5600 XT Hardware HEVC.",
                Font = new Font("Segoe UI", 9.5f),
                ForeColor = TextMuted,
                Location = new Point(20, 48),
                Size = new Size(620, 24)
            };

            btnLaunch = MakeButton("▶  Launch Windows 10 Cloud PC", 20, 84, 420, 50, AccentGreen);
            btnLaunch.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            btnLaunch.Enabled = false;
            btnLaunch.Click += delegate { LaunchMoonlight(); };

            btnPair = MakeButton("🔑  1-Click Auto-Pair", 454, 84, 206, 50, AccentBlue);
            btnPair.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnPair.Click += BtnPair_Click;

            btnOpenMoonlightGui = MakeButton("🖥  Viewer Settings", 672, 84, 204, 50, CardBg2);
            btnOpenMoonlightGui.Click += delegate
            {
                string ml = FindMoonlight();
                if (ml != null) Process.Start(ml);
                else MessageBox.Show("Click 'Download & Set Up CloudPC Viewer Automatically' above first!", FRIENDLY_NAME);
            };

            btnWakeVm = MakeButton("⚡ Wake Server", 20, 146, 150, 34, CardBg2);
            btnWakeVm.Click += delegate
            {
                lblFooter.Text = "●  Sending wake signal to host...";
                ThreadPool.QueueUserWorkItem(delegate { HostCall("POST", "/api/vm/start"); Thread.Sleep(1500); RefreshStatusAsync(); });
            };

            chkAutoLaunch = new CheckBox
            {
                Text = "Auto-launch fullscreen when Online",
                Checked = false,
                ForeColor = TextMuted,
                Location = new Point(188, 153),
                AutoSize = true
            };

            chkDualMonitor = new CheckBox
            {
                Text = string.Format("Auto-Stretch to Native Size ({0}x{1})", natRes.Width, natRes.Height),
                Checked = true,
                ForeColor = TextLight,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                Location = new Point(454, 153),
                AutoSize = true
            };
            chkDualMonitor.CheckedChanged += delegate
            {
                Size sz = GetNativeResolution(chkDualMonitor.Checked && Screen.AllScreens.Length >= 2);
                chkDualMonitor.Text = string.Format("Auto-Stretch to Native Size ({0}x{1})", sz.Width, sz.Height);
                lblTileDisplay.Text = string.Format("{0}x{1}", sz.Width, sz.Height);
            };

            hero.Controls.AddRange(new Control[] { lblHeroTitle, lblHeroDesc, btnLaunch, btnPair, btnOpenMoonlightGui, btnWakeVm, chkAutoLaunch, chkDualMonitor });
            p.Controls.Add(hero);
            y += 210;

            // 4. Stream Quality & Dual-Monitor Target Card
            Panel qual = new Panel { Location = new Point(4, y), Size = new Size(896, 158), BackColor = CardBg };
            qual.Controls.Add(new Label { Text = "STREAM QUALITY & 2-MONITOR LAYOUT", Font = new Font("Segoe UI", 8.2f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(20, 12), AutoSize = true });
            btnPresetLow = MakeButton("🪶  Low Wi-Fi  (720p · 30 FPS · 8 Mbps)", 20, 36, 276, 44, CardBg2);
            btnPresetSmooth = MakeButton("⚡  Balanced Native  (Auto-Fit · 60 FPS · 20 Mbps)", 310, 36, 276, 44, AccentBlue);
            btnPresetHigh = MakeButton("🚀  Studio Ultra  (Auto-Fit · 60 FPS · 35 Mbps)", 600, 36, 276, 44, CardBg2);
            btnPresetLow.Click += delegate { SetPreset("low"); };
            btnPresetSmooth.Click += delegate { SetPreset("smooth"); };
            btnPresetHigh.Click += delegate { SetPreset("high"); };

            btnTargetBoth = MakeButton("🖥🖥  2-Monitor Mode (Both Screens)", 20, 94, 276, 42, AccentBlue);
            btnTargetS1 = MakeButton("🖥  Screen 1 Only", 310, 94, 276, 42, CardBg2);
            btnTargetS2 = MakeButton("🖥  Screen 2 Only", 600, 94, 276, 42, CardBg2);
            btnTargetBoth.Click += delegate { SetScreenTarget(APP_NAME); };
            btnTargetS1.Click += delegate { SetScreenTarget("Screen 1"); };
            btnTargetS2.Click += delegate { SetScreenTarget("Screen 2"); };

            qual.Controls.AddRange(new Control[] { btnPresetLow, btnPresetSmooth, btnPresetHigh, btnTargetBoth, btnTargetS1, btnTargetS2 });
            p.Controls.Add(qual);

            return p;
        }

        private Panel BuildFlCoopTab()
        {
            Panel p = new Panel { AutoScroll = true };
            Panel card = new Panel { Location = new Point(4, 6), Size = new Size(896, 360), BackColor = CardBg };
            card.Controls.Add(new Label { Text = "🎹  FL CO-OP — Live Dual-Cursor Studio Session", Font = new Font("Segoe UI", 15f, FontStyle.Bold), Location = new Point(20, 18), AutoSize = true });
            card.Controls.Add(new Label
            {
                Text = "Cook beats live together in your friend's FL Studio! Both of your glowing cursors appear in real time at 60 Hz so you can point at mixer tracks, draw Piano Roll notes, and tweak VSTs together.",
                ForeColor = TextMuted,
                Location = new Point(20, 52),
                Size = new Size(850, 42)
            });

            Button btnJoinCoop = MakeButton("🎹  Open Live FL CO-OP Studio Window", 20, 110, 420, 52, AccentPurple);
            btnJoinCoop.Font = new Font("Segoe UI", 11.5f, FontStyle.Bold);
            btnJoinCoop.Click += BtnFlCoop_Click;
            card.Controls.Add(btnJoinCoop);

            Panel tips = new Panel { Location = new Point(20, 182), Size = new Size(856, 152), BackColor = CardBg2 };
            tips.Controls.Add(new Label { Text = "HOW TO USE FL CO-OP", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(147, 197, 253), Location = new Point(16, 12), AutoSize = true });
            tips.Controls.Add(new Label
            {
                Text = "1. Have your friend open CloudPC-Host.exe -> '🎹 FL CO-OP' tab -> click 'Start Live FL CO-OP Session'.\n" +
                       "2. Click 'Open Live FL CO-OP Studio Window' above.\n" +
                       "3. Move your mouse inside the window to move your glowing purple 'Friend' cursor on their FL Studio screen.\n" +
                       "4. Left-click, right-click, and scroll wheel work directly in the Piano Roll & Channel Rack when Control is ON!",
                ForeColor = TextLight,
                Location = new Point(16, 38),
                Size = new Size(820, 100)
            });
            card.Controls.Add(tips);
            p.Controls.Add(card);
            return p;
        }

        private Panel BuildMicAndScreenTab()
        {
            Panel p = new Panel { AutoScroll = true };

            // Card 1: Fifine USB Mic & Webcam Passthrough
            Panel usbCard = new Panel { Location = new Point(4, 6), Size = new Size(896, 190), BackColor = CardBg };
            usbCard.Controls.Add(new Label { Text = "🎙  Fifine USB Mic & Webcam Passthrough (Studio Vocals)", Font = new Font("Segoe UI", 13.5f, FontStyle.Bold), Location = new Point(20, 16), AutoSize = true });
            usbCard.Controls.Add(new Label
            {
                Text = "Plug your Fifine USB mic (or webcam / MIDI keyboard) straight into your Cloud PC for recording vocals in FL Studio, BandLab, and Discord.",
                ForeColor = TextMuted,
                Location = new Point(20, 46),
                Size = new Size(850, 26)
            });
            lblUsbStatus = new Label { Text = "● Bridge Standby — Click below to share your USB Mic with your Cloud PC.", ForeColor = Color.FromArgb(253, 230, 138), Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(20, 80), Size = new Size(850, 22) };
            btnUsbPass = MakeButton("🎙  Connect Fifine Mic / Webcam / USB Bridge", 20, 114, 430, 48, AccentBlue);
            btnUsbPass.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            btnUsbPass.Click += BtnUsbPass_Click;
            usbCard.Controls.Add(lblUsbStatus);
            usbCard.Controls.Add(btnUsbPass);
            p.Controls.Add(usbCard);

            // Card 2: Low-Lag Screen Share to Friend
            Panel scrCard = new Panel { Location = new Point(4, 210), Size = new Size(896, 176), BackColor = CardBg };
            scrCard.Controls.Add(new Label { Text = "📡  Low-Lag Screen Share to Friend", Font = new Font("Segoe UI", 13.5f, FontStyle.Bold), Location = new Point(20, 16), AutoSize = true });
            scrCard.Controls.Add(new Label { Text = "Stream your own PC screen directly to your friend's '👁 Watch' tab in CloudPC-Host (<5% CPU, zero Discord compression).", ForeColor = TextMuted, Location = new Point(20, 46), Size = new Size(850, 24) });
            lblShareStatus = new Label { Text = "● Screen Share Off", ForeColor = TextMuted, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(20, 78), Size = new Size(400, 22) };
            btnShareScreen = MakeButton("📡  Start Low-Lag Screen Share", 20, 108, 430, 46, CardBg2);
            btnShareScreen.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            btnShareScreen.Click += BtnShareScreen_Click;
            scrCard.Controls.Add(lblShareStatus);
            scrCard.Controls.Add(btnShareScreen);
            p.Controls.Add(scrCard);

            return p;
        }

        private Panel BuildFileDropTab()
        {
            Panel p = new Panel();
            Panel top = new Panel { Dock = DockStyle.Top, Height = 92, BackColor = CardBg };
            top.Controls.Add(new Label { Text = "📁  Fast File Drop (No Size Limit — Stems, Beats, FLPs, Drum Kits)", Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true });
            top.Controls.Add(new Label { Text = "Drag & drop files into the list below or click Send File. Transfers directly between your PCs with zero file-size caps.", ForeColor = TextMuted, Location = new Point(16, 40), AutoSize = true });

            btnSendFile = MakeButton("📤  Send File", 540, 24, 150, 40, AccentBlue);
            btnSendFile.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnSendFile.Click += BtnSendFile_Click;

            btnDownloadFile = MakeButton("⬇  Download Selected", 700, 24, 180, 40, AccentGreen);
            btnDownloadFile.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnDownloadFile.Click += BtnDownloadFile_Click;

            prgUpload = new ProgressBar { Dock = DockStyle.Bottom, Height = 8, Visible = false };
            top.Controls.AddRange(new Control[] { btnSendFile, btnDownloadFile, prgUpload });

            lstFiles = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = CardBg2,
                ForeColor = TextLight,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10.5f),
                AllowDrop = true
            };
            lstFiles.DragEnter += delegate (object s, DragEventArgs de) { if (de.Data.GetDataPresent(DataFormats.FileDrop)) de.Effect = DragDropEffects.Copy; };
            lstFiles.DragDrop += delegate (object s, DragEventArgs de)
            {
                string[] files = (string[])de.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0) UploadFilePath(files[0]);
            };

            p.Controls.Add(lstFiles);
            p.Controls.Add(top);
            return p;
        }

        private Button MakeButton(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, h),
                BackColor = bg,
                ForeColor = TextLight,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(42, 56, 86);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private void SetPreset(string p)
        {
            currentPreset = p;
            btnPresetLow.BackColor = (p == "low") ? AccentBlue : CardBg2;
            btnPresetSmooth.BackColor = (p == "smooth") ? AccentBlue : CardBg2;
            btnPresetHigh.BackColor = (p == "high") ? AccentBlue : CardBg2;
        }

        private void SetScreenTarget(string target)
        {
            selectedScreenTarget = target;
            btnTargetBoth.BackColor = (target == APP_NAME) ? AccentBlue : CardBg2;
            btnTargetS1.BackColor = (target == "Screen 1") ? AccentBlue : CardBg2;
            btnTargetS2.BackColor = (target == "Screen 2") ? AccentBlue : CardBg2;
        }

        private void UpdateCloudPcCardLayout()
        {
            bool mlInstalled = (FindMoonlight() != null);
            if (pnlInstallCard != null)
            {
                bool changed = (pnlInstallCard.Visible != !mlInstalled);
                pnlInstallCard.Visible = !mlInstalled;
                if (lblTileViewer != null)
                {
                    lblTileViewer.Text = mlInstalled ? "● Installed & Ready" : "○ Needs 1-Click Setup";
                    lblTileViewer.ForeColor = mlInstalled ? Color.FromArgb(74, 222, 128) : Color.FromArgb(253, 230, 138);
                }
                if (changed && tabPanels != null && tabPanels[0] != null)
                {
                    int hy = pnlInstallCard.Visible ? (90 + 118) : 90;
                    foreach (Control c in tabPanels[0].Controls)
                    {
                        if (c.Name == "heroDeck") c.Location = new Point(4, hy);
                        else if (c != pnlInstallCard && c.Height == 158) c.Location = new Point(4, hy + 210);
                    }
                }
            }
        }

        private void RefreshStatusAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ml = (FindMoonlight() != null);
                bool vmUp = IsPortOpen(HOST_IP, 47984);
                bool hostUp = vmUp || IsPortOpen(HOST_IP, HOST_API_PORT);
                if (!vmUp && hostUp && !wakeRequested)
                {
                    wakeRequested = true;
                    HostCall("POST", "/api/vm/start");
                }
                this.BeginInvoke((Action)delegate
                {
                    UpdateCloudPcCardLayout();

                    if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING"))
                    {
                        lblTopStatus.Text = "● IP Not Set";
                        lblTopStatus.ForeColor = AccentRed;
                        lblTileServer.Text = "○ No IP Configured";
                        lblHeroTitle.Text = "Waiting for Host IP";
                        btnLaunch.Enabled = false;
                        return;
                    }

                    if (vmUp)
                    {
                        lblTopStatus.Text = "● Cloud PC Online";
                        lblTopStatus.ForeColor = Color.FromArgb(74, 222, 128);
                        lblTileServer.Text = "● ONLINE (" + HOST_IP + ")";
                        lblTileServer.ForeColor = Color.FromArgb(74, 222, 128);
                        btnLaunch.Enabled = ml;
                        lblHeroTitle.Text = ml ? FRIENDLY_NAME + " is Online & Ready!" : "Almost Ready — Click 'Download & Set Up CloudPC Viewer' Above!";
                        lblHeroDesc.Text = ml
                            ? "First time connecting? Click '🔑 1-Click Auto-Pair' once, then click '▶ Launch Windows 10 Cloud PC'."
                            : "Takes ~5 seconds with zero admin rights or account required.";

                        if (chkAutoLaunch.Checked && !hasAutoLaunched && ml)
                        {
                            hasAutoLaunched = true;
                            countdown = 2;
                            autoTimer.Start();
                        }
                    }
                    else if (hostUp)
                    {
                        lblTopStatus.Text = "● Waking VM...";
                        lblTopStatus.ForeColor = Color.Gold;
                        lblTileServer.Text = "● Waking Up...";
                        lblTileServer.ForeColor = Color.Gold;
                        btnLaunch.Enabled = false;
                        lblHeroTitle.Text = "Booting Up Your Windows 10 Cloud PC...";
                        lblHeroDesc.Text = "Host server is online — starting your RX 5600 XT VM (~25-40 seconds)...";
                    }
                    else
                    {
                        lblTopStatus.Text = "● Host Offline";
                        lblTopStatus.ForeColor = AccentRed;
                        lblTileServer.Text = "○ Unreachable";
                        lblTileServer.ForeColor = AccentRed;
                        btnLaunch.Enabled = false;
                        lblHeroTitle.Text = "Host Server Unreachable (" + HOST_IP + ")";
                        lblHeroDesc.Text = "Make sure your friend has CloudPC-Host.exe open (and router ports 4780 & 47984-48010 forwarded).";
                    }
                });
            });
        }

        private void AutoTimer_Tick(object sender, EventArgs e)
        {
            countdown--;
            if (countdown <= 0)
            {
                autoTimer.Stop();
                LaunchMoonlight();
            }
            else
            {
                lblHeroTitle.Text = "Launching Windows 10 in " + countdown + "s...";
            }
        }

        private void LaunchMoonlight()
        {
            autoTimer.Stop();
            string ml = FindMoonlight();
            if (ml == null)
            {
                MessageBox.Show("Click 'Download & Set Up CloudPC Viewer Automatically' above first!", FRIENDLY_NAME);
                return;
            }
            bool wantBoth = (selectedScreenTarget == APP_NAME);
            bool spanMulti = (wantBoth && chkDualMonitor != null && chkDualMonitor.Checked && Screen.AllScreens.Length >= 2);
            Size nat = GetNativeResolution(spanMulti);
            int w = Math.Max(1280, (nat.Width / 2) * 2);
            int h = Math.Max(720, (nat.Height / 2) * 2);

            string resFlag = (currentPreset == "low") ? "--resolution 1280x720" : string.Format("--resolution {0}x{1}", w, h);
            int fps = (currentPreset == "low") ? 30 : 60;
            int bitrate = (currentPreset == "low") ? 8000 : ((currentPreset == "high") ? 35000 : 20000);
            string displayFlag = spanMulti ? "--display-mode borderless" : "--display-mode fullscreen";

            string args = string.Format(
                "stream {0} \"{1}\" {2} --fps {3} --bitrate {4} --video-decoder hardware --video-codec HEVC --no-vsync --no-frame-pacing --audio-config stereo {5}",
                HOST_IP, selectedScreenTarget, resFlag, fps, bitrate, displayFlag
            );
            moonlightProc = Process.Start(ml, args);
            try { if (moonlightProc != null) moonlightProc.PriorityClass = ProcessPriorityClass.High; } catch { }
            lblHeroTitle.Text = string.Format("Streaming Live ({0}x{1} @ {2} FPS)", w, h, fps);
            lblFooter.Text = "●  Cloud PC active — Press Alt + Shift + Tab + \" anytime to minimize or bring back.";

            if (spanMulti)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    for (int i = 0; i < 30; i++)
                    {
                        Thread.Sleep(250);
                        IntPtr hwnd = GetMoonlightWindowHandle();
                        if (hwnd != IntPtr.Zero)
                        {
                            SpanWindowAcrossAllMonitors(hwnd);
                            break;
                        }
                    }
                });
            }
        }

        private IntPtr GetMoonlightWindowHandle()
        {
            try
            {
                if (moonlightProc != null && !moonlightProc.HasExited)
                {
                    moonlightProc.Refresh();
                    if (moonlightProc.MainWindowHandle != IntPtr.Zero) return moonlightProc.MainWindowHandle;
                }
                foreach (Process p in Process.GetProcessesByName("Moonlight"))
                {
                    if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
                }
            }
            catch { }
            return IntPtr.Zero;
        }

        private void SpanWindowAcrossAllMonitors(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                Rectangle vs = SystemInformation.VirtualScreen;
                int style = GetWindowLong(hwnd, GWL_STYLE);
                style &= ~(WS_CAPTION | WS_THICKFRAME);
                SetWindowLong(hwnd, GWL_STYLE, style);
                SetWindowPos(hwnd, IntPtr.Zero, vs.Left, vs.Top, vs.Width, vs.Height, SWP_SHOWWINDOW | SWP_FRAMECHANGED);
                SetForegroundWindow(hwnd);
            }
            catch { }
        }

        private void ToggleMoonlightWindow()
        {
            IntPtr hwnd = GetMoonlightWindowHandle();
            if (hwnd == IntPtr.Zero) return;
            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
                if (chkDualMonitor != null && chkDualMonitor.Checked && Screen.AllScreens.Length >= 2)
                    SpanWindowAcrossAllMonitors(hwnd);
                else
                    SetForegroundWindow(hwnd);
            }
            else
            {
                ShowWindow(hwnd, SW_MINIMIZE);
            }
        }

        private void InstallKeyboardHook()
        {
            try
            {
                hookDelegate = KeyboardHookCallback;
                using (Process curProcess = Process.GetCurrentProcess())
                using (ProcessModule curModule = curProcess.MainModule)
                {
                    hookId = SetWindowsHookEx(WH_KEYBOARD_LL, hookDelegate, GetModuleHandle(curModule.ModuleName), 0);
                }
            }
            catch { }
        }

        private void UninstallKeyboardHook()
        {
            if (hookId != IntPtr.Zero)
            {
                try { UnhookWindowsHookEx(hookId); } catch { }
                hookId = IntPtr.Zero;
            }
        }

        private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                int vk = Marshal.ReadInt32(lParam);
                bool down = (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN);
                bool up = (msg == WM_KEYUP || msg == WM_SYSKEYUP);

                if (down || up)
                {
                    if (vk == VK_LMENU || vk == VK_RMENU) kAlt = down;
                    else if (vk == VK_LSHIFT || vk == VK_RSHIFT) kShift = down;
                    else if (vk == VK_TAB) kTab = down;
                    else if (vk == VK_OEM_7) kQuote = down;

                    if (down && kAlt && kShift && kTab && kQuote)
                    {
                        if ((DateTime.Now - lastToggleAt).TotalMilliseconds > 450)
                        {
                            lastToggleAt = DateTime.Now;
                            this.BeginInvoke((Action)delegate { ToggleMoonlightWindow(); });
                        }
                        return (IntPtr)1;
                    }
                }
            }
            return CallNextHookEx(hookId, nCode, wParam, lParam);
        }

        // ZERO-UAC, 100% Portable Moonlight Extractor (extracts MoonlightPortable-x64 into %LocalAppData%\CloudPC-Viewer\)
        private void BtnInstall_Click(object sender, EventArgs e)
        {
            btnInstall.Enabled = false;
            prgInstall.Visible = true;
            prgInstall.Value = 0;
            btnInstall.Text = "Connecting to GitHub...";
            lblFooter.Text = "●  Downloading CloudPC Viewer (Portable x64 — no admin required)...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                    string dlUrl = "https://github.com/moonlight-stream/moonlight-qt/releases/download/v6.2.0/MoonlightPortable-x64-6.2.0.zip";
                    try
                    {
                        using (WebClient apiWc = new WebClient())
                        {
                            apiWc.Headers.Add("User-Agent", "FriendCloudPC");
                            string json = apiWc.DownloadString("https://api.github.com/repos/moonlight-stream/moonlight-qt/releases/latest");
                            Match m = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+MoonlightPortable-x64-[^\"]+\\.zip)\"");
                            if (m.Success) dlUrl = m.Groups[1].Value;
                        }
                    }
                    catch { /* fallback to v6.2.0 direct URL */ }

                    string viewerDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloudPC-Viewer");
                    string zipPath = Path.Combine(Path.GetTempPath(), "MoonlightPortable-x64.zip");
                    if (File.Exists(zipPath)) { try { File.Delete(zipPath); } catch { } }

                    ManualResetEvent dlDone = new ManualResetEvent(false);
                    Exception dlErr = null;
                    int lastPct = -1;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "FriendCloudPC");
                        wc.DownloadProgressChanged += delegate (object s2, DownloadProgressChangedEventArgs ev)
                        {
                            if (ev.ProgressPercentage != lastPct)
                            {
                                lastPct = ev.ProgressPercentage;
                                this.BeginInvoke((Action)delegate
                                {
                                    prgInstall.Value = Math.Min(100, Math.Max(0, lastPct));
                                    btnInstall.Text = "Downloading CloudPC Viewer... " + lastPct + "%";
                                    lblFooter.Text = "●  Downloading Viewer (" + FormatBytes(ev.BytesReceived) + " / " + FormatBytes(ev.TotalBytesToReceive) + ")...";
                                });
                            }
                        };
                        wc.DownloadFileCompleted += delegate (object s2, System.ComponentModel.AsyncCompletedEventArgs ev)
                        {
                            dlErr = ev.Error;
                            dlDone.Set();
                        };
                        wc.DownloadFileAsync(new Uri(dlUrl), zipPath);
                        dlDone.WaitOne();
                    }

                    if (dlErr != null) throw dlErr;
                    if (!File.Exists(zipPath) || new FileInfo(zipPath).Length < 2000000)
                        throw new Exception("Download incomplete. Check internet connection.");

                    this.BeginInvoke((Action)delegate
                    {
                        btnInstall.Text = "Extracting CloudPC Viewer...";
                        lblFooter.Text = "●  Unpacking viewer into AppData (no UAC needed)...";
                    });

                    if (Directory.Exists(viewerDir))
                    {
                        try { Directory.Delete(viewerDir, true); } catch { }
                    }
                    Directory.CreateDirectory(viewerDir);
                    ZipFile.ExtractToDirectory(zipPath, viewerDir);
                    try { File.Delete(zipPath); } catch { }

                    if (FindMoonlight() == null)
                        throw new Exception("Moonlight.exe was not found after extraction.");

                    this.BeginInvoke((Action)delegate
                    {
                        prgInstall.Visible = false;
                        btnInstall.Enabled = true;
                        btnInstall.Text = "✓ Viewer Installed!";
                        lblFooter.Text = "●  ✓ CloudPC Viewer installed! Click '1-Click Auto-Pair' then 'Launch Windows 10 Cloud PC'.";
                        UpdateCloudPcCardLayout();
                        RefreshStatusAsync();
                    });
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate
                    {
                        prgInstall.Visible = false;
                        btnInstall.Enabled = true;
                        btnInstall.Text = "⬇  Retry Download & Setup";
                        lblFooter.Text = "●  Setup error: " + ex.Message;
                        MessageBox.Show("Viewer setup failed:\n" + ex.Message, FRIENDLY_NAME, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
        }

        private void BtnPair_Click(object sender, EventArgs e)
        {
            string ml = FindMoonlight();
            if (ml == null) { MessageBox.Show("Click 'Download & Set Up CloudPC Viewer Automatically' above first!", FRIENDLY_NAME); return; }
            string pin = new Random().Next(1000, 9999).ToString();
            btnPair.Enabled = false;
            btnPair.Text = "Pairing (PIN " + pin + ")...";
            lblFooter.Text = "●  Clearing stale cache & auto-pairing with " + HOST_IP + " (PIN " + pin + ")...";

            // Clear any stale/old CloudPC UUIDs in Moonlight's registry cache so pairing always binds to the live server!
            try { Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Moonlight Game Streaming Project\Moonlight\hosts", false); } catch { }

            Process pairProc = Process.Start(ml, "pair " + HOST_IP + " --pin " + pin);
            ThreadPool.QueueUserWorkItem(delegate
            {
                Thread.Sleep(2500);
                string r = HostCall("POST", "/api/pair?pin=" + pin);
                bool ok = (r != null && r.Contains("\"ok\":true"));
                Thread.Sleep(3500);
                try { if (pairProc != null && !pairProc.HasExited) pairProc.Kill(); } catch { }
                this.BeginInvoke((Action)delegate
                {
                    btnPair.Enabled = true;
                    btnPair.Text = ok ? "✓ Paired!" : "🔑  1-Click Auto-Pair";
                    btnPair.BackColor = ok ? AccentGreen : AccentBlue;
                    lblFooter.Text = ok
                        ? "●  ✓ Paired cleanly! Click '▶ Launch Windows 10 Cloud PC' now."
                        : "●  Auto-pair note: if asked for PIN on host Apollo page, enter PIN " + pin + " (or click Viewer Settings to pair manually).";
                    if (ok) RefreshStatusAsync();
                });
            });
        }

        private static bool IsPortOpen(string ip, int port)
        {
            if (string.IsNullOrEmpty(ip) || ip.StartsWith("PENDING")) return false;
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    IAsyncResult ar = tcp.BeginConnect(ip, port, null, null);
                    if (ar.AsyncWaitHandle.WaitOne(900, false)) { tcp.EndConnect(ar); return true; }
                }
            }
            catch { }
            return false;
        }

        private static string HostCall(string method, string path)
        {
            try
            {
                HttpWebRequest r = (HttpWebRequest)WebRequest.Create("http://" + HOST_IP + ":" + HOST_API_PORT + path);
                r.Method = method;
                r.Headers["X-CloudPC-Token"] = SECRET_TOKEN;
                r.Timeout = 8000;
                if (method == "POST") r.ContentLength = 0;
                using (HttpWebResponse resp = (HttpWebResponse)r.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                    return sr.ReadToEnd();
            }
            catch { return null; }
        }

        private void BtnFlCoop_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING"))
            {
                MessageBox.Show("Host IP is not configured yet.", FRIENDLY_NAME);
                return;
            }
            FlCoopWindow win = new FlCoopWindow(HOST_IP, HOST_API_PORT, SECRET_TOKEN);
            win.Show();
        }

        private void BtnUsbPass_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING"))
            {
                MessageBox.Show("Host IP is not configured yet.", FRIENDLY_NAME);
                return;
            }
            btnUsbPass.Enabled = false;
            lblUsbStatus.Text = "● Downloading & starting VirtualHere USB Mic Bridge...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string usbDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloudPC-USB");
                    Directory.CreateDirectory(usbDir);
                    string exe = Path.Combine(usbDir, "vhusbdwinw64.exe");
                    if (!File.Exists(exe))
                    {
                        using (WebClient wc = new WebClient())
                            wc.DownloadFile("https://www.virtualhere.com/sites/default/files/usbserver/vhusbdwinw64.exe", exe);
                    }
                    File.WriteAllText(Path.Combine(usbDir, "config.ini"), "ReverseClients=" + HOST_IP + ":7575\r\n");

                    ProcessStartInfo psi = new ProcessStartInfo(exe);
                    psi.WorkingDirectory = usbDir;
                    psi.Verb = "runas";
                    psi.UseShellExecute = true;
                    Process.Start(psi);

                    this.BeginInvoke((Action)delegate
                    {
                        btnUsbPass.Enabled = true;
                        btnUsbPass.BackColor = AccentGreen;
                        btnUsbPass.Text = "✓  Fifine Mic & USB Bridge Active";
                        lblUsbStatus.Text = "✓ Bridge active! Inside your Cloud PC, open 'Webcam & USB Devices.exe' -> right-click your Fifine mic -> Use.";
                        lblUsbStatus.ForeColor = Color.FromArgb(74, 222, 128);
                    });
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate
                    {
                        btnUsbPass.Enabled = true;
                        lblUsbStatus.Text = "● USB Bridge error: " + ex.Message;
                        lblUsbStatus.ForeColor = AccentRed;
                    });
                }
            });
        }

        private void BtnShareScreen_Click(object sender, EventArgs e)
        {
            if (isSharingScreen)
            {
                isSharingScreen = false;
                lblShareStatus.Text = "● Screen Share Off";
                lblShareStatus.ForeColor = TextMuted;
                btnShareScreen.Text = "📡  Start Low-Lag Screen Share";
                btnShareScreen.BackColor = CardBg2;
                lblFooter.Text = "●  Screen share stopped.";
                return;
            }
            if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING")) return;
            isSharingScreen = true;
            lblShareStatus.Text = "● LIVE — Streaming your screen to Host";
            lblShareStatus.ForeColor = Color.FromArgb(74, 222, 128);
            btnShareScreen.Text = "■  Stop Screen Share";
            btnShareScreen.BackColor = AccentRed;
            Thread t = new Thread(ScreenPushLoop) { IsBackground = true };
            t.Start();
        }

        private void ScreenPushLoop()
        {
            ImageCodecInfo jpgCodec = GetJpegCodec();
            EncoderParameters encParams = new EncoderParameters(1);
            encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 55L);
            string url = "http://" + HOST_IP + ":" + HOST_API_PORT + "/api/screen-push";

            while (isSharingScreen)
            {
                Stopwatch sw = Stopwatch.StartNew();
                try
                {
                    byte[] jpg = CaptureScreenJpeg(1280, jpgCodec, encParams);
                    if (jpg != null && jpg.Length > 0)
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                        req.Method = "POST";
                        req.ContentType = "image/jpeg";
                        req.Headers["X-CloudPC-Token"] = SECRET_TOKEN;
                        req.Timeout = 2000;
                        req.ContentLength = jpg.Length;
                        using (Stream s = req.GetRequestStream()) s.Write(jpg, 0, jpg.Length);
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                    }
                }
                catch { Thread.Sleep(400); }
                int sleep = 100 - (int)sw.ElapsedMilliseconds;
                Thread.Sleep(sleep > 15 ? sleep : 15);
            }
        }

        private void RefreshFilesAsync()
        {
            if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING")) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://" + HOST_IP + ":" + HOST_API_PORT + "/api/files");
                    req.Headers["X-CloudPC-Token"] = SECRET_TOKEN;
                    req.Timeout = 3000;
                    string json;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                        json = sr.ReadToEnd();

                    List<string> names = new List<string>();
                    List<string> display = new List<string>();
                    foreach (Match m in Regex.Matches(json, "\"name\"\\s*:\\s*\"([^\"]+)\"\\s*,\\s*\"size\"\\s*:\\s*(\\d+)"))
                    {
                        string n = m.Groups[1].Value;
                        long sz = long.Parse(m.Groups[2].Value);
                        names.Add(n);
                        display.Add(n + "   (" + FormatBytes(sz) + ")");
                    }
                    this.BeginInvoke((Action)delegate
                    {
                        remoteFileNames = names;
                        lstFiles.Items.Clear();
                        if (display.Count == 0) lstFiles.Items.Add("(No shared files yet — drag & drop or click Send File!)");
                        else foreach (string d in display) lstFiles.Items.Add(d);
                    });
                }
                catch { }
            });
        }

        private void BtnSendFile_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(HOST_IP) || HOST_IP.StartsWith("PENDING")) return;
            using (OpenFileDialog dlg = new OpenFileDialog { Title = "Select File to Send Fast" })
            {
                if (dlg.ShowDialog() == DialogResult.OK) UploadFilePath(dlg.FileName);
            }
        }

        private void UploadFilePath(string filePath)
        {
            if (!File.Exists(filePath)) return;
            string fileName = Path.GetFileName(filePath);
            long total = new FileInfo(filePath).Length;
            prgUpload.Visible = true;
            prgUpload.Value = 0;
            btnSendFile.Enabled = false;
            lblFooter.Text = "●  Sending " + fileName + "...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string url = "http://" + HOST_IP + ":" + HOST_API_PORT + "/api/files/upload?name=" + Uri.EscapeDataString(fileName);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Method = "POST";
                    req.Headers["X-CloudPC-Token"] = SECRET_TOKEN;
                    req.AllowWriteStreamBuffering = false;
                    req.ContentLength = total;
                    req.Timeout = Timeout.Infinite;
                    req.ReadWriteTimeout = 60000;

                    Stopwatch sw = Stopwatch.StartNew();
                    long sent = 0;
                    byte[] buf = new byte[262144];
                    using (FileStream fs = File.OpenRead(filePath))
                    using (Stream os = req.GetRequestStream())
                    {
                        int n;
                        while ((n = fs.Read(buf, 0, buf.Length)) > 0)
                        {
                            os.Write(buf, 0, n);
                            sent += n;
                            int pct = total > 0 ? (int)((sent * 100) / total) : 100;
                            double mbps = (sent / 1048576.0) / Math.Max(0.1, sw.Elapsed.TotalSeconds);
                            this.BeginInvoke((Action)delegate
                            {
                                prgUpload.Value = Math.Min(100, pct);
                                lblFooter.Text = string.Format("●  Sending {0}: {1}% ({2:0.0} MB/s)", fileName, pct, mbps);
                            });
                        }
                    }
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
                    this.BeginInvoke((Action)delegate
                    {
                        prgUpload.Visible = false;
                        btnSendFile.Enabled = true;
                        lblFooter.Text = "●  ✓ Sent " + fileName + "!";
                        RefreshFilesAsync();
                    });
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate
                    {
                        prgUpload.Visible = false;
                        btnSendFile.Enabled = true;
                        lblFooter.Text = "●  Send failed: " + ex.Message;
                    });
                }
            });
        }

        private void BtnDownloadFile_Click(object sender, EventArgs e)
        {
            int idx = lstFiles.SelectedIndex;
            if (idx < 0 || idx >= remoteFileNames.Count) return;
            string fname = remoteFileNames[idx];
            string dlDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            string dest = Path.Combine(dlDir, fname);
            btnDownloadFile.Enabled = false;
            lblFooter.Text = "●  Downloading " + fname + "...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string url = "http://" + HOST_IP + ":" + HOST_API_PORT + "/api/files/download?name=" + Uri.EscapeDataString(fname);
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                    req.Headers["X-CloudPC-Token"] = SECRET_TOKEN;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (Stream ins = resp.GetResponseStream())
                    using (FileStream fs = File.Create(dest))
                    {
                        byte[] buf = new byte[262144];
                        int n;
                        while ((n = ins.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                    }
                    this.BeginInvoke((Action)delegate
                    {
                        btnDownloadFile.Enabled = true;
                        lblFooter.Text = "●  ✓ Saved to Downloads: " + fname;
                        Process.Start("explorer.exe", "/select,\"" + dest + "\"");
                    });
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate
                    {
                        btnDownloadFile.Enabled = true;
                        lblFooter.Text = "●  Download failed: " + ex.Message;
                    });
                }
            });
        }

        private static ImageCodecInfo GetJpegCodec()
        {
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.MimeType == "image/jpeg") return c;
            return null;
        }

        private static byte[] CaptureScreenJpeg(int maxWidth, ImageCodecInfo codec, EncoderParameters encParams)
        {
            try
            {
                Rectangle bounds = Screen.PrimaryScreen.Bounds;
                int targetW = bounds.Width;
                int targetH = bounds.Height;
                if (targetW > maxWidth)
                {
                    double ratio = (double)maxWidth / targetW;
                    targetW = maxWidth;
                    targetH = (int)(targetH * ratio);
                }
                using (Bitmap raw = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(raw))
                {
                    g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                    if (targetW == bounds.Width)
                    {
                        using (MemoryStream ms = new MemoryStream()) { raw.Save(ms, codec, encParams); return ms.ToArray(); }
                    }
                    using (Bitmap scaled = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb))
                    using (Graphics sg = Graphics.FromImage(scaled))
                    {
                        sg.InterpolationMode = InterpolationMode.Low;
                        sg.DrawImage(raw, 0, 0, targetW, targetH);
                        using (MemoryStream ms = new MemoryStream()) { scaled.Save(ms, codec, encParams); return ms.ToArray(); }
                    }
                }
            }
            catch { return null; }
        }

        private static string FindMoonlight()
        {
            string viewerDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CloudPC-Viewer");
            if (Directory.Exists(viewerDir))
            {
                try
                {
                    string[] found = Directory.GetFiles(viewerDir, "Moonlight.exe", SearchOption.AllDirectories);
                    if (found.Length > 0) return found[0];
                }
                catch { }
            }

            string[] paths = new string[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Moonlight Game Streaming\Moonlight.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Moonlight Game Streaming\Moonlight.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Moonlight Game Streaming\Moonlight.exe")
            };
            foreach (string p in paths) if (File.Exists(p)) return p;
            return null;
        }

        private static string FormatBytes(long b)
        {
            if (b < 1024) return b + " B";
            if (b < 1048576) return (b / 1024.0).ToString("0.0") + " KB";
            if (b < 1073741824) return (b / 1048576.0).ToString("0.0") + " MB";
            return (b / 1073741824.0).ToString("0.00") + " GB";
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ClientForm());
        }
    }

    // Live Cloud FL Studio Window: 48kHz Stereo Audio + 60Hz Dual Cursors + Mouse & Keyboard Control!
    public class FlCoopWindow : Form
    {
        private readonly string hostIp;
        private readonly int apiPort;
        private readonly string token;
        private volatile bool running = true;
        private volatile bool audioMuted = false;
        private UdpClient udp;
        private Image latestFrame;
        private float hostCurX = -1f, hostCurY = -1f;
        private DateTime lastMoveSent = DateTime.MinValue;
        private WaveOutRingPlayer audioOut;

        public FlCoopWindow(string ip, int port, string tok)
        {
            hostIp = ip; apiPort = port; token = tok;
            this.Text = "🎹 Cloud FL Studio — Live Audio + Cursors + Keys (Press F9 to Mute/Unmute Audio)";
            this.Size = new Size(1280, 760);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.Black;
            this.DoubleBuffered = true;
            this.KeyPreview = true;

            udp = new UdpClient();
            audioOut = new WaveOutRingPlayer();
            audioOut.Start();

            this.FormClosing += delegate
            {
                running = false;
                try { udp.Close(); } catch { }
                try { audioOut.Dispose(); } catch { }
            };

            this.MouseMove += delegate (object s, MouseEventArgs e)
            {
                if ((DateTime.Now - lastMoveSent).TotalMilliseconds < 15) return;
                lastMoveSent = DateTime.Now;
                SendCoopInput("M", e.X, e.Y, 0);
            };
            this.MouseDown += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) SendCoopInput("LD", e.X, e.Y, 0);
                else if (e.Button == MouseButtons.Right) SendCoopInput("RD", e.X, e.Y, 0);
            };
            this.MouseUp += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) SendCoopInput("LU", e.X, e.Y, 0);
                else if (e.Button == MouseButtons.Right) SendCoopInput("RU", e.X, e.Y, 0);
            };
            this.MouseWheel += delegate (object s, MouseEventArgs e) { SendCoopInput("W", e.X, e.Y, e.Delta); };

            this.KeyDown += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F9)
                {
                    audioMuted = !audioMuted;
                    this.Text = audioMuted
                        ? "🎹 Cloud FL Studio — [AUDIO MUTED — Press F9 to Unmute]"
                        : "🎹 Cloud FL Studio — Live Audio + Cursors + Keys (Press F9 to Mute/Unmute Audio)";
                    e.Handled = true;
                    return;
                }
                SendCoopKey("KD", (int)e.KeyCode);
                e.Handled = true;
                e.SuppressKeyPress = true;
            };
            this.KeyUp += delegate (object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F9) return;
                SendCoopKey("KU", (int)e.KeyCode);
                e.Handled = true;
            };

            // Send immediate HELLO so Host starts streaming 48kHz stereo studio audio & cursor right away
            SendCoopRaw(token + "|HELLO|0|0|0");

            Thread rx = new Thread((ThreadStart)delegate
            {
                IPEndPoint ep = new IPEndPoint(IPAddress.Any, 0);
                while (running)
                {
                    try
                    {
                        byte[] d = udp.Receive(ref ep);
                        // 48kHz 16-bit Stereo PCM audio packet prefixed with "AU"
                        if (d.Length > 2 && d[0] == (byte)'A' && d[1] == (byte)'U')
                        {
                            if (!audioMuted) audioOut.WritePcm(d, 2, d.Length - 2);
                            continue;
                        }
                        string[] p = Encoding.ASCII.GetString(d).Split('|');
                        if (p.Length >= 3 && p[0] == "HC")
                        {
                            float hx, hy;
                            if (float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hx) &&
                                float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out hy))
                            {
                                hostCurX = hx; hostCurY = hy;
                                this.BeginInvoke((Action)delegate { this.Invalidate(); });
                            }
                        }
                    }
                    catch { if (!running) break; Thread.Sleep(20); }
                }
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            rx.Start();

            Thread vid = new Thread((ThreadStart)delegate
            {
                string url = "http://" + hostIp + ":" + apiPort + "/api/coop-frame";
                while (running)
                {
                    try
                    {
                        HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                        req.Headers["X-CloudPC-Token"] = token;
                        req.Timeout = 2000;
                        using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                        {
                            if ((int)resp.StatusCode == 200)
                            {
                                using (MemoryStream ms = new MemoryStream())
                                {
                                    resp.GetResponseStream().CopyTo(ms);
                                    Image img = Image.FromStream(new MemoryStream(ms.ToArray()));
                                    this.BeginInvoke((Action)delegate
                                    {
                                        Image old = latestFrame;
                                        latestFrame = img;
                                        if (old != null) old.Dispose();
                                        this.Invalidate();
                                    });
                                }
                            }
                            else Thread.Sleep(300);
                        }
                    }
                    catch { Thread.Sleep(300); }
                    Thread.Sleep(35); // ~25-28 FPS crisp studio video
                }
            }) { IsBackground = true };
            vid.Start();
        }

        private void SendCoopRaw(string msg)
        {
            try { byte[] b = Encoding.ASCII.GetBytes(msg); udp.Send(b, b.Length, hostIp, 4783); } catch { }
        }

        private void SendCoopKey(string type, int vk)
        {
            SendCoopRaw(token + "|" + type + "|" + vk + "|0|0");
        }

        private void SendCoopInput(string type, int x, int y, int extra)
        {
            float nx = (float)x / Math.Max(1, this.ClientSize.Width);
            float ny = (float)y / Math.Max(1, this.ClientSize.Height);
            SendCoopRaw(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}|{1}|{2:0.0000}|{3:0.0000}|{4}", token, type, nx, ny, extra));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            if (latestFrame != null)
            {
                g.DrawImage(latestFrame, 0, 0, this.ClientSize.Width, this.ClientSize.Height);
            }
            else
            {
                using (Font f = new Font("Segoe UI", 14f, FontStyle.Bold))
                using (SolidBrush br = new SolidBrush(Color.White))
                    g.DrawString("Waiting for Host to click 'Start Live FL CO-OP Session'...", f, br, 40, 40);
            }

            if (hostCurX >= 0 && hostCurY >= 0)
            {
                int px = (int)(hostCurX * this.ClientSize.Width);
                int py = (int)(hostCurY * this.ClientSize.Height);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Point[] arrow = new Point[] {
                    new Point(px, py), new Point(px, py + 22), new Point(px + 6, py + 17),
                    new Point(px + 11, py + 25), new Point(px + 15, py + 23), new Point(px + 10, py + 15), new Point(px + 17, py + 15)
                };
                using (SolidBrush br = new SolidBrush(Color.FromArgb(79, 140, 255)))
                using (Pen pen = new Pen(Color.White, 2f))
                {
                    g.FillPolygon(br, arrow);
                    g.DrawPolygon(pen, arrow);
                }
                using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                using (SolidBrush pill = new SolidBrush(Color.FromArgb(37, 99, 235)))
                using (SolidBrush txt = new SolidBrush(Color.White))
                {
                    g.FillRectangle(pill, px + 18, py + 18, 48, 20);
                    g.DrawString("Host", f, txt, px + 23, py + 20);
                }
            }
        }
    }

    // Zero-dependency 48kHz 16-bit Stereo low-latency PCM player via Windows winmm.dll
    internal class WaveOutRingPlayer : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag, nChannels;
            public uint nSamplesPerSec, nAvgBytesPerSec;
            public ushort nBlockAlign, wBitsPerSample, cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength, dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags, dwLoops;
            public IntPtr lpNext, reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hWaveOut, int uDeviceID, ref WAVEFORMATEX lpFormat, IntPtr dwCallback, IntPtr dwInstance, int dwFlags);
        [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, int uSize);
        [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hWaveOut);
        [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hWaveOut);

        private const int SLOTS = 24;
        private const int SLOT_BYTES = 1280;
        private IntPtr hWave = IntPtr.Zero;
        private IntPtr[] hdrPtrs = new IntPtr[SLOTS];
        private IntPtr[] dataPtrs = new IntPtr[SLOTS];
        private int nextSlot = 0;
        private int hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        private readonly object sync = new object();

        public void Start()
        {
            WAVEFORMATEX fmt = new WAVEFORMATEX
            {
                wFormatTag = 1, nChannels = 2, nSamplesPerSec = 48000,
                wBitsPerSample = 16, nBlockAlign = 4, nAvgBytesPerSec = 192000, cbSize = 0
            };
            if (waveOutOpen(out hWave, -1, ref fmt, IntPtr.Zero, IntPtr.Zero, 0) != 0) { hWave = IntPtr.Zero; return; }
            for (int i = 0; i < SLOTS; i++)
            {
                dataPtrs[i] = Marshal.AllocHGlobal(SLOT_BYTES);
                hdrPtrs[i] = Marshal.AllocHGlobal(hdrSize);
                WAVEHDR h = new WAVEHDR { lpData = dataPtrs[i], dwBufferLength = SLOT_BYTES };
                Marshal.StructureToPtr(h, hdrPtrs[i], false);
                waveOutPrepareHeader(hWave, hdrPtrs[i], hdrSize);
            }
        }

        public void WritePcm(byte[] buf, int offset, int count)
        {
            lock (sync)
            {
                if (hWave == IntPtr.Zero || count <= 0) return;
                int len = Math.Min(count, SLOT_BYTES);
                int idx = nextSlot;
                nextSlot = (nextSlot + 1) % SLOTS;
                WAVEHDR h = (WAVEHDR)Marshal.PtrToStructure(hdrPtrs[idx], typeof(WAVEHDR));
                // Skip if slot is still playing in queue (prevents audio glitches on burst)
                if ((h.dwFlags & 0x10) != 0) return; // WHDR_INQUEUE
                Marshal.Copy(buf, offset, dataPtrs[idx], len);
                h.dwBufferLength = (uint)len;
                Marshal.StructureToPtr(h, hdrPtrs[idx], false);
                waveOutWrite(hWave, hdrPtrs[idx], hdrSize);
            }
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (hWave == IntPtr.Zero) return;
                try { waveOutReset(hWave); } catch { }
                for (int i = 0; i < SLOTS; i++)
                {
                    if (hdrPtrs[i] != IntPtr.Zero)
                    {
                        try { waveOutUnprepareHeader(hWave, hdrPtrs[i], hdrSize); } catch { }
                        Marshal.FreeHGlobal(hdrPtrs[i]);
                        hdrPtrs[i] = IntPtr.Zero;
                    }
                    if (dataPtrs[i] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(dataPtrs[i]);
                        dataPtrs[i] = IntPtr.Zero;
                    }
                }
                try { waveOutClose(hWave); } catch { }
                hWave = IntPtr.Zero;
            }
        }
    }
}
