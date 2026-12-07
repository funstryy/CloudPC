# CloudPC - Self-Hosted GPU-Accelerated Cloud PC & Studio Collaboration Suite

**Join Paincord (Main Discord):** https://discord.gg/5tRnuD76Gj

> [!IMPORTANT]
> **Proprietary Software - All Rights Reserved (Copyright (c) 2026 funstryy).**
> CloudPC is free to download and run for **personal, non-commercial use only**. You may **not** copy, modify, reproduce, re-upload, rebrand, redistribute, or build derivative works from this project or its source code without explicit written permission. See [LICENSE](LICENSE).

**CloudPC** is a 100% self-hosted, zero-browser, zero-Tailscale native Windows desktop suite that turns any strong Windows desktop PC into a private, GPU-accelerated Cloud PC for a friend on a low-end laptop - complete with ultra-low-latency streaming, multi-cursor studio collaboration, fast file transfer, screen sharing, and reverse USB/webcam passthrough.

---

## Why CloudPC Was Built

CloudPC started with a simple real-life problem: I had a solid desktop PC with a dedicated GPU, while my close friend was stuck on a low-end laptop that struggled to run modern games or heavy FL Studio projects. We wanted to play games together and make beats in FL Studio without him having to buy a new PC or pay monthly for some restricted cloud gaming subscription.

Existing tools always came with a catch. Remote desktop apps either took over my own screen so I couldn't use my PC at the same time, required third-party VPNs like Tailscale, ran inside clunky browser tabs, or made my friend go through a complicated setup just to connect.

So I built **CloudPC** from the ground up to work the way it actually should:
- **Invisible GPU-accelerated Windows VM (Hyper-V GPU-PV):** My friend gets a full, hardware-accelerated Windows 10 PC running invisibly in the background on my GPU, while I keep using my own desktop normally.
- **One single `.exe` for your friend:** Zero browser UIs, zero Tailscale, zero monthly fees, and no complicated setup. You customize and build one standalone `.exe` on the host, send it to your friend, and they just double-click it to connect.
- **Made for both gaming and making music together:** Beyond low-latency gaming via Apollo and Moonlight, I built in **FL CO-OP** (a 60 Hz multi-cursor studio overlay and MIDI sync bridge), **Fast File Drop**, **Low-Lag Screen Share**, and **Reverse USB/Webcam Passthrough** so two friends can game or produce together from anywhere.

I made this public version so anyone with a decent desktop PC can share a real Cloud PC with their own friends the exact same way.

---

## Requirements

### Host PC
- **OS:** Windows 10 or Windows 11 (Home or Pro - Home is unlocked automatically by the installer)
- **CPU:** 6+ cores recommended with Virtualization (`SVM` / `VT-x`) enabled in BIOS
- **RAM:** 16 GB+ recommended (32 GB ideal)
- **GPU:** Dedicated AMD, NVIDIA, or Intel GPU (shared invisibly with the VM via Hyper-V GPU-PV)
- **Storage:** ~60 GB free space on a secondary drive (or `C:`) + a **Windows 10 x64 ISO**

### Client Laptop
- Any Windows 10/11 laptop (even a low-end dual-core Intel HD Graphics laptop)

> [!NOTE]
> **Anti-Cheat & Virtual Machine Compatibility:** CloudPC runs your guest desktop inside a standard Windows Hyper-V virtual machine. CloudPC does **not** include or promote anti-cheat bypasses or VM spoofing tools. Some online games with strict kernel-level anti-cheat systems restrict virtual machines by default; any third-party VM configuration or software a user chooses to run is entirely on their own and at their own risk.

---

## Complete Step-by-Step Setup Tutorial

