// Copyright (c) 2026 funstryy. All Rights Reserved. Proprietary License (see LICENSE) - Personal use only; no reproduction, modification, or redistribution without written permission.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace CloudPCHost
{
    public class HostForm : Form
    {
        private readonly string BaseDir;
        private readonly string ScriptsDir;
        private readonly string SharedDir;
        private readonly string ConfigFile;

        private string secretToken = "";
        private string savedHostIp = "";
        private string savedFriendlyName = "My Cloud PC";
        private string detectedPublicIp = "";
        private string detectedLanIp = "";
        private bool hyperVRunning = false;
        private string activeVmName = "";
        private string activeVmState = "";
        private string activeVmIp = "";
        private bool activeVmGpu = false;
        private bool relayActive = false;
        private string relayTargetIp = "";

        // Built-in servers (pure C#, ZERO Node.js, ZERO browser!)
        private TcpListener apiListener;
        private UdpClient coopUdpServer;
        private List<TcpListener> relayTcpListeners = new List<TcpListener>();
        private List<UdpClient> relayUdpClients = new List<UdpClient>();
        private volatile bool shuttingDown = false;

        // FL CO-OP Live Multi-Cursor, Studio Audio & FL-Only Sandbox State
        private volatile bool coopActive = false;
        private volatile bool coopAllowControl = true;
        private volatile bool coopShowOverlay = true;
        private volatile bool coopFlOnlyLock = true;
        private volatile bool coopStreamAudio = true;
        private float friendNormX = -1f, friendNormY = -1f;
        private DateTime friendCursorSeenAt = DateTime.MinValue;
        private IPEndPoint friendUdpEndpoint = null;
        private CursorOverlayForm cursorOverlay = null;
        private System.Windows.Forms.Timer hostCursorTimer;
        private Thread coopAudioThread = null;
        private Label lblCoopStatus, lblCoopFlDetected, lblSyncStatus;
        private Button btnCoopToggle, btnCoopControl, btnCoopOverlay, btnCoopFlLock, btnCoopAudio, btnAutoSyncVocals;
        private volatile bool autoSyncVocals = true;
        private FileSystemWatcher vocalWatcher = null;
        private FileSystemWatcher coopIncomingWatcher = null;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);
        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(POINT pt);
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint KEYEVENTF_KEYUP = 0x0002;

        // Dark Theme Colors
        private readonly Color BgDark = Color.FromArgb(10, 14, 23);
        private readonly Color CardBg = Color.FromArgb(18, 24, 38);
        private readonly Color CardBg2 = Color.FromArgb(25, 34, 52);
        private readonly Color AccentBlue = Color.FromArgb(79, 140, 255);
        private readonly Color AccentGreen = Color.FromArgb(22, 163, 74);
        private readonly Color AccentRed = Color.FromArgb(220, 38, 38);
        private readonly Color TextLight = Color.FromArgb(238, 244, 255);
        private readonly Color TextMuted = Color.FromArgb(142, 160, 189);

        // UI Controls
        private Panel pnlContent;
        private Panel[] tabPanels;
        private Button[] navBtns;
        private Label lblHwPill, lblStatus, lblVmTitle, lblVmSub, lblVmSpecs, lblRelayStatus, lblWatchStatus;
        private Label lblEngHv, lblEngGpu, lblEngDisk, lblEngNet, lblHvProgress;
        private ProgressBar prgHvInstall, prgVmCpu, prgVmRam;
        private Button btnStep1, btnRestartPc, btnVmPower, btnVmRestart, btnVmConsole, btnVmSyncGpu, btnVmSaveClean, btnVmFullReset, btnVmDelete;
        private TextBox txtIsoPath, txtVmName, txtStorageDir, txtHostIp, txtFriendlyName, txtWelcomeSub, txtGuestCmd, txtLog;
        private Button btnPresetBal, btnPresetMax, btnPresetLight, btnTestBuiltApp;
        private Label lblPrevTitle, lblPrevSub, lblPrevIp, lblBuildStage;
        private Button btnPrevLaunch;
        private ProgressBar prgBuild;
        private Color selectedAccent = Color.FromArgb(79, 140, 255);
        private string lastBuiltExePath = "";
        private int selRam = 12, selCpu = 6, selDisk = 200, selGpu = 50;
        private PictureBox picWatch;
        private ListBox lstFiles;
        private Panel pnlLogDrawer;
        private Button btnToggleLog;
        private Form fullscreenForm = null;
        private PictureBox fullscreenPic = null;

        public HostForm()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            BaseDir = AppDomain.CurrentDomain.BaseDirectory;
            ScriptsDir = Path.Combine(BaseDir, "scripts");
            SharedDir = Directory.Exists(@"D:\") ? @"D:\CloudPC-SharedFiles" : Path.Combine(BaseDir, "shared-files");
            ConfigFile = Path.Combine(BaseDir, "client-config.json");
            try { Directory.CreateDirectory(SharedDir); } catch { }

            LoadConfig();

            this.Text = "CloudPC Host — Personal Cloud Gaming & FL Studio Server";
            this.Size = new Size(1020, 740);
            this.MinimumSize = new Size(940, 660);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgDark;
            this.ForeColor = TextLight;
            this.Font = new Font("Segoe UI", 9.5f);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            this.FormClosing += delegate
            {
                shuttingDown = true;
                coopActive = false;
                StopRelayBridge();
                try { if (coopUdpServer != null) coopUdpServer.Close(); } catch { }
                try { if (cursorOverlay != null && !cursorOverlay.IsDisposed) cursorOverlay.Close(); } catch { }
                try { if (apiListener != null) apiListener.Stop(); } catch { }
            };

            BuildUI();
            StartBuiltInApiServer();
            StartCoopUdpServer();
            OpenHostFirewallAsync();

            this.Shown += delegate
            {
                RefreshSystemAsync();
                RefreshFileList();
            };

            System.Windows.Forms.Timer poll = new System.Windows.Forms.Timer { Interval = 12000 };
            poll.Tick += delegate { RefreshSystemAsync(); };
            poll.Start();
        }

        private void BuildUI()
        {
            // Top Nav Bar
            Panel topBar = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = CardBg };
            Label lblBrand = new Label
            {
                Text = "☁  CloudPC Host",
                Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                ForeColor = TextLight,
                Location = new Point(16, 15),
                AutoSize = true
            };
            topBar.Controls.Add(lblBrand);

            string[] names = new string[] { "Home", "Create PC", "🎹 FL CO-OP", "👁 Watch", "📁 Files", "Friend's App" };
            navBtns = new Button[names.Length];
            int nx = 195;
            for (int i = 0; i < names.Length; i++)
            {
                int idx = i;
                int bw = (i == 2) ? 104 : ((i == 5) ? 100 : 84);
                Button b = MakeButton(names[i], nx, 12, bw, 34, i == 0 ? AccentBlue : CardBg2);
                b.Click += delegate { SwitchTab(idx); };
                navBtns[i] = b;
                topBar.Controls.Add(b);
                nx += b.Width + 5;
            }

            lblHwPill = new Label
            {
                Text = "Checking PC...",
                ForeColor = TextMuted,
                Font = new Font("Segoe UI", 8.5f),
                Location = new Point(770, 20),
                Size = new Size(190, 20),
                TextAlign = ContentAlignment.MiddleRight,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            Button btnRef = MakeButton("↻", 964, 14, 32, 30, CardBg2);
            btnRef.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRef.Click += delegate { RefreshSystemAsync(); RefreshFileList(); };
            topBar.Controls.Add(lblHwPill);
            topBar.Controls.Add(btnRef);

            // Bottom Status Bar + Collapsible Log Drawer
            Panel statusBar = new Panel { Dock = DockStyle.Bottom, Height = 32, BackColor = CardBg };
            lblStatus = new Label { Text = "●  Ready — Self-hosted server active on port 4780", ForeColor = Color.FromArgb(74, 222, 128), Location = new Point(14, 7), AutoSize = true, Font = new Font("Segoe UI", 8.5f, FontStyle.Bold) };
            btnToggleLog = MakeButton("Show Log ▲", 890, 4, 100, 24, CardBg2);
            btnToggleLog.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnToggleLog.Click += delegate
            {
                pnlLogDrawer.Visible = !pnlLogDrawer.Visible;
                btnToggleLog.Text = pnlLogDrawer.Visible ? "Hide Log ▼" : "Show Log ▲";
            };
            statusBar.Controls.Add(lblStatus);
            statusBar.Controls.Add(btnToggleLog);

            pnlLogDrawer = new Panel { Dock = DockStyle.Bottom, Height = 150, BackColor = Color.FromArgb(6, 8, 12), Visible = false };
            txtLog = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = Color.FromArgb(6, 8, 12),
                ForeColor = Color.FromArgb(180, 205, 235),
                BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 9f)
            };
            pnlLogDrawer.Controls.Add(txtLog);

            // Main Content Host
            pnlContent = new Panel { Dock = DockStyle.Fill, BackColor = BgDark, Padding = new Padding(20) };
            tabPanels = new Panel[6];
            tabPanels[0] = BuildHomeTab();
            tabPanels[1] = BuildCreateTab();
            tabPanels[2] = BuildFlCoopTab();
            tabPanels[3] = BuildWatchTab();
            tabPanels[4] = BuildFilesTab();
            tabPanels[5] = BuildShareTab();

            for (int i = 0; i < tabPanels.Length; i++)
            {
                tabPanels[i].Dock = DockStyle.Fill;
                tabPanels[i].Visible = (i == 0);
                pnlContent.Controls.Add(tabPanels[i]);
            }

            this.Controls.Add(pnlContent);
            this.Controls.Add(pnlLogDrawer);
            this.Controls.Add(statusBar);
            this.Controls.Add(topBar);
        }

        private Panel BuildHomeTab()
        {
            Panel p = new Panel { AutoScroll = true };
            int y = 6;

            // Live Cloud Server Engine Status Strip (4 glowing telemetry badges)
            Panel engStrip = new Panel { Location = new Point(4, y), Size = new Size(940, 74), BackColor = CardBg };
            lblEngHv = MakeStatTile(engStrip, "HYPER-V ENGINE", "Checking...", 14, 10, 218);
            lblEngGpu = MakeStatTile(engStrip, "GPU PARTITION (GPU-PV)", "AMD RX 5600 XT", 244, 10, 218);
            lblEngDisk = MakeStatTile(engStrip, "VM STORAGE POOL (D:)", "D:\\CloudPC-VMs", 474, 10, 218);
            lblEngNet = MakeStatTile(engStrip, "SELF-HOSTED RELAY", "Port 4780 Active", 704, 10, 222);
            p.Controls.Add(engStrip);

            y += 86;

            // Hyper-V Engine Unlocker & Quick Setup Card
            Panel wiz = new Panel { Location = new Point(4, y), Size = new Size(940, 156), BackColor = CardBg };
            wiz.Controls.Add(new Label { Text = "⚡ Hyper-V Cloud Engine Setup", Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), Location = new Point(16, 12), AutoSize = true });
            wiz.Controls.Add(new Label { Text = "Unlocks hidden Microsoft Hyper-V virtualization on Windows 10 Home so Friend's PC runs invisibly on your RX 5600 XT.", ForeColor = TextMuted, Location = new Point(16, 36), AutoSize = true });

            btnStep1 = MakeButton("⚡  Unlock Hyper-V Engine (Win10 Home)", 16, 66, 290, 40, AccentBlue);
            btnStep1.Click += delegate
            {
                prgHvInstall.Visible = true;
                prgHvInstall.Style = ProgressBarStyle.Marquee;
                lblHvProgress.Text = "Installing 26 official Microsoft Hyper-V packages via DISM... (takes ~1-2 min)";
                lblHvProgress.ForeColor = Color.FromArgb(147, 197, 253);
                RunScriptAsync("Unlock Hyper-V Engine", "enable-hyperv.ps1", "");
            };

            btnRestartPc = MakeButton("↻  Restart PC Now", 316, 66, 156, 40, AccentRed);
            btnRestartPc.Visible = false;
            btnRestartPc.Click += delegate
            {
                if (MessageBox.Show("Restart your PC now to finish activating Hyper-V?", "CloudPC Host", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    Process.Start("shutdown.exe", "/r /t 3");
            };

            Button btnStep2 = MakeButton("➕ Create Cloud PC →", 482, 66, 168, 40, CardBg2);
            btnStep2.Click += delegate { SwitchTab(1); };

            Button btnHvMgr = MakeButton("⚙ Hyper-V Manager", 660, 66, 146, 40, CardBg2);
            btnHvMgr.Click += delegate
            {
                try { Process.Start("virtmgmt.msc"); }
                catch { MessageBox.Show("Hyper-V Manager is available after Step 1 + PC restart!", "CloudPC Host"); }
            };

            Button btnStep4 = MakeButton("🎹 FL CO-OP", 816, 66, 108, 40, CardBg2);
            btnStep4.Click += delegate { SwitchTab(2); };

            prgHvInstall = new ProgressBar { Location = new Point(16, 114), Size = new Size(908, 8), Visible = false };
            lblHvProgress = new Label { Text = "AMD Ryzen 5 3600 SVM Virtualization Detected — Ready to unlock!", ForeColor = Color.FromArgb(253, 230, 138), Location = new Point(16, 126), Size = new Size(908, 20), Font = new Font("Segoe UI", 8.5f) };

            wiz.Controls.AddRange(new Control[] { btnStep1, btnRestartPc, btnStep2, btnHvMgr, btnStep4, prgHvInstall, lblHvProgress });
            p.Controls.Add(wiz);

            y += 168;

            // Cloud PC Control Deck
            Panel vmCard = new Panel { Location = new Point(4, y), Size = new Size(940, 290), BackColor = CardBg };
            lblVmTitle = new Label { Text = "No Cloud PC Created Yet", Font = new Font("Segoe UI", 14.5f, FontStyle.Bold), Location = new Point(20, 16), AutoSize = true };
            lblVmSub = new Label { Text = "Click 'Create Cloud PC' above to spin up Friend's invisible Windows 10 PC on D:.", ForeColor = TextMuted, Location = new Point(20, 46), Size = new Size(620, 22) };
            lblVmSpecs = new Label { Text = "Ready: 200 GB on Local Disk (D:) · RX 5600 XT GPU-PV", ForeColor = Color.FromArgb(147, 197, 253), Location = new Point(20, 72), Size = new Size(620, 22) };

            btnVmPower = MakeButton("▶  Boot Cloud PC (Hidden)", 670, 20, 250, 48, AccentGreen);
            btnVmPower.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            btnVmPower.Enabled = false;
            btnVmPower.Click += delegate
            {
                if (string.IsNullOrEmpty(activeVmName)) return;
                string act = (activeVmState == "Running") ? "stop" : "start";
                RunScriptAsync("VM " + act, "vm-control.ps1", "-VmName \"" + activeVmName + "\" -Action " + act);
            };

            // Live CPU & RAM Telemetry Bars
            vmCard.Controls.Add(new Label { Text = "LIVE VM CPU", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(20, 108), AutoSize = true });
            prgVmCpu = new ProgressBar { Location = new Point(20, 124), Size = new Size(440, 12), Value = 0 };
            vmCard.Controls.Add(new Label { Text = "ALLOCATED RAM", Font = new Font("Segoe UI", 7.5f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(480, 108), AutoSize = true });
            prgVmRam = new ProgressBar { Location = new Point(480, 124), Size = new Size(440, 12), Value = 0 };
            vmCard.Controls.Add(prgVmCpu);
            vmCard.Controls.Add(prgVmRam);

            btnVmConsole = MakeButton("🖥  Peek Screen (1 or 2)", 20, 162, 190, 38, CardBg2);
            btnVmConsole.Enabled = false;
            btnVmConsole.Click += delegate
            {
                if (!string.IsNullOrEmpty(activeVmName))
                    ShowPeekSelector();
            };

            btnVmSyncGpu = MakeButton("🎮  Sync RX 5600 XT Drivers", 220, 162, 230, 38, AccentBlue);
            btnVmSyncGpu.Enabled = false;
            btnVmSyncGpu.Click += delegate
            {
                if (!string.IsNullOrEmpty(activeVmName))
                    RunScriptAsync("Sync GPU Drivers", "sync-gpu-drivers.ps1", "-VmName \"" + activeVmName + "\"");
            };

            btnVmRestart = MakeButton("↻  Reboot VM", 460, 162, 130, 38, CardBg2);
            btnVmRestart.Enabled = false;
            btnVmRestart.Click += delegate
            {
                if (!string.IsNullOrEmpty(activeVmName))
                    RunScriptAsync("Reboot VM", "vm-control.ps1", "-VmName \"" + activeVmName + "\" -Action restart");
            };

            btnVmDelete = MakeButton("✕ Delete PC", 806, 162, 114, 38, AccentRed);
            btnVmDelete.Enabled = false;
            btnVmDelete.Click += delegate
            {
                if (string.IsNullOrEmpty(activeVmName)) return;
                if (MessageBox.Show("Permanently delete '" + activeVmName + "'?", "CloudPC Host", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    RunScriptAsync("Delete VM", "vm-control.ps1", "-VmName \"" + activeVmName + "\" -Action delete");
            };

            Button btnRepairEngine = MakeButton("⚙ Repair Stream Engine", 600, 162, 196, 38, CardBg2);
            btnRepairEngine.Click += delegate
            {
                if (string.IsNullOrEmpty(activeVmName)) return;
                RunScriptAsync("Install / Repair Stream Engine", "install-engine.ps1",
                    "-VmName \"" + activeVmName + "\" -GuestPass \"" + GuestPassword() + "\" -Token \"" + secretToken + "\"");
            };

            btnVmSaveClean = MakeButton("💾  Save Clean Backup", 20, 212, 220, 38, CardBg2);
            btnVmSaveClean.Enabled = false;
            btnVmSaveClean.Click += delegate
            {
                if (string.IsNullOrEmpty(activeVmName)) return;
                if (MessageBox.Show("Save a Clean Backup of '" + activeVmName + "' right now?\n(If it's running, it will briefly shut down cleanly to save, then boot back up.)", "Save Clean Backup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    RunScriptAsync("Save Clean Backup", "vm-reset.ps1", "-VmName \"" + activeVmName + "\" -Action save");
            };

            btnVmFullReset = MakeButton("☢  Full Reset PC (Wipe All Files / Malware)", 250, 212, 340, 38, Color.FromArgb(180, 83, 9));
            btnVmFullReset.Enabled = false;
            btnVmFullReset.Click += delegate
            {
                if (string.IsNullOrEmpty(activeVmName)) return;
                if (MessageBox.Show("FULL RESET '" + activeVmName + "'?\n\nThis will IMMEDIATELY wipe ALL of Friend's files, apps, and any malware, and revert his Cloud PC completely back to the saved Clean Backup!", "Full Reset Cloud PC", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                    RunScriptAsync("Full Reset Cloud PC", "vm-reset.ps1", "-VmName \"" + activeVmName + "\" -Action reset");
            };

            vmCard.Controls.AddRange(new Control[] { lblVmTitle, lblVmSub, lblVmSpecs, btnVmPower, btnVmConsole, btnVmSyncGpu, btnVmRestart, btnRepairEngine, btnVmSaveClean, btnVmFullReset, btnVmDelete });
            p.Controls.Add(vmCard);
            return p;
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

        private Panel BuildCreateTab()
        {
            Panel p = new Panel { AutoScroll = true };
            Panel card = new Panel { Location = new Point(4, 6), Size = new Size(940, 470), BackColor = CardBg };
            card.Controls.Add(new Label { Text = "Create Friend's Invisible Windows 10 PC", Font = new Font("Segoe UI", 14f, FontStyle.Bold), Location = new Point(20, 16), AutoSize = true });
            card.Controls.Add(new Label { Text = "Pre-tuned for your Ryzen 5 3600, 32 GB RAM, RX 5600 XT, and 200 GB from Local Disk (D:).", ForeColor = TextMuted, Location = new Point(20, 44), AutoSize = true });

            card.Controls.Add(new Label { Text = "1. Windows 10 ISO File", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(20, 82), AutoSize = true });
            string defaultIso = File.Exists(@"D:\fuck will\Win10_21H1_English_x64.iso") ? @"D:\fuck will\Win10_21H1_English_x64.iso" : "";
            txtIsoPath = MakeTextBox(defaultIso, 20, 106, 760);
            Button btnBrowse = MakeButton("Browse ISO...", 790, 104, 130, 30, AccentBlue);
            btnBrowse.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog { Filter = "ISO Images (*.iso)|*.iso", InitialDirectory = @"D:\" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) txtIsoPath.Text = dlg.FileName;
                }
            };
            card.Controls.Add(txtIsoPath);
            card.Controls.Add(btnBrowse);

            card.Controls.Add(new Label { Text = "2. Performance Mode", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(20, 152), AutoSize = true });
            btnPresetBal = MakeButton("⚖  Balanced (Recommended)\n12 GB RAM · 6 CPU · 200 GB D: · 50% GPU", 20, 178, 290, 64, AccentBlue);
            btnPresetMax = MakeButton("🚀  Max Power for Friend\n16 GB RAM · 8 CPU · 200 GB D: · 70% GPU", 324, 178, 290, 64, CardBg2);
            btnPresetLight = MakeButton("🪶  Light Mode\n8 GB RAM · 4 CPU · 120 GB D: · 30% GPU", 628, 178, 292, 64, CardBg2);
            btnPresetBal.Click += delegate { SelectMode(12, 6, 200, 50, btnPresetBal); };
            btnPresetMax.Click += delegate { SelectMode(16, 8, 200, 70, btnPresetMax); };
            btnPresetLight.Click += delegate { SelectMode(8, 4, 120, 30, btnPresetLight); };
            card.Controls.AddRange(new Control[] { btnPresetBal, btnPresetMax, btnPresetLight });

            card.Controls.Add(new Label { Text = "3. Cloud PC Name & Storage Folder", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Location = new Point(20, 264), AutoSize = true });
            txtVmName = MakeTextBox("Friend-CloudPC", 20, 288, 430);
            txtStorageDir = MakeTextBox(@"D:\CloudPC-VMs", 470, 288, 450);
            card.Controls.Add(txtVmName);
            card.Controls.Add(txtStorageDir);

            Button btnCreate = MakeButton("⚡  Create My Cloud PC Now", 20, 354, 900, 50, AccentGreen);
            btnCreate.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            btnCreate.Click += delegate
            {
                string iso = txtIsoPath.Text.Trim();
                string name = Regex.Replace(txtVmName.Text.Trim(), "[^A-Za-z0-9_-]", "");
                string dir = txtStorageDir.Text.Trim();
                if (!hyperVRunning)
                {
                    MessageBox.Show("Hyper-V isn't turned on yet!\n\nGo to Home -> click 'Step 1: Enable Hyper-V (Win10 Home)', let it finish, and restart your PC once. Then come back here and click Create!", "Step 1 Required First", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SwitchTab(0);
                    return;
                }
                if (!File.Exists(iso)) { MessageBox.Show("Windows 10 ISO not found:\n" + iso, "CloudPC Host"); return; }
                if (string.IsNullOrEmpty(name)) { MessageBox.Show("Enter a valid PC name.", "CloudPC Host"); return; }
                string args = string.Format("-VmName \"{0}\" -IsoPath \"{1}\" -StorageDir \"{2}\" -RamGB {3} -CpuCount {4} -DiskGB {5} -GpuPercent {6} -GuestPass \"{7}\" -Token \"{8}\"",
                    name, iso, dir, selRam, selCpu, selDisk, selGpu, GuestPassword(), secretToken);
                RunScriptAsync("Build Cloud PC (" + name + ") — fully automatic, ~15 min", "create-vm.ps1", args);
                SwitchTab(0);
            };
            card.Controls.Add(btnCreate);

            p.Controls.Add(card);
            return p;
        }

        private void SelectMode(int ram, int cpu, int disk, int gpu, Button activeBtn)
        {
            selRam = ram; selCpu = cpu; selDisk = disk; selGpu = gpu;
            btnPresetBal.BackColor = (activeBtn == btnPresetBal) ? AccentBlue : CardBg2;
            btnPresetMax.BackColor = (activeBtn == btnPresetMax) ? AccentBlue : CardBg2;
            btnPresetLight.BackColor = (activeBtn == btnPresetLight) ? AccentBlue : CardBg2;
        }

        private Panel BuildFlCoopTab()
        {
            Panel p = new Panel { AutoScroll = true };
            Panel card = new Panel { Location = new Point(4, 6), Size = new Size(940, 440), BackColor = CardBg };

            card.Controls.Add(new Label { Text = "🎹  FL CO-OP — Live Multi-Cursor Studio Session", Font = new Font("Segoe UI", 15f, FontStyle.Bold), Location = new Point(20, 16), AutoSize = true });
            card.Controls.Add(new Label { Text = "Produce beats together live in real FL Studio! See each other's glowing cursors at 60 Hz right on top of FL Studio, point at patterns, or let Friend click & draw notes in your Piano Roll.", ForeColor = TextMuted, Location = new Point(20, 46), Size = new Size(900, 36) });

            lblCoopFlDetected = new Label { Text = "FL Studio Status: Checking...", Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = Color.FromArgb(253, 230, 138), Location = new Point(20, 90), Size = new Size(900, 22) };
            lblCoopStatus = new Label { Text = "● Session Off — Click 'Start FL CO-OP' to share your FL Studio live with Friend.", Font = new Font("Segoe UI", 10f, FontStyle.Bold), ForeColor = TextMuted, Location = new Point(20, 118), Size = new Size(900, 24) };
            card.Controls.Add(lblCoopFlDetected);
            card.Controls.Add(lblCoopStatus);

            btnCoopToggle = MakeButton("▶  Start Live FL CO-OP Session", 20, 158, 300, 48, AccentGreen);
            btnCoopToggle.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            btnCoopToggle.Click += delegate { ToggleFlCoop(); };

            btnCoopControl = MakeButton("🖱  Friend Control: ON (Can Click & Edit)", 334, 158, 290, 48, AccentBlue);
            btnCoopControl.Click += delegate
            {
                coopAllowControl = !coopAllowControl;
                btnCoopControl.Text = coopAllowControl ? "🖱  Friend Control: ON (Can Click & Edit)" : "👆  Pointer Only (Locked — Can't Click)";
                btnCoopControl.BackColor = coopAllowControl ? AccentBlue : CardBg2;
            };

            btnCoopOverlay = MakeButton("✨  Multi-Cursor Overlay: ON", 638, 158, 282, 48, CardBg2);
            btnCoopOverlay.Click += delegate
            {
                coopShowOverlay = !coopShowOverlay;
                btnCoopOverlay.Text = coopShowOverlay ? "✨  Multi-Cursor Overlay: ON" : "✨  Multi-Cursor Overlay: OFF";
                if (cursorOverlay != null && !cursorOverlay.IsDisposed) cursorOverlay.Visible = (coopActive && coopShowOverlay);
            };

            btnCoopFlLock = MakeButton("🔒  FL Studio + Plugins Only: ON", 20, 214, 444, 38, AccentBlue);
            btnCoopFlLock.Click += delegate
            {
                coopFlOnlyLock = !coopFlOnlyLock;
                btnCoopFlLock.Text = coopFlOnlyLock ? "🔒  FL Studio + Plugins Only: ON" : "🌐  Full Desktop Mode (FL + Any App)";
                btnCoopFlLock.BackColor = coopFlOnlyLock ? AccentBlue : CardBg2;
            };

            btnCoopAudio = MakeButton("🔊  Live 48kHz Studio Audio Stream: ON", 476, 214, 444, 38, AccentGreen);
            btnCoopAudio.Click += delegate
            {
                coopStreamAudio = !coopStreamAudio;
                btnCoopAudio.Text = coopStreamAudio ? "🔊  Live 48kHz Studio Audio Stream: ON" : "🔇  Live Studio Audio Stream: MUTED";
                btnCoopAudio.BackColor = coopStreamAudio ? AccentGreen : CardBg2;
            };

            card.Controls.AddRange(new Control[] { btnCoopToggle, btnCoopControl, btnCoopOverlay, btnCoopFlLock, btnCoopAudio });

            Panel infoBox = new Panel { Location = new Point(20, 262), Size = new Size(900, 166), BackColor = CardBg2 };
            infoBox.Controls.Add(new Label { Text = "HOW FL CO-OP WORKS (INSPIRED BY FL CONNECT — ZERO THIRD-PARTY SERVERS)", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), ForeColor = Color.FromArgb(147, 197, 253), Location = new Point(16, 14), AutoSize = true });
            infoBox.Controls.Add(new Label
            {
                Text =
                    "1. Open FL Studio on your PC and click 'Start Live FL CO-OP Session' above.\n" +
                    "2. On Friend's laptop, he clicks '🎹 Join FL CO-OP' inside CloudPC-Client.exe.\n" +
                    "3. You immediately see Friend's glowing purple cursor + 'Friend' nametag floating directly on your FL Studio screen!\n" +
                    "4. Friend sees your live FL Studio + your glowing blue 'Host' cursor moving in real time at 60 Hz.\n" +
                    "5. Leave Control ON so he can place Piano Roll notes & tweak VST knobs, or switch to Pointer Only so he can just point.\n" +
                    "   (Router Port: UDP 4783 for 60 Hz cursors + TCP 4780 for live FL Studio video & .flp stems!)",
                ForeColor = TextLight,
                Font = new Font("Segoe UI", 9.2f),
                Location = new Point(16, 40),
                Size = new Size(868, 134)
            });
            card.Controls.Add(infoBox);
            p.Controls.Add(card);

            // Parallel Studio Co-Op Card (Independent Playheads: Record Vocals While Friend Chops & Aligns!)
            Panel syncCard = new Panel { Location = new Point(4, 458), Size = new Size(940, 152), BackColor = CardBg };
            syncCard.Controls.Add(new Label { Text = "🎙  Parallel Studio Sync (Independent Playheads — Zero Audio Interference)", Font = new Font("Segoe UI", 12.5f, FontStyle.Bold), Location = new Point(20, 14), AutoSize = true });
            syncCard.Controls.Add(new Label { Text = "Record vocals on your FL Studio while Friend chops & aligns them in his FL Studio using all your shared VSTs & presets.", ForeColor = TextMuted, Location = new Point(20, 40), AutoSize = true });

            btnAutoSyncVocals = MakeButton("🎙  Auto-Sync Recorded Vocals: ON", 20, 68, 290, 42, AccentGreen);
            btnAutoSyncVocals.Click += delegate
            {
                autoSyncVocals = !autoSyncVocals;
                btnAutoSyncVocals.Text = autoSyncVocals ? "🎙  Auto-Sync Recorded Vocals: ON" : "🎙  Auto-Sync Recorded Vocals: OFF";
                btnAutoSyncVocals.BackColor = autoSyncVocals ? AccentGreen : CardBg2;
                lblSyncStatus.Text = autoSyncVocals ? "● Watching FL Studio Recorded folder -> S:\\Vocal-Takes" : "○ Auto-sync paused";
            };

            Button btnPushFlp = MakeButton("💾  Push Latest .FLP Project to Friend", 324, 68, 296, 42, AccentBlue);
            btnPushFlp.Click += delegate { PushLatestFlpToCoop(); };

            Button btnOpenCoopDir = MakeButton("📂  Open Shared Co-Op Folder", 634, 68, 286, 42, CardBg2);
            btnOpenCoopDir.Click += delegate { Process.Start("explorer.exe", Path.Combine(SharedDir, "FL-CoOp")); };

            lblSyncStatus = new Label
            {
                Text = "● Live Sync Active — New vocal takes auto-copy to FL-CoOp-Live\\Vocal-Takes in Friend's FL Studio Browser!",
                ForeColor = Color.FromArgb(74, 222, 128),
                Font = new Font("Segoe UI", 8.8f, FontStyle.Bold),
                Location = new Point(20, 118),
                Size = new Size(900, 22)
            };

            syncCard.Controls.AddRange(new Control[] { btnAutoSyncVocals, btnPushFlp, btnOpenCoopDir, lblSyncStatus });
            p.Controls.Add(syncCard);

            StartStudioCoopWatchers();

            hostCursorTimer = new System.Windows.Forms.Timer { Interval = 16 }; // 60 Hz cursor sync
            hostCursorTimer.Tick += HostCursorTimer_Tick;
            return p;
        }

        private void StartStudioCoopWatchers()
        {
            try
            {
                string flRec = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"Image-Line\FL Studio\Audio\Recorded");
                string coopRoot = Path.Combine(SharedDir, "FL-CoOp");
                string takesDir = Path.Combine(coopRoot, "Vocal-Takes");
                string stemsDir = Path.Combine(coopRoot, "Stems");
                Directory.CreateDirectory(takesDir);
                Directory.CreateDirectory(stemsDir);

                if (Directory.Exists(flRec))
                {
                    vocalWatcher = new FileSystemWatcher(flRec, "*.wav")
                    {
                        NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                        EnableRaisingEvents = true
                    };
                    FileSystemEventHandler onTake = delegate (object s, FileSystemEventArgs ev)
                    {
                        if (!autoSyncVocals) return;
                        string src = ev.FullPath;
                        string fname = ev.Name;
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            // Wait briefly for FL Studio to finish flushing the WAV file
                            for (int i = 0; i < 10; i++)
                            {
                                Thread.Sleep(400);
                                try
                                {
                                    using (FileStream fs = File.Open(src, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                                    {
                                        if (fs.Length > 44) break;
                                    }
                                }
                                catch { }
                            }
                            try
                            {
                                File.Copy(src, Path.Combine(takesDir, fname), true);
                                LogDebug("Auto-synced vocal take -> FL-CoOp\\Vocal-Takes\\" + fname);
                                this.BeginInvoke((Action)delegate
                                {
                                    if (lblSyncStatus != null)
                                        lblSyncStatus.Text = "● Synced vocal take to Friend: " + fname + " (" + DateTime.Now.ToShortTimeString() + ")";
                                });
                            }
                            catch { }
                        });
                    };
                    vocalWatcher.Created += onTake;
                    vocalWatcher.Changed += onTake;
                }

                if (Directory.Exists(stemsDir))
                {
                    coopIncomingWatcher = new FileSystemWatcher(stemsDir) { EnableRaisingEvents = true };
                    coopIncomingWatcher.Created += delegate (object s, FileSystemEventArgs ev)
                    {
                        this.BeginInvoke((Action)delegate
                        {
                            if (lblSyncStatus != null)
                                lblSyncStatus.Text = "● Friend dropped new stem in FL-CoOp-Live\\Stems: " + ev.Name + " (" + DateTime.Now.ToShortTimeString() + ")";
                            SetStatus("New Co-Op stem from Friend: " + ev.Name);
                        });
                    };
                }
            }
            catch (Exception ex) { LogDebug("Studio watcher error: " + ex.Message); }
        }

        private void PushLatestFlpToCoop()
        {
            try
            {
                string projDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"Image-Line\FL Studio\Projects");
                string coopProj = Path.Combine(SharedDir, @"FL-CoOp\Projects");
                string backupDir = Path.Combine(SharedDir, @"FL-CoOp\_Backups");
                Directory.CreateDirectory(coopProj);
                Directory.CreateDirectory(backupDir);

                FileInfo latest = null;
                if (Directory.Exists(projDir))
                {
                    foreach (string f in Directory.GetFiles(projDir, "*.flp", SearchOption.TopDirectoryOnly))
                    {
                        FileInfo fi = new FileInfo(f);
                        if (latest == null || fi.LastWriteTime > latest.LastWriteTime) latest = fi;
                    }
                }
                if (latest == null)
                {
                    MessageBox.Show("Save your FL Studio project (.flp) in Documents\\Image-Line\\FL Studio\\Projects first (Ctrl+S), then click Push!", "FL Co-Op");
                    return;
                }
                string stamp = DateTime.Now.ToString("HHmmss");
                string baseName = Path.GetFileNameWithoutExtension(latest.Name);
                string liveDest = Path.Combine(coopProj, latest.Name);
                string bakDest = Path.Combine(backupDir, baseName + "_Host_" + stamp + ".flp");
                File.Copy(latest.FullName, liveDest, true);
                File.Copy(latest.FullName, bakDest, true);
                lblSyncStatus.Text = "● Pushed project to Friend (FL-CoOp-Live\\Projects\\" + latest.Name + ") + saved backup!";
                SetStatus("Pushed " + latest.Name + " to Friend's FL Studio!");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not push .flp: " + ex.Message, "FL Co-Op");
            }
        }

        private bool IsFlStudioWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    string n = p.ProcessName.ToLowerInvariant();
                    return (n == "fl64" || n == "fl" || n == "ilbridge" || n.StartsWith("fl64"));
                }
            }
            catch { return false; }
        }

        private void ToggleFlCoop()
        {
            coopActive = !coopActive;
            if (coopActive)
            {
                btnCoopToggle.Text = "■  Stop FL CO-OP Session";
                btnCoopToggle.BackColor = AccentRed;
                lblCoopStatus.Text = "● LIVE — Cloud FL Studio Active (48kHz Audio + 60Hz Cursors + Keys)!";
                lblCoopStatus.ForeColor = Color.FromArgb(74, 222, 128);
                if (cursorOverlay == null || cursorOverlay.IsDisposed) cursorOverlay = new CursorOverlayForm();
                cursorOverlay.Visible = coopShowOverlay;
                hostCursorTimer.Start();
                coopAudioThread = new Thread(CoopWasapiAudioLoop) { IsBackground = true, Priority = ThreadPriority.Highest };
                coopAudioThread.Start();
            }
            else
            {
                btnCoopToggle.Text = "▶  Start Live FL CO-OP Session";
                btnCoopToggle.BackColor = AccentGreen;
                lblCoopStatus.Text = "● Session Off — Click 'Start FL CO-OP' to share your FL Studio live with Friend.";
                lblCoopStatus.ForeColor = TextMuted;
                hostCursorTimer.Stop();
                if (cursorOverlay != null && !cursorOverlay.IsDisposed) cursorOverlay.Hide();
            }
        }

        private void CoopWasapiAudioLoop()
        {
            try
            {
                var enumerator = (CoopIMMDeviceEnumerator)(new CoopMMDeviceEnumeratorCom());
                CoopIMMDevice dev;
                if (enumerator.GetDefaultAudioEndpoint(0, 0, out dev) != 0 || dev == null) return;
                Guid iidClient = new Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2");
                object oClient;
                if (dev.Activate(ref iidClient, 23, IntPtr.Zero, out oClient) != 0 || oClient == null) return;
                var client = (CoopIAudioClient)oClient;

                CoopWAVEFORMATEX fmt = new CoopWAVEFORMATEX
                {
                    wFormatTag = 1, nChannels = 2, nSamplesPerSec = 48000,
                    wBitsPerSample = 16, nBlockAlign = 4, nAvgBytesPerSec = 192000, cbSize = 0
                };
                IntPtr pFmt = Marshal.AllocHGlobal(Marshal.SizeOf(fmt));
                Marshal.StructureToPtr(fmt, pFmt, false);
                int hr = client.Initialize(0, unchecked((int)0x88020000), 400000, 0, pFmt, IntPtr.Zero);
                Marshal.FreeHGlobal(pFmt);
                if (hr != 0) { LogDebug("FL CO-OP WASAPI init hr=0x" + hr.ToString("X8")); return; }

                Guid iidCap = new Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317");
                object oCap;
                if (client.GetService(ref iidCap, out oCap) != 0 || oCap == null) return;
                var cap = (CoopIAudioCaptureClient)oCap;

                client.Start();
                LogDebug("FL CO-OP 48kHz Stereo WASAPI Loopback started.");
                byte[] pktBuf = new byte[1282];
                pktBuf[0] = (byte)'A';
                pktBuf[1] = (byte)'U';
                byte[] accum = new byte[1280];
                int accumLen = 0;

                while (coopActive && !shuttingDown)
                {
                    uint nextFrames;
                    cap.GetNextPacketSize(out nextFrames);
                    if (nextFrames == 0) { Thread.Sleep(4); continue; }

                    while (nextFrames > 0 && coopActive && !shuttingDown)
                    {
                        IntPtr pData;
                        uint numFrames, flags;
                        ulong devPos, qpcPos;
                        if (cap.GetBuffer(out pData, out numFrames, out flags, out devPos, out qpcPos) != 0) break;
                        int byteCount = (int)(numFrames * 4);
                        if (byteCount > 0 && coopStreamAudio && friendUdpEndpoint != null && coopUdpServer != null && (flags & 0x2) == 0)
                        {
                            byte[] raw = new byte[byteCount];
                            Marshal.Copy(pData, raw, 0, byteCount);
                            int off = 0;
                            while (off < byteCount)
                            {
                                int take = Math.Min(1280 - accumLen, byteCount - off);
                                Buffer.BlockCopy(raw, off, accum, accumLen, take);
                                accumLen += take;
                                off += take;
                                if (accumLen == 1280)
                                {
                                    Buffer.BlockCopy(accum, 0, pktBuf, 2, 1280);
                                    try { coopUdpServer.Send(pktBuf, pktBuf.Length, friendUdpEndpoint); } catch { }
                                    accumLen = 0;
                                }
                            }
                        }
                        cap.ReleaseBuffer(numFrames);
                        cap.GetNextPacketSize(out nextFrames);
                    }
                }
                client.Stop();
            }
            catch (Exception ex) { LogDebug("FL CO-OP audio error: " + ex.Message); }
        }

        private void HostCursorTimer_Tick(object sender, EventArgs e)
        {
            if (!coopActive) return;
            // Send Host's cursor to Friend at 60 Hz over UDP 4783
            if (friendUdpEndpoint != null && coopUdpServer != null)
            {
                try
                {
                    Rectangle b = Screen.PrimaryScreen.Bounds;
                    Point pt = Cursor.Position;
                    float nx = (float)(pt.X - b.Left) / Math.Max(1, b.Width);
                    float ny = (float)(pt.Y - b.Top) / Math.Max(1, b.Height);
                    string msg = string.Format(System.Globalization.CultureInfo.InvariantCulture, "HC|{0:0.0000}|{1:0.0000}", nx, ny);
                    byte[] bytes = Encoding.ASCII.GetBytes(msg);
                    coopUdpServer.Send(bytes, bytes.Length, friendUdpEndpoint);
                }
                catch { }
            }
            // Update Friend's floating cursor overlay on Host's screen
            if (cursorOverlay != null && !cursorOverlay.IsDisposed && coopShowOverlay)
            {
                bool fresh = (DateTime.Now - friendCursorSeenAt).TotalSeconds < 3.0;
                cursorOverlay.UpdateFriendCursor(fresh ? friendNormX : -1f, fresh ? friendNormY : -1f, "Friend");
            }
        }

        private void StartCoopUdpServer()
        {
            Thread t = new Thread((ThreadStart)delegate
            {
                for (int attempt = 1; attempt <= 20 && !shuttingDown; attempt++)
                {
                    try
                    {
                        coopUdpServer = new UdpClient();
                        coopUdpServer.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        coopUdpServer.Client.Bind(new IPEndPoint(IPAddress.Any, 4783));
                        LogDebug("FL CO-OP UDP server listening on 0.0.0.0:4783");
                        break;
                    }
                    catch (Exception ex)
                    {
                        LogDebug("UDP 4783 bind failed: " + ex.Message);
                        Thread.Sleep(500);
                    }
                }
                try
                {
                    IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                    while (!shuttingDown)
                    {
                        byte[] data = coopUdpServer.Receive(ref remote);
                        string txt = Encoding.ASCII.GetString(data);
                        string[] parts = txt.Split('|');
                        if (parts.Length < 4 || parts[0] != secretToken) continue;
                        friendUdpEndpoint = new IPEndPoint(remote.Address, remote.Port);
                        if (!coopActive) continue;

                        string type = parts[1];
                        if (type == "HELLO") continue;

                        if (type == "KD" || type == "KU")
                        {
                            if (coopAllowControl)
                            {
                                if (!coopFlOnlyLock || IsFlStudioWindow(GetForegroundWindow()))
                                {
                                    int vk;
                                    if (int.TryParse(parts[2], out vk) && vk > 0 && vk < 255)
                                        keybd_event((byte)vk, 0, type == "KU" ? KEYEVENTF_KEYUP : 0, UIntPtr.Zero);
                                }
                            }
                            continue;
                        }

                        float nx, ny;
                        if (!float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out nx)) continue;
                        if (!float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out ny)) continue;
                        nx = Math.Max(0f, Math.Min(1f, nx));
                        ny = Math.Max(0f, Math.Min(1f, ny));

                        friendNormX = nx;
                        friendNormY = ny;
                        friendCursorSeenAt = DateTime.Now;

                        if (coopAllowControl && type != "M")
                        {
                            Rectangle b = Screen.PrimaryScreen.Bounds;
                            int sx = b.Left + (int)(nx * b.Width);
                            int sy = b.Top + (int)(ny * b.Height);
                            if (coopFlOnlyLock)
                            {
                                IntPtr targetHwnd = WindowFromPoint(new POINT { X = sx, Y = sy });
                                if (!IsFlStudioWindow(targetHwnd)) continue;
                            }
                            SetCursorPos(sx, sy);
                            if (type == "LD") mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            else if (type == "LU") mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                            else if (type == "RD") mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                            else if (type == "RU") mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                            else if (type == "W" && parts.Length >= 5)
                            {
                                int delta;
                                if (int.TryParse(parts[4], out delta)) mouse_event(MOUSEEVENTF_WHEEL, 0, 0, (uint)delta, UIntPtr.Zero);
                            }
                        }
                    }
                }
                catch { }
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            t.Start();
        }

        private Panel BuildWatchTab()
        {
            Panel p = new Panel();
            Panel top = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = CardBg };
            lblWatchStatus = new Label
            {
                Text = "Waiting for Friend to click 'Start Low-Lag Screen Share' in CloudPC-Client.exe...",
                ForeColor = TextMuted,
                Location = new Point(16, 22),
                Size = new Size(560, 22)
            };
            Button btnFs = MakeButton("⛶  Fullscreen", 590, 14, 140, 36, AccentBlue);
            btnFs.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnFs.Click += delegate { OpenFullscreenWatch(); };

            Button btnVmWin = MakeButton("🖥  Peek Screen (1 / 2)", 740, 14, 180, 36, CardBg2);
            btnVmWin.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnVmWin.Click += delegate
            {
                if (!string.IsNullOrEmpty(activeVmName))
                    ShowPeekSelector();
                else
                    MessageBox.Show("Create My Cloud PC first, or have Friend click 'Start Low-Lag Screen Share' to watch his laptop right now!", "CloudPC Host");
            };
            top.Controls.AddRange(new Control[] { lblWatchStatus, btnFs, btnVmWin });

            picWatch = new PictureBox
            {
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(5, 7, 11),
                SizeMode = PictureBoxSizeMode.Zoom
            };

            p.Controls.Add(picWatch);
            p.Controls.Add(top);
            return p;
        }

        private bool hostMoonlightPaired = false;

        private string FindHostMoonlight()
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
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Moonlight Game Streaming\Moonlight.exe")
            };
            foreach (string p in paths) if (File.Exists(p)) return p;
            return null;
        }

        private void ShowPeekSelector()
        {
            Form dlg = new Form
            {
                Text = "Peek Cloud PC — Choose Monitor",
                Size = new Size(460, 260),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                BackColor = BgDark,
                ForeColor = TextLight,
                Font = new Font("Segoe UI", 9.5f)
            };

            dlg.Controls.Add(new Label
            {
                Text = "Select which Cloud PC screen to open (60 FPS):",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Location = new Point(20, 16),
                AutoSize = true
            });

            Button b1 = MakeButton("🖥  Peek Screen 1", 20, 56, 195, 48, AccentBlue);
            b1.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            b1.Click += delegate { dlg.Close(); LaunchHostPeekStream("Screen 1"); };

            Button b2 = MakeButton("🖥  Peek Screen 2", 228, 56, 195, 48, AccentBlue);
            b2.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            b2.Click += delegate { dlg.Close(); LaunchHostPeekStream("Screen 2"); };

            Button bHv = MakeButton("⚙  Hyper-V Console (BIOS / Login Setup)", 20, 120, 403, 40, CardBg2);
            bHv.Click += delegate
            {
                dlg.Close();
                RunScriptAsync("Open Console", "vm-control.ps1", "-VmName \"" + activeVmName + "\" -Action console");
            };

            Button bPair = MakeButton("🔑  Pair Host Viewer (Click once if first time)", 20, 168, 403, 34, CardBg2);
            bPair.Click += delegate
            {
                string ml = FindHostMoonlight();
                if (ml == null || string.IsNullOrEmpty(activeVmIp)) { MessageBox.Show("Make sure the Cloud PC is Running first.", "CloudPC Host"); return; }
                string pin = new Random().Next(1000, 9999).ToString();
                Process.Start(ml, "pair " + activeVmIp + " --pin " + pin);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(2000);
                    bool ok = SendSunshinePin(pin);
                    hostMoonlightPaired = ok;
                    SetStatus(ok ? "Host Peek Viewer paired with VM!" : "Pair sent (PIN " + pin + ")");
                });
            };

            dlg.Controls.AddRange(new Control[] { b1, b2, bHv, bPair });
            dlg.ShowDialog(this);
        }

        private void LaunchHostPeekStream(string screenTarget)
        {
            string ml = FindHostMoonlight();
            if (ml == null)
            {
                MessageBox.Show("Host viewer not found in %LocalAppData%\\CloudPC-Viewer.", "CloudPC Host");
                return;
            }
            if (string.IsNullOrEmpty(activeVmIp))
            {
                MessageBox.Show("Boot the Cloud PC first so it has an active IP!", "CloudPC Host");
                return;
            }
            string args = string.Format(
                "stream {0} \"{1}\" --resolution 1280x720 --fps 60 --bitrate 15000 --video-decoder hardware --video-codec HEVC --display-mode windowed",
                activeVmIp, screenTarget
            );
            Process.Start(ml, args);
            SetStatus("Opened 60 FPS Peek Window -> " + screenTarget);
        }

        private void OpenFullscreenWatch()
        {
            if (fullscreenForm != null && !fullscreenForm.IsDisposed) { fullscreenForm.Focus(); return; }
            fullscreenForm = new Form
            {
                Text = "Watching Friend's Screen (Press ESC to exit)",
                BackColor = Color.Black,
                FormBorderStyle = FormBorderStyle.None,
                WindowState = FormWindowState.Maximized,
                KeyPreview = true
            };
            fullscreenPic = new PictureBox { Dock = DockStyle.Fill, BackColor = Color.Black, SizeMode = PictureBoxSizeMode.Zoom };
            if (picWatch.Image != null) fullscreenPic.Image = (Image)picWatch.Image.Clone();
            fullscreenForm.KeyDown += delegate(object s, KeyEventArgs ke) { if (ke.KeyCode == Keys.Escape) fullscreenForm.Close(); };
            fullscreenForm.Controls.Add(fullscreenPic);
            fullscreenForm.Show();
        }

        private Panel BuildFilesTab()
        {
            Panel p = new Panel();
            Panel top = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = CardBg };
            top.Controls.Add(new Label { Text = "Fast File Drop (No Size Limit — Beats, FLP Projects, Drum Kits)", Font = new Font("Segoe UI", 12f, FontStyle.Bold), Location = new Point(16, 10), AutoSize = true });
            top.Controls.Add(new Label { Text = "Drag & drop any file below (or click Add File). Saved directly in " + SharedDir, ForeColor = TextMuted, Location = new Point(16, 36), AutoSize = true });

            Button btnAdd = MakeButton("📤  Add File for Friend", 620, 22, 160, 38, AccentBlue);
            btnAdd.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnAdd.Click += delegate
            {
                using (OpenFileDialog dlg = new OpenFileDialog { Multiselect = true, Title = "Pick Files to Share with Friend" })
                {
                    if (dlg.ShowDialog() == DialogResult.OK) CopyFilesToShared(dlg.FileNames);
                }
            };
            Button btnFolder = MakeButton("📂 Open Folder", 790, 22, 130, 38, CardBg2);
            btnFolder.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnFolder.Click += delegate { Process.Start("explorer.exe", SharedDir); };
            top.Controls.AddRange(new Control[] { btnAdd, btnFolder });

            lstFiles = new ListBox
            {
                Dock = DockStyle.Fill,
                BackColor = CardBg2,
                ForeColor = TextLight,
                BorderStyle = BorderStyle.FixedSingle,
                Font = new Font("Segoe UI", 10.5f),
                AllowDrop = true
            };
            lstFiles.DragEnter += delegate(object s, DragEventArgs de) { if (de.Data.GetDataPresent(DataFormats.FileDrop)) de.Effect = DragDropEffects.Copy; };
            lstFiles.DragDrop += delegate(object s, DragEventArgs de)
            {
                string[] files = (string[])de.Data.GetData(DataFormats.FileDrop);
                if (files != null) CopyFilesToShared(files);
            };

            Panel bot = new Panel { Dock = DockStyle.Bottom, Height = 46, BackColor = BgDark };
            Button btnDel = MakeButton("✕  Delete Selected File", 0, 8, 170, 32, AccentRed);
            btnDel.Click += delegate
            {
                if (lstFiles.SelectedIndex < 0) return;
                string item = lstFiles.SelectedItem.ToString();
                int sep = item.LastIndexOf("   (");
                string fname = sep > 0 ? item.Substring(0, sep) : item;
                string full = Path.Combine(SharedDir, fname);
                if (File.Exists(full)) { File.Delete(full); RefreshFileList(); }
            };
            bot.Controls.Add(btnDel);

            p.Controls.Add(lstFiles);
            p.Controls.Add(bot);
            p.Controls.Add(top);
            return p;
        }

        private Panel BuildShareTab()
        {
            Panel p = new Panel { AutoScroll = true };

            // Top Studio Builder Card (Left: Customizer, Right: Live Mini App Preview!)
            Panel studio = new Panel { Location = new Point(4, 6), Size = new Size(940, 344), BackColor = CardBg };
            studio.Controls.Add(new Label { Text = "⚡ Friend's App Builder Studio (Native .exe — Zero Browser)", Font = new Font("Segoe UI", 13.5f, FontStyle.Bold), Location = new Point(18, 12), AutoSize = true });
            studio.Controls.Add(new Label { Text = "Customize his app name, color theme, and IP. Compiles a single native .exe ready to send!", ForeColor = TextMuted, Location = new Point(18, 38), AutoSize = true });

            // Left Column: Customization Controls
            studio.Controls.Add(new Label { Text = "App Name:", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(18, 70), AutoSize = true });
            txtFriendlyName = MakeTextBox(savedFriendlyName, 18, 90, 260);
            txtFriendlyName.TextChanged += delegate { UpdateLivePreview(); };
            studio.Controls.Add(txtFriendlyName);

            studio.Controls.Add(new Label { Text = "Welcome Subtitle:", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(290, 70), AutoSize = true });
            txtWelcomeSub = MakeTextBox("RX 5600 XT Gaming & FL Studio", 290, 90, 280);
            txtWelcomeSub.TextChanged += delegate { UpdateLivePreview(); };
            studio.Controls.Add(txtWelcomeSub);

            studio.Controls.Add(new Label { Text = "Accent Color Theme (Baked Into His .exe):", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(18, 128), AutoSize = true });
            Color[] swatches = new Color[] {
                Color.FromArgb(79, 140, 255),  // Neon Blue
                Color.FromArgb(139, 92, 246),  // Cyber Purple
                Color.FromArgb(34, 197, 94),   // Matrix Green
                Color.FromArgb(239, 68, 68),   // Crimson Red
                Color.FromArgb(249, 115, 22)   // Sunset Orange
            };
            string[] swatchNames = new string[] { "Neon Blue", "Cyber Purple", "Matrix Green", "Crimson", "Sunset" };
            int sx = 18;
            for (int i = 0; i < swatches.Length; i++)
            {
                Color c = swatches[i];
                Button sb = MakeButton(swatchNames[i], sx, 148, 106, 30, c);
                sb.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
                sb.Click += delegate { selectedAccent = c; UpdateLivePreview(); };
                studio.Controls.Add(sb);
                sx += 112;
            }

            studio.Controls.Add(new Label { Text = "Server IP (Public IP for his house, Local IP for your Wi-Fi):", Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(18, 188), AutoSize = true });
            txtHostIp = MakeTextBox(savedHostIp, 18, 208, 280);
            txtHostIp.TextChanged += delegate { UpdateLivePreview(); };
            Button btnUsePub = MakeButton("Public IP", 306, 206, 86, 30, CardBg2);
            btnUsePub.Click += delegate { if (!string.IsNullOrEmpty(detectedPublicIp)) { txtHostIp.Text = detectedPublicIp; SaveConfig(); } };
            Button btnUseLan = MakeButton("Local IP", 398, 206, 82, 30, CardBg2);
            btnUseLan.Click += delegate { if (!string.IsNullOrEmpty(detectedLanIp)) { txtHostIp.Text = detectedLanIp; SaveConfig(); } };
            Button btnSaveIp = MakeButton("Save", 486, 206, 84, 30, AccentBlue);
            btnSaveIp.Click += delegate { SaveConfig(); SetStatus("Saved IP: " + txtHostIp.Text.Trim()); };
            studio.Controls.AddRange(new Control[] { txtHostIp, btnUsePub, btnUseLan, btnSaveIp });

            Button btnBuildClient = MakeButton("⚡  Compile CloudPC-Client.exe", 18, 250, 380, 44, AccentGreen);
            btnBuildClient.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            btnBuildClient.Click += BtnBuildClient_Click;

            btnTestBuiltApp = MakeButton("▶ Test Launch", 408, 250, 162, 44, CardBg2);
            btnTestBuiltApp.Enabled = File.Exists(Path.Combine(BaseDir, "CloudPC-Client.exe"));
            lastBuiltExePath = Path.Combine(BaseDir, "CloudPC-Client.exe");
            btnTestBuiltApp.Click += delegate
            {
                if (File.Exists(lastBuiltExePath)) Process.Start(lastBuiltExePath);
            };
            studio.Controls.Add(btnBuildClient);
            studio.Controls.Add(btnTestBuiltApp);

            prgBuild = new ProgressBar { Location = new Point(18, 302), Size = new Size(552, 10), Visible = false };
            lblBuildStage = new Label { Text = "Ready to compile standalone Windows app (~33 KB).", ForeColor = TextMuted, Font = new Font("Segoe UI", 8.2f), Location = new Point(18, 316), Size = new Size(552, 18) };
            studio.Controls.Add(prgBuild);
            studio.Controls.Add(lblBuildStage);

            // Right Column: Live Mockup Preview of Friend's Actual .exe Window
            Panel previewFrame = new Panel { Location = new Point(594, 16), Size = new Size(328, 312), BackColor = BgDark };
            Panel prevTitleBar = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = CardBg2 };
            prevTitleBar.Controls.Add(new Label { Text = "  ☁  Live App Preview (No Browser)", ForeColor = TextMuted, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Location = new Point(4, 5), AutoSize = true });
            previewFrame.Controls.Add(prevTitleBar);

            lblPrevTitle = new Label { Text = savedFriendlyName, Font = new Font("Segoe UI", 12f, FontStyle.Bold), ForeColor = TextLight, Location = new Point(14, 38), Size = new Size(298, 24) };
            lblPrevSub = new Label { Text = "RX 5600 XT Gaming & FL Studio", Font = new Font("Segoe UI", 8f), ForeColor = TextMuted, Location = new Point(14, 62), Size = new Size(298, 18) };

            Panel prevHero = new Panel { Location = new Point(14, 90), Size = new Size(300, 118), BackColor = CardBg };
            prevHero.Controls.Add(new Label { Text = "● Online — Dual Monitors Ready", ForeColor = Color.FromArgb(74, 222, 128), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Location = new Point(12, 10), AutoSize = true });
            btnPrevLaunch = MakeButton("▶  Open Windows 10 Now", 12, 36, 276, 36, selectedAccent);
            btnPrevLaunch.Enabled = false;
            prevHero.Controls.Add(btnPrevLaunch);
            prevHero.Controls.Add(new Label { Text = "Hotkey: Alt + Shift + Tab + \"", ForeColor = TextMuted, Font = new Font("Segoe UI", 7.8f), Location = new Point(12, 84), AutoSize = true });

            Panel prevFeatures = new Panel { Location = new Point(14, 218), Size = new Size(300, 56), BackColor = CardBg };
            prevFeatures.Controls.Add(new Label { Text = "📡 Low-Lag Screen Share   ·   📁 Fast File Drop", ForeColor = TextLight, Font = new Font("Segoe UI", 8f, FontStyle.Bold), Location = new Point(12, 10), AutoSize = true });
            lblPrevIp = new Label { Text = "Target Server: " + (string.IsNullOrEmpty(savedHostIp) ? "(click Public IP)" : savedHostIp), ForeColor = TextMuted, Font = new Font("Consolas", 8f), Location = new Point(12, 32), Size = new Size(276, 16) };
            prevFeatures.Controls.Add(lblPrevIp);

            previewFrame.Controls.AddRange(new Control[] { lblPrevTitle, lblPrevSub, prevHero, prevFeatures });
            studio.Controls.Add(previewFrame);
            p.Controls.Add(studio);

            // Bottom Card: VM 1-Line Setup + Relay Bridge & Ports
            Panel netCard = new Panel { Location = new Point(4, 362), Size = new Size(940, 178), BackColor = CardBg };
            netCard.Controls.Add(new Label { Text = "Manual Fallback Only (setup now runs automatically from this app):", Font = new Font("Segoe UI", 9f, FontStyle.Bold), Location = new Point(18, 14), AutoSize = true });
            txtGuestCmd = MakeTextBox("irm http://localhost:4780/guest-setup.ps1 | iex", 18, 38, 770);
            txtGuestCmd.ReadOnly = true;
            Button btnCopyCmd = MakeButton("Copy", 798, 36, 122, 30, AccentBlue);
            btnCopyCmd.Click += delegate { Clipboard.SetText(txtGuestCmd.Text); SetStatus("Copied VM setup command!"); };
            netCard.Controls.AddRange(new Control[] { txtGuestCmd, btnCopyCmd });

            lblRelayStatus = new Label
            {
                Text = "Self-Hosted VM Relay Bridge: Standby (starts automatically when Friend's VM boots)",
                ForeColor = Color.FromArgb(253, 230, 138),
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Location = new Point(18, 84),
                Size = new Size(900, 22)
            };
            Label lblPorts = new Label
            {
                Text = "Router Port Forwarding (Do once on your router -> your PC's Local IP):\nTCP: 4780, 7575 (USB/Cam), 47984, 47989, 48010   |   UDP: 47998 - 48010",
                ForeColor = TextMuted,
                Font = new Font("Consolas", 9.5f),
                Location = new Point(18, 114),
                Size = new Size(900, 46)
            };
            netCard.Controls.AddRange(new Control[] { lblRelayStatus, lblPorts });
            p.Controls.Add(netCard);

            return p;
        }

        private void UpdateLivePreview()
        {
            if (lblPrevTitle != null) lblPrevTitle.Text = string.IsNullOrEmpty(txtFriendlyName.Text.Trim()) ? "My Cloud PC" : txtFriendlyName.Text.Trim();
            if (lblPrevSub != null) lblPrevSub.Text = string.IsNullOrEmpty(txtWelcomeSub.Text.Trim()) ? "RX 5600 XT Gaming & FL Studio" : txtWelcomeSub.Text.Trim();
            if (btnPrevLaunch != null) btnPrevLaunch.BackColor = selectedAccent;
            if (lblPrevIp != null) lblPrevIp.Text = "Target Server: " + (string.IsNullOrEmpty(txtHostIp.Text.Trim()) ? "(click Public IP)" : txtHostIp.Text.Trim());
        }

        private void BtnBuildClient_Click(object sender, EventArgs e)
        {
            SaveConfig();
            string welcomeSub = string.IsNullOrEmpty(txtWelcomeSub.Text.Trim()) ? "RX 5600 XT Gaming & FL Studio" : txtWelcomeSub.Text.Trim();
            using (SaveFileDialog dlg = new SaveFileDialog { FileName = "CloudPC-Client.exe", Filter = "Windows App (*.exe)|*.exe" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string outFile = dlg.FileName;
                string buildScript = Path.Combine(BaseDir, @"native\build-apps.ps1");
                string args = string.Format(
                    "-ClientOnly -FriendlyName \"{0}\" -WelcomeSub \"{1}\" -HostIp \"{2}\" -AppName \"Desktop\" -SecretToken \"{3}\" -AccentR {4} -AccentG {5} -AccentB {6} -ClientOutPath \"{7}\"",
                    savedFriendlyName, welcomeSub,
                    string.IsNullOrEmpty(savedHostIp) ? "PENDING_HOST_IP" : savedHostIp,
                    secretToken, selectedAccent.R, selectedAccent.G, selectedAccent.B, outFile
                );

                prgBuild.Visible = true;
                prgBuild.Value = 25;
                lblBuildStage.Text = "Injecting IP, secret token & custom color theme...";
                lblBuildStage.ForeColor = Color.FromArgb(147, 197, 253);
                SetStatus("Compiling custom CloudPC-Client.exe...");

                ThreadPool.QueueUserWorkItem(delegate
                {
                    Thread.Sleep(250);
                    this.BeginInvoke((Action)delegate { prgBuild.Value = 60; lblBuildStage.Text = "Compiling native Windows .exe binary..."; });

                    ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + buildScript + "\" " + args);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    int code = 1;
                    using (Process p = Process.Start(psi))
                    {
                        if (p != null) { p.WaitForExit(); code = p.ExitCode; }
                    }

                    this.BeginInvoke((Action)delegate
                    {
                        if (code == 0)
                        {
                            prgBuild.Value = 100;
                            lastBuiltExePath = outFile;
                            btnTestBuiltApp.Enabled = true;
                            lblBuildStage.Text = "✓ Built " + Path.GetFileName(outFile) + " (" + FormatBytes(new FileInfo(outFile).Length) + ") — Ready to send to Friend!";
                            lblBuildStage.ForeColor = Color.FromArgb(74, 222, 128);
                            SetStatus("Built CloudPC-Client.exe! Click Test Launch or send it to Friend.");
                            Process.Start("explorer.exe", "/select,\"" + outFile + "\"");
                        }
                        else
                        {
                            prgBuild.Visible = false;
                            lblBuildStage.Text = "Build failed — check Activity Log.";
                            lblBuildStage.ForeColor = AccentRed;
                        }
                    });
                });
            }
        }

        // =========================================================================
        // BUILT-IN SELF-HOSTED SERVER (Port 4780: File Drop, Screen Push, Guest Setup)
        // =========================================================================
        private void LogDebug(string msg)
        {
            try
            {
                string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + Environment.NewLine;
                File.AppendAllText(Path.Combine(BaseDir, "host-debug.log"), line);
            }
            catch { }
        }

        private void StartBuiltInApiServer()
        {
            Thread t = new Thread((ThreadStart)delegate
            {
                for (int attempt = 1; attempt <= 20 && !shuttingDown; attempt++)
                {
                    try
                    {
                        apiListener = new TcpListener(IPAddress.Any, 4780);
                        apiListener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        apiListener.Start();
                        LogDebug("API server listening on 0.0.0.0:4780 (attempt " + attempt + ")");
                        break;
                    }
                    catch (Exception ex)
                    {
                        LogDebug("API bind 4780 attempt " + attempt + " failed: " + ex.Message);
                        Thread.Sleep(500);
                    }
                }
                while (!shuttingDown && apiListener != null)
                {
                    try
                    {
                        TcpClient c = apiListener.AcceptTcpClient();
                        ThreadPool.QueueUserWorkItem(delegate { HandleApiConnection(c); });
                    }
                    catch (Exception ex)
                    {
                        if (!shuttingDown) LogDebug("API accept error: " + ex.Message);
                        Thread.Sleep(100);
                    }
                }
            }) { IsBackground = true };
            t.Start();
        }

        private void HandleApiConnection(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 30000;
                    NetworkStream ns = client.GetStream();
                    // Read HTTP header up to \r\n\r\n
                    MemoryStream hdrBuf = new MemoryStream();
                    byte[] one = new byte[1];
                    int matched = 0;
                    while (hdrBuf.Length < 16384 && ns.Read(one, 0, 1) == 1)
                    {
                        hdrBuf.WriteByte(one[0]);
                        byte b = one[0];
                        if ((matched == 0 || matched == 2) && b == 13) matched++;
                        else if ((matched == 1 || matched == 3) && b == 10) matched++;
                        else matched = (b == 13 ? 1 : 0);
                        if (matched == 4) break;
                    }
                    string hdrStr = Encoding.ASCII.GetString(hdrBuf.ToArray());
                    string[] lines = hdrStr.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                    if (lines.Length == 0) return;
                    string[] reqParts = lines[0].Split(' ');
                    if (reqParts.Length < 2) return;
                    string method = reqParts[0];
                    string rawUrl = reqParts[1];
                    string path = rawUrl.Split('?')[0];
                    string query = rawUrl.Contains("?") ? rawUrl.Substring(rawUrl.IndexOf('?') + 1) : "";

                    long contentLength = 0;
                    string token = "";
                    for (int i = 1; i < lines.Length; i++)
                    {
                        int col = lines[i].IndexOf(':');
                        if (col <= 0) continue;
                        string k = lines[i].Substring(0, col).Trim().ToLowerInvariant();
                        string v = lines[i].Substring(col + 1).Trim();
                        if (k == "content-length") long.TryParse(v, out contentLength);
                        else if (k == "x-cloudpc-token") token = v;
                    }

                    if (method == "GET" && path == "/guest-setup.ps1")
                    {
                        string gs = File.ReadAllText(Path.Combine(ScriptsDir, "guest-setup.ps1")).Replace("__SUNSHINE_PASS__", secretToken);
                        WriteHttpResponse(ns, "200 OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(gs));
                        return;
                    }
                    if (method == "GET" && path == "/api/ping")
                    {
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    // All endpoints below require secret token
                    if (token != secretToken)
                    {
                        WriteHttpResponse(ns, "403 Forbidden", "text/plain", Encoding.ASCII.GetBytes("Forbidden"));
                        return;
                    }

                    if (method == "POST" && path == "/api/vm/start")
                    {
                        string vm = activeVmName;
                        if (!string.IsNullOrEmpty(vm) && activeVmState != "Running")
                        {
                            this.BeginInvoke((Action)delegate { RunScriptAsync("Remote Wake from Friend", "vm-control.ps1", "-VmName \"" + vm + "\" -Action start"); });
                        }
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        return;
                    }

                    if (method == "POST" && path == "/api/pair")
                    {
                        bool ok = SendSunshinePin(GetQueryParam(query, "pin"));
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes(ok ? "{\"ok\":true}" : "{\"ok\":false}"));
                        return;
                    }

                    if (method == "GET" && path == "/api/coop-frame")
                    {
                        if (!coopActive)
                        {
                            WriteHttpResponse(ns, "204 No Content", "text/plain", new byte[0]);
                            return;
                        }
                        byte[] jpg = CaptureHostScreenJpeg(1280, 60L);
                        if (jpg != null) WriteHttpResponse(ns, "200 OK", "image/jpeg", jpg);
                        else WriteHttpResponse(ns, "500 Error", "text/plain", new byte[0]);
                        return;
                    }

                    if (method == "POST" && path == "/api/screen-push" && contentLength > 0 && contentLength < 3 * 1024 * 1024)
                    {
                        byte[] jpg = ReadExact(ns, (int)contentLength);
                        WriteHttpResponse(ns, "200 OK", "text/plain", Encoding.ASCII.GetBytes("OK"));
                        UpdateWatchFrame(jpg);
                        return;
                    }

                    if (method == "GET" && path == "/api/files")
                    {
                        StringBuilder sb = new StringBuilder("{\"files\":[");
                        bool first = true;
                        foreach (string f in Directory.GetFiles(SharedDir))
                        {
                            FileInfo fi = new FileInfo(f);
                            if (!first) sb.Append(",");
                            first = false;
                            sb.Append("{\"name\":\"").Append(fi.Name.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append("\",\"size\":").Append(fi.Length).Append("}");
                        }
                        sb.Append("]}");
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes(sb.ToString()));
                        return;
                    }

                    if (method == "POST" && path == "/api/files/upload")
                    {
                        string fname = SanitizeName(GetQueryParam(query, "name"));
                        string dest = Path.Combine(SharedDir, fname);
                        using (FileStream fs = File.Create(dest))
                        {
                            byte[] buf = new byte[262144];
                            long rem = contentLength;
                            while (rem > 0)
                            {
                                int toRead = (int)Math.Min(buf.Length, rem);
                                int n = ns.Read(buf, 0, toRead);
                                if (n <= 0) break;
                                fs.Write(buf, 0, n);
                                rem -= n;
                            }
                        }
                        WriteHttpResponse(ns, "200 OK", "application/json", Encoding.UTF8.GetBytes("{\"ok\":true}"));
                        this.BeginInvoke((Action)delegate { RefreshFileList(); SetStatus("Received file from Friend: " + fname); });
                        return;
                    }

                    if (method == "GET" && path == "/api/files/download")
                    {
                        string fname = SanitizeName(GetQueryParam(query, "name"));
                        string full = Path.Combine(SharedDir, fname);
                        if (!File.Exists(full)) { WriteHttpResponse(ns, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found")); return; }
                        FileInfo fi = new FileInfo(full);
                        string h = "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: " + fi.Length + "\r\nConnection: close\r\n\r\n";
                        byte[] hb = Encoding.ASCII.GetBytes(h);
                        ns.Write(hb, 0, hb.Length);
                        using (FileStream fs = File.OpenRead(full))
                        {
                            byte[] buf = new byte[262144];
                            int n;
                            while ((n = fs.Read(buf, 0, buf.Length)) > 0) ns.Write(buf, 0, n);
                        }
                        return;
                    }

                    WriteHttpResponse(ns, "404 Not Found", "text/plain", Encoding.ASCII.GetBytes("Not Found"));
                }
                catch { }
            }
        }

        private string GuestPassword()
        {
            return "Cpc!" + secretToken.Substring(0, Math.Min(12, secretToken.Length));
        }

        private bool SendSunshinePin(string pin)
        {
            if (string.IsNullOrEmpty(activeVmIp) || !Regex.IsMatch(pin ?? "", "^\\d{4}$")) return false;
            string cookieFile = Path.Combine(Path.GetTempPath(), "apollo_cookie_" + Guid.NewGuid().ToString("N") + ".txt");
            try
            {
                // Step 1: Apollo v0.4.6 uses POST /api/login -> Set-Cookie: auth=... (not HTTP Basic Auth!)
                string loginJson = "{\\\"username\\\":\\\"cloudpc\\\",\\\"password\\\":\\\"" + secretToken + "\\\"}";
                string loginArgs = string.Format(
                    "-sk -m 6 -c \"{0}\" -X POST -H \"Content-Type: application/json\" -d \"{1}\" \"https://{2}:47990/api/login\"",
                    cookieFile, loginJson, activeVmIp
                );
                RunHiddenCmd("curl.exe", loginArgs);

                // Step 2: Submit 4-digit Moonlight PIN using the authenticated session cookie
                string pinJson = "{\\\"pin\\\":\\\"" + pin + "\\\",\\\"name\\\":\\\"Friend\\\"}";
                string pinArgs = string.Format(
                    "-sk -m 6 -b \"{0}\" -X POST -H \"Content-Type: application/json\" -d \"{1}\" \"https://{2}:47990/api/pin\"",
                    cookieFile, pinJson, activeVmIp
                );
                ProcessStartInfo psi = new ProcessStartInfo("curl.exe", pinArgs)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    CreateNoWindow = true
                };
                using (Process p = Process.Start(psi))
                {
                    string outStr = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(7000);
                    LogDebug("SendSunshinePin(" + pin + ") -> " + outStr.Trim());
                    return outStr.Contains("\"status\":true") || outStr.Contains("\"status\": true");
                }
            }
            catch (Exception ex) { LogDebug("SendSunshinePin error: " + ex.Message); return false; }
            finally { try { if (File.Exists(cookieFile)) File.Delete(cookieFile); } catch { } }
        }

        private void UpdateWatchFrame(byte[] jpg)
        {
            try
            {
                using (MemoryStream ms = new MemoryStream(jpg))
                {
                    Image img = Image.FromStream(ms);
                    Image clone = (Image)img.Clone();
                    this.BeginInvoke((Action)delegate
                    {
                        Image old = picWatch.Image;
                        picWatch.Image = clone;
                        if (old != null) old.Dispose();
                        lblWatchStatus.Text = "● LIVE — Receiving Friend's screen (" + DateTime.Now.ToLongTimeString() + ")";
                        lblWatchStatus.ForeColor = Color.FromArgb(74, 222, 128);
                        if (fullscreenPic != null && !fullscreenPic.IsDisposed)
                        {
                            Image oldFs = fullscreenPic.Image;
                            fullscreenPic.Image = (Image)clone.Clone();
                            if (oldFs != null) oldFs.Dispose();
                        }
                    });
                }
            }
            catch { }
        }

        // =========================================================================
        // SELF-HOSTED TCP/UDP VM RELAY BRIDGE (Host PC -> Hyper-V VM Internal IP)
        // =========================================================================
        private void StartRelayBridge(string vmIp)
        {
            if (relayActive && relayTargetIp == vmIp) return;
            StopRelayBridge();
            if (string.IsNullOrEmpty(vmIp)) return;

            // CRITICAL: set relayActive = true BEFORE spawning worker threads so they don't immediately exit!
            relayActive = true;
            relayTargetIp = vmIp;
            LogDebug("Starting Relay Bridge -> VM IP " + vmIp);

            int[] tcpPorts = new int[] { 47984, 47989, 47990, 48010, 7575 };
            foreach (int p in tcpPorts)
            {
                try
                {
                    int port = p;
                    TcpListener l = new TcpListener(IPAddress.Any, port);
                    l.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    l.Start();
                    relayTcpListeners.Add(l);
                    LogDebug("Relay TCP listening on 0.0.0.0:" + port + " -> " + vmIp + ":" + port);
                    Thread t = new Thread((ThreadStart)delegate
                    {
                        while (!shuttingDown && relayActive)
                        {
                            try
                            {
                                TcpClient c = l.AcceptTcpClient();
                                ThreadPool.QueueUserWorkItem(delegate { PipeTcp(c, vmIp, port); });
                            }
                            catch { break; }
                        }
                    }) { IsBackground = true };
                    t.Start();
                }
                catch (Exception ex) { LogDebug("Relay TCP port " + p + " failed: " + ex.Message); }
            }

            int[] udpPorts = new int[] { 47998, 47999, 48000, 48002, 48010 };
            foreach (int p in udpPorts)
            {
                try
                {
                    int port = p;
                    UdpClient front = new UdpClient();
                    front.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    front.Client.Bind(new IPEndPoint(IPAddress.Any, port));
                    front.Client.ReceiveBufferSize = 1048576;
                    front.Client.SendBufferSize = 1048576;
                    relayUdpClients.Add(front);
                    LogDebug("Relay UDP listening on 0.0.0.0:" + port + " -> " + vmIp + ":" + port);
                    Thread t = new Thread((ThreadStart)delegate
                    {
                        Dictionary<string, UdpClient> map = new Dictionary<string, UdpClient>();
                        IPEndPoint remote = new IPEndPoint(IPAddress.Any, 0);
                        while (!shuttingDown && relayActive)
                        {
                            try
                            {
                                byte[] data = front.Receive(ref remote);
                                string key = remote.ToString();
                                UdpClient back;
                                if (!map.TryGetValue(key, out back))
                                {
                                    back = new UdpClient();
                                    back.Client.ReceiveBufferSize = 1048576;
                                    back.Client.SendBufferSize = 1048576;
                                    map[key] = back;
                                    IPEndPoint clientEp = new IPEndPoint(remote.Address, remote.Port);
                                    Thread rt = new Thread((ThreadStart)delegate
                                    {
                                        IPEndPoint vmEp = new IPEndPoint(IPAddress.Any, 0);
                                        while (!shuttingDown && relayActive)
                                        {
                                            try { byte[] r = back.Receive(ref vmEp); front.Send(r, r.Length, clientEp); }
                                            catch { break; }
                                        }
                                    }) { IsBackground = true, Priority = ThreadPriority.Highest };
                                    rt.Start();
                                }
                                back.Send(data, data.Length, vmIp, port);
                            }
                            catch { break; }
                        }
                    }) { IsBackground = true, Priority = ThreadPriority.Highest };
                    t.Start();
                }
                catch (Exception ex) { LogDebug("Relay UDP port " + p + " failed: " + ex.Message); }
            }
        }

        private void StopRelayBridge()
        {
            relayActive = false;
            foreach (TcpListener l in relayTcpListeners) { try { l.Stop(); } catch { } }
            foreach (UdpClient u in relayUdpClients) { try { u.Close(); } catch { } }
            relayTcpListeners.Clear();
            relayUdpClients.Clear();
            relayTargetIp = "";
        }

        private static void PipeTcp(TcpClient client, string vmIp, int port)
        {
            using (client)
            {
                try
                {
                    client.NoDelay = true;
                    using (TcpClient vm = new TcpClient(vmIp, port))
                    {
                        vm.NoDelay = true;
                        NetworkStream s1 = client.GetStream();
                        NetworkStream s2 = vm.GetStream();
                        Thread t = new Thread((ThreadStart)delegate { try { s1.CopyTo(s2); } catch { } }) { IsBackground = true };
                        t.Start();
                        try { s2.CopyTo(s1); } catch { }
                    }
                }
                catch { }
            }
        }

        // =========================================================================
        // SYSTEM & POWERSHELL HELPERS
        // =========================================================================
        private void RefreshSystemAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                if (string.IsNullOrEmpty(detectedPublicIp))
                {
                    try { using (WebClient wc = new WebClient()) detectedPublicIp = wc.DownloadString("https://api.ipify.org").Trim(); } catch { }
                }
                detectedLanIp = GetLanIp();

                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(ScriptsDir, "check-system.ps1") + "\"");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                string json = "";
                try
                {
                    using (Process p = Process.Start(psi)) { json = p.StandardOutput.ReadToEnd(); p.WaitForExit(8000); }
                }
                catch { return; }

                bool hvRun = json.Contains("\"hyperVRunning\":  true") || json.Contains("\"hyperVRunning\":true");
                string ram = MatchVal(json, "\"ramGB\"\\s*:\\s*([0-9.]+)");
                string vmName = "", vmState = "", vmIp = "";
                int vmCpuPct = 0;
                bool vmGpu = false;
                int vmsIdx = json.IndexOf("\"vms\"");
                if (vmsIdx > 0)
                {
                    string vmsSub = json.Substring(vmsIdx);
                    // Parse all VM blocks and prefer a Running VM (or CloudPC-VM) over stopped VMs!
                    MatchCollection vmMatches = Regex.Matches(vmsSub, "\\{[^{}]*\"Name\"\\s*:\\s*\"([^\"]+)\"[^{}]*\\}");
                    string bestBlock = vmsSub;
                    foreach (Match vmMatch in vmMatches)
                    {
                        string blk = vmMatch.Value;
                        if (blk.Contains("\"Running\"")) { bestBlock = blk; break; }
                        if (blk.Contains("Friend")) { bestBlock = blk; }
                    }
                    vmName = MatchVal(bestBlock, "\"Name\"\\s*:\\s*\"([^\"]+)\"");
                    vmState = MatchVal(bestBlock, "\"State\"\\s*:\\s*\"([^\"]+)\"");
                    vmIp = MatchVal(bestBlock, "\"IPs\"\\s*:\\s*(?:\\[\\s*)?\"([0-9.]+)\"");
                    int.TryParse(MatchVal(bestBlock, "\"CPUUsage\"\\s*:\\s*(\\d+)"), out vmCpuPct);
                    vmGpu = bestBlock.Contains("\"HasGpuPV\":  true") || bestBlock.Contains("\"HasGpuPV\":true");
                    LogDebug("RefreshSystem: vmName=" + vmName + " state=" + vmState + " ip=" + vmIp);
                }

                if (vmState == "Running" && !string.IsNullOrEmpty(vmIp)) StartRelayBridge(vmIp);

                this.BeginInvoke((Action)delegate
                {
                    hyperVRunning = hvRun;
                    activeVmName = vmName;
                    activeVmState = vmState;
                    activeVmIp = vmIp;
                    activeVmGpu = vmGpu;

                    lblHwPill.Text = (string.IsNullOrEmpty(ram) ? "32" : ram) + " GB RAM · RX 5600 XT";
                    bool flOpen = (Process.GetProcessesByName("FL64").Length > 0 || Process.GetProcessesByName("FL").Length > 0);
                    if (lblCoopFlDetected != null)
                    {
                        lblCoopFlDetected.Text = flOpen ? "✓ FL Studio Detected — Ready for Live FL CO-OP!" : "FL Studio not open yet (open FL Studio anytime, or share your full desktop).";
                        lblCoopFlDetected.ForeColor = flOpen ? Color.FromArgb(74, 222, 128) : Color.FromArgb(253, 230, 138);
                    }
                    lblEngHv.Text = hvRun ? "● ACTIVE (Unlocked)" : "○ Needs Unlock";
                    lblEngHv.ForeColor = hvRun ? Color.FromArgb(74, 222, 128) : Color.FromArgb(253, 230, 138);
                    lblEngGpu.Text = vmGpu ? "● RX 5600 XT Linked" : "RX 5600 XT Ready";
                    lblEngGpu.ForeColor = vmGpu ? Color.FromArgb(74, 222, 128) : TextLight;
                    lblEngNet.Text = relayActive ? "● Relay → " + relayTargetIp : "Port 4780 Listening";
                    lblEngNet.ForeColor = relayActive ? Color.FromArgb(74, 222, 128) : TextLight;

                    btnStep1.Text = hvRun ? "✓ Hyper-V Engine Active" : "⚡  Unlock Hyper-V Engine (Win10 Home)";
                    btnStep1.BackColor = hvRun ? AccentGreen : AccentBlue;
                    btnStep1.Enabled = !hvRun;
                    if (hvRun)
                    {
                        prgHvInstall.Visible = false;
                        btnRestartPc.Visible = false;
                        lblHvProgress.Text = "✓ Hyper-V + GPU-PV Engine is live and ready to host Friend's PC!";
                        lblHvProgress.ForeColor = Color.FromArgb(74, 222, 128);
                    }

                    if (string.IsNullOrEmpty(txtHostIp.Text.Trim()) && !string.IsNullOrEmpty(detectedPublicIp))
                        txtHostIp.Text = detectedPublicIp;
                    txtGuestCmd.Text = "irm http://" + (string.IsNullOrEmpty(detectedLanIp) ? "HOST_IP" : detectedLanIp) + ":4780/guest-setup.ps1 | iex";
                    lblRelayStatus.Text = relayActive
                        ? "✓ Self-Hosted VM Relay Bridge: ACTIVE → Forwarding directly to VM (" + relayTargetIp + ")"
                        : "Self-Hosted VM Relay Bridge: Standby (starts automatically when Friend's VM boots)";
                    lblRelayStatus.ForeColor = relayActive ? Color.FromArgb(74, 222, 128) : Color.FromArgb(253, 230, 138);

                    if (!string.IsNullOrEmpty(vmName))
                    {
                        bool running = (vmState == "Running");
                        lblVmTitle.Text = vmName + (running ? "   ● ONLINE (Hidden)" : "   ○ Asleep");
                        lblVmSub.Text = running ? "Running invisibly in the background — ready for Friend!" : "Powered off cleanly (all files saved, 0% CPU & RAM used).";
                        lblVmSpecs.Text = "Graphics: " + (vmGpu ? "RX 5600 XT Shared (GPU-PV)" : "Standard") + (string.IsNullOrEmpty(vmIp) ? "" : "   ·   VM IP: " + vmIp);
                        prgVmCpu.Value = running ? Math.Max(2, Math.Min(100, vmCpuPct)) : 0;
                        prgVmRam.Value = running ? 100 : 0;
                        btnVmPower.Enabled = true;
                        btnVmPower.Text = running ? "■  Clean Shutdown (Save)" : "▶  Boot Cloud PC (Hidden)";
                        btnVmPower.BackColor = running ? AccentRed : AccentGreen;
                        btnVmConsole.Enabled = true;
                        btnVmSyncGpu.Enabled = !running;
                        btnVmRestart.Enabled = running;
                        btnVmSaveClean.Enabled = true;
                        btnVmFullReset.Enabled = true;
                        btnVmDelete.Enabled = true;
                    }
                    else
                    {
                        lblVmTitle.Text = "No Cloud PC Created Yet";
                        lblVmSub.Text = "Click 'Create Cloud PC' above to spin up Friend's invisible Windows 10 PC on D:.";
                        lblVmSpecs.Text = "Storage ready: 200 GB on Local Disk (D:) · RX 5600 XT GPU-PV";
                        prgVmCpu.Value = 0;
                        prgVmRam.Value = 0;
                        btnVmPower.Enabled = false;
                        btnVmConsole.Enabled = false;
                        btnVmSyncGpu.Enabled = false;
                        btnVmRestart.Enabled = false;
                        btnVmSaveClean.Enabled = false;
                        btnVmFullReset.Enabled = false;
                        btnVmDelete.Enabled = false;
                    }
                });
            });
        }

        private void RunScriptAsync(string title, string scriptName, string args)
        {
            SetStatus("Running: " + title + "...");
            pnlLogDrawer.Visible = true;
            btnToggleLog.Text = "Hide Log ▼";
            AppendLog("=== " + title + " ===");

            ThreadPool.QueueUserWorkItem(delegate
            {
                ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(ScriptsDir, scriptName) + "\" " + args);
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;
                try
                {
                    using (Process p = Process.Start(psi))
                    {
                        p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) AppendLog(e.Data); };
                        p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) AppendLog("[ERR] " + e.Data); };
                        p.BeginOutputReadLine();
                        p.BeginErrorReadLine();
                        p.WaitForExit();
                        int exitCode = p.ExitCode;
                        this.BeginInvoke((Action)delegate
                        {
                            SetStatus(exitCode == 0 ? "Done: " + title : "Finished with issue: " + title);
                            if (scriptName == "enable-hyperv.ps1")
                            {
                                prgHvInstall.Style = ProgressBarStyle.Continuous;
                                prgHvInstall.Value = exitCode == 0 ? 100 : 0;
                                if (exitCode == 0)
                                {
                                    lblHvProgress.Text = "✓ Hyper-V installed! Click 'Restart PC Now' to activate the Hyper-V Engine.";
                                    lblHvProgress.ForeColor = Color.FromArgb(74, 222, 128);
                                    btnRestartPc.Visible = true;
                                }
                            }
                            RefreshSystemAsync();
                        });
                    }
                }
                catch (Exception ex) { AppendLog("[ERROR] " + ex.Message); }
            });
        }

        private void CopyFilesToShared(string[] files)
        {
            SetStatus("Copying files to File Drop...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                foreach (string f in files)
                {
                    try { if (File.Exists(f)) File.Copy(f, Path.Combine(SharedDir, Path.GetFileName(f)), true); } catch { }
                }
                this.BeginInvoke((Action)delegate { RefreshFileList(); SetStatus("Added file(s) for Friend!"); });
            });
        }

        private void RefreshFileList()
        {
            lstFiles.Items.Clear();
            try
            {
                foreach (string f in Directory.GetFiles(SharedDir))
                {
                    FileInfo fi = new FileInfo(f);
                    lstFiles.Items.Add(fi.Name + "   (" + FormatBytes(fi.Length) + ")");
                }
            }
            catch { }
        }

        private void OpenHostFirewallAsync()
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    RunHiddenCmd("netsh", "advfirewall firewall delete rule name=\"CloudPC Host TCP\"");
                    RunHiddenCmd("netsh", "advfirewall firewall delete rule name=\"CloudPC Host UDP\"");
                    RunHiddenCmd("netsh", "advfirewall firewall add rule name=\"CloudPC Host TCP\" dir=in action=allow protocol=TCP localport=4780,7575,47984,47989,47990,48010 profile=any");
                    RunHiddenCmd("netsh", "advfirewall firewall add rule name=\"CloudPC Host UDP\" dir=in action=allow protocol=UDP localport=4783,47998-48010 profile=any");
                    LogDebug("Added inbound Windows Firewall rules (profile=any) via netsh.");
                }
                catch (Exception ex) { LogDebug("Firewall setup error: " + ex.Message); }
            });
        }

        private static void RunHiddenCmd(string file, string args)
        {
            using (Process p = Process.Start(new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = true }))
            {
                if (p != null) p.WaitForExit(5000);
            }
        }

        private void SwitchTab(int idx)
        {
            for (int i = 0; i < tabPanels.Length; i++)
            {
                tabPanels[i].Visible = (i == idx);
                navBtns[i].BackColor = (i == idx) ? AccentBlue : CardBg2;
            }
        }

        private void LoadConfig()
        {
            if (File.Exists(ConfigFile))
            {
                string j = File.ReadAllText(ConfigFile);
                savedFriendlyName = MatchVal(j, "\"friendlyName\"\\s*:\\s*\"([^\"]+)\"");
                savedHostIp = MatchVal(j, "\"hostIp\"\\s*:\\s*\"([^\"]+)\"");
                secretToken = MatchVal(j, "\"secretToken\"\\s*:\\s*\"([^\"]+)\"");
            }
            if (string.IsNullOrEmpty(savedFriendlyName)) savedFriendlyName = "My Cloud PC";
            if (string.IsNullOrEmpty(secretToken))
            {
                byte[] b = new byte[12];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
                secretToken = BitConverter.ToString(b).Replace("-", "").ToLowerInvariant();
                SaveConfig();
            }
        }

        private void SaveConfig()
        {
            if (txtHostIp != null) savedHostIp = txtHostIp.Text.Trim();
            if (txtFriendlyName != null && !string.IsNullOrEmpty(txtFriendlyName.Text.Trim())) savedFriendlyName = txtFriendlyName.Text.Trim();
            string json = "{\n  \"friendlyName\": \"" + savedFriendlyName.Replace("\"", "\\\"") + "\",\n  \"hostIp\": \"" + savedHostIp.Replace("\"", "\\\"") + "\",\n  \"appName\": \"Desktop\",\n  \"secretToken\": \"" + secretToken + "\"\n}";
            try { File.WriteAllText(ConfigFile, json, Encoding.UTF8); } catch { }
        }

        private void SetStatus(string msg)
        {
            if (this.InvokeRequired) { this.BeginInvoke((Action)delegate { SetStatus(msg); }); return; }
            lblStatus.Text = "●  " + msg;
        }

        private void AppendLog(string line)
        {
            if (this.InvokeRequired) { this.BeginInvoke((Action)delegate { AppendLog(line); }); return; }
            txtLog.AppendText(line + Environment.NewLine);
        }

        private Button MakeButton(string text, int x, int y, int w, int h, Color bg)
        {
            Button b = new Button { Text = text, Location = new Point(x, y), Size = new Size(w, h), BackColor = bg, ForeColor = TextLight, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
            b.FlatAppearance.BorderColor = Color.FromArgb(42, 56, 86);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private TextBox MakeTextBox(string text, int x, int y, int w)
        {
            return new TextBox { Text = text, Location = new Point(x, y), Size = new Size(w, 28), BackColor = CardBg2, ForeColor = TextLight, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10f) };
        }

        private static byte[] ReadExact(NetworkStream ns, int len)
        {
            byte[] buf = new byte[len];
            int off = 0;
            while (off < len) { int n = ns.Read(buf, off, len - off); if (n <= 0) break; off += n; }
            return buf;
        }

        private static void WriteHttpResponse(NetworkStream ns, string status, string ctype, byte[] body)
        {
            string h = "HTTP/1.1 " + status + "\r\nContent-Type: " + ctype + "\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n";
            byte[] hb = Encoding.ASCII.GetBytes(h);
            ns.Write(hb, 0, hb.Length);
            ns.Write(body, 0, body.Length);
        }

        private static string GetQueryParam(string q, string key)
        {
            foreach (string part in q.Split('&'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && part.Substring(0, eq) == key) return Uri.UnescapeDataString(part.Substring(eq + 1));
            }
            return "";
        }

        private static string SanitizeName(string n)
        {
            string b = Path.GetFileName(string.IsNullOrEmpty(n) ? "file.bin" : n);
            foreach (char c in Path.GetInvalidFileNameChars()) b = b.Replace(c, '_');
            return b;
        }

        private static string MatchVal(string text, string pattern)
        {
            Match m = Regex.Match(text, pattern);
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string GetLanIp()
        {
            foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                {
                    if (ip.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip.Address))
                    {
                        string s = ip.Address.ToString();
                        if (s.StartsWith("192.168.") || s.StartsWith("10.")) return s;
                    }
                }
            }
            return "";
        }

        private static string FormatBytes(long b)
        {
            if (b < 1024) return b + " B";
            if (b < 1048576) return (b / 1024.0).ToString("0.0") + " KB";
            if (b < 1073741824) return (b / 1048576.0).ToString("0.0") + " MB";
            return (b / 1073741824.0).ToString("0.00") + " GB";
        }

        private static byte[] CaptureHostScreenJpeg(int maxWidth, long quality)
        {
            try
            {
                Rectangle b = Screen.PrimaryScreen.Bounds;
                int tw = b.Width, th = b.Height;
                if (tw > maxWidth) { double r = (double)maxWidth / tw; tw = maxWidth; th = (int)(th * r); }
                System.Drawing.Imaging.ImageCodecInfo codec = null;
                foreach (var c in System.Drawing.Imaging.ImageCodecInfo.GetImageEncoders())
                    if (c.MimeType == "image/jpeg") { codec = c; break; }
                var ep = new System.Drawing.Imaging.EncoderParameters(1);
                ep.Param[0] = new System.Drawing.Imaging.EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                using (Bitmap raw = new Bitmap(b.Width, b.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                using (Graphics g = Graphics.FromImage(raw))
                {
                    g.CopyFromScreen(b.Location, Point.Empty, b.Size);
                    using (Bitmap scaled = new Bitmap(tw, th, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                    using (Graphics sg = Graphics.FromImage(scaled))
                    {
                        sg.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                        sg.DrawImage(raw, 0, 0, tw, th);
                        using (MemoryStream ms = new MemoryStream()) { scaled.Save(ms, codec, ep); return ms.ToArray(); }
                    }
                }
            }
            catch { return null; }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new HostForm());
        }
    }

    // Transparent, click-through, always-on-top overlay that draws Friend's glowing cursor directly over FL Studio!
    public class CursorOverlayForm : Form
    {
        private float fx = -1f, fy = -1f;
        private string tagName = "Friend";

        public CursorOverlayForm()
        {
            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.BackColor = Color.Lime;
            this.TransparencyKey = Color.Lime;
            this.Bounds = Screen.PrimaryScreen.Bounds;
            this.DoubleBuffered = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x20 | 0x80; // WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW
                return cp;
            }
        }

        public void UpdateFriendCursor(float normX, float normY, string name)
        {
            fx = normX; fy = normY; tagName = name;
            this.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (fx < 0 || fy < 0) return;
            int px = (int)(fx * this.Width);
            int py = (int)(fy * this.Height);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            // Draw glowing purple cursor arrow
            Point[] arrow = new Point[] {
                new Point(px, py),
                new Point(px, py + 22),
                new Point(px + 6, py + 17),
                new Point(px + 11, py + 25),
                new Point(px + 15, py + 23),
                new Point(px + 10, py + 15),
                new Point(px + 17, py + 15)
            };
            using (SolidBrush br = new SolidBrush(Color.FromArgb(168, 85, 247)))
            using (Pen pen = new Pen(Color.White, 2f))
            {
                g.FillPolygon(br, arrow);
                g.DrawPolygon(pen, arrow);
            }
            // Draw name pill
            using (Font f = new Font("Segoe UI", 9f, FontStyle.Bold))
            using (SolidBrush pill = new SolidBrush(Color.FromArgb(124, 58, 237)))
            using (SolidBrush txt = new SolidBrush(Color.White))
            {
                Rectangle r = new Rectangle(px + 18, py + 18, 64, 22);
                g.FillRectangle(pill, r);
                g.DrawString(tagName, f, txt, px + 24, py + 20);
            }
        }
    }

    // Minimal WASAPI Loopback COM interfaces for zero-dependency 48kHz Studio Audio Streaming
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    internal class CoopMMDeviceEnumeratorCom { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface CoopIMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out CoopIMMDevice ppEndpoint);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface CoopIMMDevice
    {
        int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface CoopIAudioClient
    {
        int Initialize(int ShareMode, int StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
        int GetBufferSize(out uint pNumBufferFrames);
        int GetStreamLatency(out long phnsLatency);
        int GetCurrentPadding(out uint pNumPaddingFrames);
        int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
        int GetMixFormat(out IntPtr ppDeviceFormat);
        int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
        int Start();
        int Stop();
        int Reset();
        int SetEventHandle(IntPtr eventHandle);
        int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
    }

    [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface CoopIAudioCaptureClient
    {
        int GetBuffer(out IntPtr ppData, out uint pNumFramesToRead, out uint pdwFlags, out ulong pu64DevicePosition, out ulong pu64QPCPosition);
        int ReleaseBuffer(uint NumFramesRead);
        int GetNextPacketSize(out uint pNumFramesInNextPacket);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct CoopWAVEFORMATEX
    {
        public ushort wFormatTag, nChannels;
        public uint nSamplesPerSec, nAvgBytesPerSec;
        public ushort nBlockAlign, wBitsPerSample, cbSize;
    }
}
