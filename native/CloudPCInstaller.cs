// Copyright (c) 2026 funstryy. All Rights Reserved. Proprietary License (see LICENSE) - Personal use only; no reproduction, modification, or redistribution without written permission.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("CloudPC Installer")]
[assembly: AssemblyDescription("CloudPC Installer")]
[assembly: AssemblyProduct("CloudPC Installer")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace CloudPCInstaller
{
    public class InstallerForm : Form
    {
        private readonly Color BgDark = Color.FromArgb(10, 14, 23);
        private readonly Color CardBg = Color.FromArgb(18, 24, 38);
        private readonly Color AccentBlue = Color.FromArgb(79, 140, 255);
        private readonly Color AccentGreen = Color.FromArgb(22, 163, 74);
        private readonly Color TextLight = Color.FromArgb(238, 244, 255);
        private readonly Color TextMuted = Color.FromArgb(142, 160, 189);

        private TextBox txtDir;
        private CheckBox chkShortcuts, chkFirewall, chkHyperV, chkLaunch;
        private ProgressBar prgBar;
        private Label lblStatus;
        private Button btnInstall, btnBrowse;

        public InstallerForm()
        {
            this.Text = "CloudPC Installer";
            this.Size = new Size(560, 450);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgDark;
            this.ForeColor = TextLight;
            this.Font = new Font("Segoe UI", 9.5f);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Header Banner
            Panel pnlHdr = new Panel { Dock = DockStyle.Top, Height = 86, BackColor = CardBg };
            Label lblTitle = new Label { Text = "CloudPC Installer", Font = new Font("Segoe UI", 20f, FontStyle.Bold), ForeColor = TextLight, AutoSize = true, Location = new Point(24, 14) };
            Label lblSub = new Label { Text = "Self-Hosted GPU-Accelerated Cloud PC & Studio Collaboration Suite", Font = new Font("Segoe UI", 9.5f), ForeColor = TextMuted, AutoSize = true, Location = new Point(26, 52) };
            pnlHdr.Controls.Add(lblTitle);
            pnlHdr.Controls.Add(lblSub);
            this.Controls.Add(pnlHdr);

            // Install Path Card
            Panel pnlDir = new Panel { Location = new Point(24, 104), Size = new Size(496, 76), BackColor = CardBg };
            Label lblDir = new Label { Text = "Install Location", Font = new Font("Segoe UI Semibold", 9.5f), ForeColor = TextLight, AutoSize = true, Location = new Point(14, 10) };
            txtDir = new TextBox { Text = @"C:\CloudPC", Location = new Point(14, 36), Width = 382, BackColor = Color.FromArgb(26, 34, 52), ForeColor = TextLight, BorderStyle = BorderStyle.FixedSingle };
            btnBrowse = new Button { Text = "Browse...", Location = new Point(404, 34), Size = new Size(78, 27), FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(35, 46, 70), ForeColor = TextLight };
            btnBrowse.FlatAppearance.BorderSize = 0;
            btnBrowse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog { Description = "Choose CloudPC Install Folder", SelectedPath = txtDir.Text })
                    if (dlg.ShowDialog() == DialogResult.OK) txtDir.Text = dlg.SelectedPath;
            };
            pnlDir.Controls.AddRange(new Control[] { lblDir, txtDir, btnBrowse });
            this.Controls.Add(pnlDir);

            // Options Card
            Panel pnlOpt = new Panel { Location = new Point(24, 192), Size = new Size(496, 126), BackColor = CardBg };
            chkShortcuts = new CheckBox { Text = "Create Desktop & Start Menu shortcuts", Checked = true, Location = new Point(16, 12), AutoSize = true, ForeColor = TextLight };
            chkFirewall  = new CheckBox { Text = "Open Windows Firewall ports (Apollo, File Drop, FL CO-OP, USB)", Checked = true, Location = new Point(16, 39), AutoSize = true, ForeColor = TextLight };
            chkHyperV    = new CheckBox { Text = "Enable Hyper-V automatically if not enabled yet", Checked = true, Location = new Point(16, 66), AutoSize = true, ForeColor = TextLight };
            chkLaunch    = new CheckBox { Text = "Launch CloudPC Host when installation finishes", Checked = true, Location = new Point(16, 93), AutoSize = true, ForeColor = TextLight };
            pnlOpt.Controls.AddRange(new Control[] { chkShortcuts, chkFirewall, chkHyperV, chkLaunch });
            this.Controls.Add(pnlOpt);

            // Progress & Action
            lblStatus = new Label { Text = "Ready to install CloudPC Host & Client Suite.", Location = new Point(24, 328), Size = new Size(496, 20), ForeColor = TextMuted };
            prgBar = new ProgressBar { Location = new Point(24, 352), Size = new Size(340, 26), Style = ProgressBarStyle.Continuous };
            btnInstall = new Button { Text = "Install CloudPC", Location = new Point(376, 348), Size = new Size(144, 36), FlatStyle = FlatStyle.Flat, BackColor = AccentBlue, ForeColor = Color.White, Font = new Font("Segoe UI Semibold", 10f) };
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Click += OnInstallClick;

            this.Controls.AddRange(new Control[] { lblStatus, prgBar, btnInstall });
        }

        private void SetProgress(int pct, string msg)
        {
            if (this.InvokeRequired) { this.BeginInvoke((Action)delegate { SetProgress(pct, msg); }); return; }
            prgBar.Value = Math.Max(0, Math.Min(100, pct));
            lblStatus.Text = msg;
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string targetDir = txtDir.Text.Trim();
            if (string.IsNullOrEmpty(targetDir)) { MessageBox.Show("Please enter a valid install directory.", "CloudPC Installer"); return; }

            bool doShortcuts = chkShortcuts.Checked;
            bool doFirewall = chkFirewall.Checked;
            bool doHyperV = chkHyperV.Checked;
            bool doLaunch = chkLaunch.Checked;

            btnInstall.Enabled = false;
            btnBrowse.Enabled = false;
            txtDir.Enabled = false;

            new Thread((ThreadStart)delegate
            {
                try
                {
                    SetProgress(15, "Extracting CloudPC files to " + targetDir + " ...");
                    Directory.CreateDirectory(targetDir);
                    string tmpZip = Path.Combine(Path.GetTempPath(), "CloudPC_Payload_" + Guid.NewGuid().ToString("N") + ".zip");
                    using (Stream res = Assembly.GetExecutingAssembly().GetManifestResourceStream("CloudPC.payload.zip"))
                    {
                        if (res == null) throw new Exception("Embedded CloudPC payload not found.");
                        using (FileStream fs = File.Create(tmpZip)) res.CopyTo(fs);
                    }
                    using (ZipArchive arc = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipArchiveEntry entry in arc.Entries)
                        {
                            string dest = Path.Combine(targetDir, entry.FullName);
                            if (string.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(dest); continue; }
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            entry.ExtractToFile(dest, true);
                        }
                    }
                    try { File.Delete(tmpZip); } catch { }

                    if (doShortcuts)
                    {
                        SetProgress(45, "Creating Desktop & Start Menu shortcuts...");
                        string psSc = "$w=New-Object -ComObject WScript.Shell; $t='" + targetDir.Replace("'", "''") + "\\CloudPC-Host.exe'; $i='" + targetDir.Replace("'", "''") + "\\native\\cloudpc.ico'; " +
                            "foreach($p in @((Join-Path ([Environment]::GetFolderPath('Desktop')) 'CloudPC Host.lnk'),(Join-Path \"$env:ProgramData\\Microsoft\\Windows\\Start Menu\\Programs\" 'CloudPC Host.lnk'))){" +
                            "$s=$w.CreateShortcut($p);$s.TargetPath=$t;$s.WorkingDirectory='" + targetDir.Replace("'", "''") + "';if(Test-Path $i){$s.IconLocation=$i};$s.Description='CloudPC Host';$s.Save()}";
                        RunHiddenPs(psSc);
                    }

                    if (doFirewall)
                    {
                        SetProgress(70, "Configuring Windows Firewall ports...");
                        string psFw = "$r=@(@{N='CloudPC-Apollo-TCP';P='TCP';L='47984,47989,47990,48010'},@{N='CloudPC-Apollo-UDP';P='UDP';L='47998-48010'},@{N='CloudPC-Tools-TCP';P='TCP';L='4780-4786,7575'},@{N='CloudPC-Tools-UDP';P='UDP';L='4780-4786'});" +
                            "foreach($x in $r){Remove-NetFirewallRule -DisplayName $x.N -EA SilentlyContinue|Out-Null;New-NetFirewallRule -DisplayName $x.N -Direction Inbound -Action Allow -Protocol $x.P -LocalPort $x.L -Profile Any -EA SilentlyContinue|Out-Null}";
                        RunHiddenPs(psFw);
                    }

                    if (doHyperV)
                    {
                        SetProgress(85, "Checking Hyper-V virtualization...");
                        string hvScript = Path.Combine(targetDir, @"scripts\enable-hyperv.ps1");
                        string checkPs = "$h=Get-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -EA SilentlyContinue; if(-not ($h -and $h.State -eq 'Enabled')){ & '" + hvScript.Replace("'", "''") + "' }";
                        RunHiddenPs(checkPs);
                    }

                    SetProgress(100, "CloudPC installed successfully!");
                    this.BeginInvoke((Action)delegate
                    {
                        btnInstall.BackColor = AccentGreen;
                        btnInstall.Text = "Installed!";
                        if (doLaunch)
                        {
                            string hostExe = Path.Combine(targetDir, "CloudPC-Host.exe");
                            if (File.Exists(hostExe)) Process.Start(new ProcessStartInfo(hostExe) { WorkingDirectory = targetDir });
                        }
                        MessageBox.Show("CloudPC has been installed to " + targetDir + "!\n\nIf Hyper-V was just enabled, please restart your PC before creating your VM.", "CloudPC Installer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        this.Close();
                    });
                }
                catch (Exception ex)
                {
                    this.BeginInvoke((Action)delegate
                    {
                        SetProgress(0, "Installation failed: " + ex.Message);
                        btnInstall.Enabled = true;
                        btnBrowse.Enabled = true;
                        txtDir.Enabled = true;
                        MessageBox.Show("Install error: " + ex.Message, "CloudPC Installer", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    });
                }
            }) { IsBackground = true }.Start();
        }

        private void RunHiddenPs(string cmd)
        {
            ProcessStartInfo psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -Command \"" + cmd.Replace("\"", "\\\"") + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using (Process p = Process.Start(psi)) { p.WaitForExit(); }
        }

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new InstallerForm());
        }
    }
}