### Part 1 - Install CloudPC on the Host PC (GUI Installer)
1. Download **`CloudPC-Installer.exe`** from the **[Releases](https://github.com/funstryy/CloudPC/releases)** page.
2. Double-click **`CloudPC-Installer.exe`**, accept the Administrator prompt, choose your install folder (default `C:\CloudPC`), and click **Install CloudPC**.
   - This automatically extracts the full CloudPC suite, creates Desktop & Start Menu shortcuts, opens all required Windows Defender Firewall ports, checks/enables **Hyper-V**, and launches **`CloudPC-Host.exe`**.
3. If Hyper-V was just enabled, **restart your PC** and then open **CloudPC Host** from your Desktop.

### Part 2 - Create the GPU-Accelerated Cloud PC VM
1. Inside **`CloudPC-Host.exe`**, go to the **VM Setup** tab.
2. Select your **Windows 10 x64 ISO** and choose where to store the virtual disk (recommended: a drive with 60+ GB free, e.g. `D:\CloudPC-VMs`).
3. Click **Create Cloud PC VM**. CloudPC will automatically create the Hyper-V VM, install Windows 10 hands-free, and sync your host GPU drivers into the VM via **GPU-PV**.
4. *(Tip)* If the VM ever stalls on first-boot "Getting ready" with GPU-PV attached, run **`Fix-First-Boot.bat`** to temporarily detach GPU-PV until Windows finishes first boot, then re-attach it.

### Part 3 - Install the Stream Engine Inside the VM
1. Once the VM is running and shows an internal IP in `CloudPC-Host.exe`, click **Install Stream Engine**.
2. CloudPC uses PowerShell Direct to automatically install and configure **Apollo** (low-latency Sunshine fork), **ViGEmBus** (virtual Xbox/PS controller support), and hardware HEVC/H.264 encoding inside the VM.
3. Click **Save Clean Backup** to take a Hyper-V checkpoint so you can reset the VM to a clean state anytime.

### Part 4 - Port Forward Your Router (For Remote Friends)
In your router's Port Forwarding settings, forward the following ports to your **Host PC's local LAN IP** (e.g. `192.168.1.x`):

| Protocol | Ports | Purpose |
| :--- | :--- | :--- |
| **TCP** | `47984`, `47989`, `47990`, `48010` | Apollo / Moonlight Pairing & Control |
| **UDP** | `47998-48010` | Low-Latency Video, Audio & Gamepad Stream |
| **TCP & UDP** | `4780-4786` | Host API, File Drop, Screen Share, FL CO-OP & MIDI Sync |
| **TCP** | `7575` | Reverse USB / Webcam Passthrough |

*(Note: `CloudPC-Host.exe` runs a built-in Relay Bridge that automatically forwards traffic from your Host PC into the Hyper-V VM's internal IP - you only ever port-forward to your Host PC!)*

### Part 5 - Build a Personalized Single-File Client for Your Friend
1. In **`CloudPC-Host.exe`**, open the **App Builder** tab.
2. Customize your friend's **Cloud PC Name**, **Subtitle**, **Theme Accent Color**, **Host Public IP**, and **Secret Token**.
3. Click **Build Client App**. CloudPC compiles a single, standalone **`CloudPC-Client.exe`** with your settings baked in.
4. Send that single `.exe` to your friend.

### Part 6 - Connect from the Client Laptop
1. Your friend double-clicks **`CloudPC-Client.exe`** (no installation needed).
2. Click **Install Viewer** (first time only - downloads Moonlight automatically).
3. Click **Pair** and enter the 4-digit PIN inside the Host's Apollo pairing prompt.
4. Pick a quality preset (**Low**, **Smooth**, or **High**) and click **Launch Cloud PC**!

### Part 7 - Optional: FL Studio CO-OP Setup
- Click **FL CO-OP** in `CloudPC-Host.exe` to enable the 60 Hz multi-cursor transparent overlay so both users can point and click in FL Studio simultaneously.
- For bidirectional MIDI sync, copy `fl-coop/device_FLCoOpSync.py` into FL Studio's `Settings\Hardware\FLCoOpSync\` folder and run **`FLCoOp-MidiBridge.exe`**.

---

## Building from Source
No Visual Studio or `.NET SDK` is needed - Windows includes `csc.exe` out of the box:
```powershell
.\native\build-apps.ps1 -FriendlyName "My Cloud PC" -HostIp "YOUR_PUBLIC_IP" -SecretToken "your-secret-token"
```

---

## Repository Structure
- `Install-CloudPC-Host.bat` - 1-Click elevated Host Installer
- `CloudPC-Host.exe` - Compiled native Host Manager
- `CloudPC-Client.exe` - Compiled generic native Client App
- `FLCoOp-MidiBridge.exe` - Compiled UDP MIDI sync bridge
- `native/` - C# source code (`HostApp.cs`, `ClientApp.cs`, `FLCoOpMidiBridge.cs`), icon generator, manifest, and `build-apps.ps1`
- `scripts/` - PowerShell automation (`install-host.ps1`, `enable-hyperv.ps1`, `create-vm.ps1`, `sync-gpu-drivers.ps1`, `install-engine.ps1`, `guest-setup.ps1`, `fix-first-boot.ps1`, `vm-control.ps1`, `vm-reset.ps1`)
- `fl-coop/` - FL Studio Python MIDI sync controller script

---

## Community & Support

Join our main Discord server (**Paincord**) for CloudPC updates, help, and community discussions:
https://discord.gg/5tRnuD76Gj

---

## License

Copyright (c) 2026 funstryy. **All Rights Reserved.** See [LICENSE](LICENSE) for full terms. You may download and use CloudPC for personal, non-commercial use, but you may not copy, modify, reproduce, redistribute, or create derivative works from this project without explicit written permission.
