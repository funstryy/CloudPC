# CloudPC — Self-Hosted GPU-Accelerated Cloud PC & Studio Collaboration Suite

**CloudPC** is a 100% self-hosted, zero-browser, zero-Tailscale native Windows desktop suite that turns any strong Windows desktop PC into a private, GPU-accelerated Cloud PC for a friend on a low-end laptop — complete with ultra-low-latency streaming, multi-cursor studio collaboration, fast file transfer, screen sharing, and reverse USB/webcam passthrough.

---

## Why CloudPC Was Built

Modern cloud gaming and remote workstation services (Shadow, Parsec Teams, GeForce NOW, etc.) charge steep monthly subscriptions, restrict what software you can install, or throttle studio/DAW workflows. Meanwhile, many people already have a capable desktop PC sitting at home while a friend or collaborator is stuck on a low-end laptop that can't run modern games or heavy DAW projects like FL Studio.

**CloudPC was built to solve that directly:**
- **Zero monthly fees & 100% self-hosted** — runs entirely on your own hardware using Windows Hyper-V GPU Partitioning (**GPU-PV**), so the host user can keep using their desktop normally while the guest gets an invisible, hardware-accelerated Windows 10 VM sharing the host GPU.
- **Zero browser UIs & zero third-party VPNs** — both `CloudPC-Host.exe` and `CloudPC-Client.exe` are lightweight, native C# WinForms desktop executables compiled with Windows' built-in `.NET Framework 4.8` compiler (`csc.exe`) with no Node.js or `.NET SDK` required.
- **Built for both Gaming and Music Production** — includes **FL CO-OP** (60 Hz multi-cursor studio overlay + MIDI bridge sync), **Fast File Drop**, **Low-Lag Screen Share**, and **Reverse USB/Webcam Passthrough** so two people can play games or produce beats together seamlessly.

---

## What's Included (Both Ends)

### 1. Host Side (`CloudPC-Host.exe`)
- **Hyper-V Unlocker & Automated VM Builder (`scripts/enable-hyperv.ps1`, `scripts/create-vm.ps1`):** Enables Hyper-V (even on Windows 10 Home via DISM) and builds a clean, hands-free Windows 10 VM from any Windows 10 ISO with automatic GPU-PV driver syncing (`scripts/sync-gpu-drivers.ps1`).
- **One-Click Stream Engine Installer (`scripts/install-engine.ps1`, `scripts/guest-setup.ps1`):** Uses PowerShell Direct to install and configure **Apollo** (Sunshine fork) + **ViGEmBus** virtual controller driver + hardware HEVC/H.264 low-latency encoding inside the VM automatically.
- **Built-In TCP/UDP Relay Bridge:** Forwards streaming, pairing, file drop, screen share, FL CO-OP, and USB passthrough traffic straight into the Hyper-V VM's internal IP with zero manual NAT headaches.
- **App Builder Studio:** Customize the client's name, subtitle, accent color, host IP, and secret token, then compile a personalized single-file `CloudPC-Client.exe` with one click to send to your friend.
- **Save Clean Backup & Full Reset (`scripts/vm-reset.ps1`):** Take a clean Hyper-V checkpoint of your configured VM and reset back to it anytime.

### 2. Client Side (`CloudPC-Client.exe`)
- **Single-File Native Desktop App:** Zero installation required — your friend just downloads and runs one `.exe`.
- **One-Click Moonlight Setup & Pairing:** Automatically downloads Moonlight, pairs with the host's Apollo server, and launches into the Cloud PC with selectable bandwidth/quality presets (`Low`, `Smooth`, `High`) and dual-monitor support.
- **Fast File Drop:** Drag-and-drop or send/download files directly between the client laptop and the host's shared folder.
- **Low-Lag Screen Share & Reverse USB/Webcam Passthrough:** Share the client's screen or pass through a local webcam/USB device back to the host.

### 3. FL CO-OP Studio Collaboration (`FLCoOp-MidiBridge.exe` & `fl-coop/device_FLCoOpSync.py`)
- **60 Hz Multi-Cursor Overlay:** Transparent click-through overlay allowing two collaborators to point, click, and work together inside FL Studio in real time.
- **Bidirectional MIDI Sync Bridge:** Bridges virtual MIDI ports over UDP (`4786`) alongside the FL Studio Python controller script (`fl-coop/device_FLCoOpSync.py`).

---

## Quick Start

### On the Host PC (Windows 10/11 with a dedicated GPU)
1. Download or clone this repository.
2. Run **`CloudPC-Host.exe`** (as Administrator) or double-click **`Launch-CloudPC.bat`**.
3. Follow the built-in steps: **Enable Hyper-V** → **Create Cloud PC VM** (select your Windows 10 ISO) → **Install Stream Engine**.
4. Open the **App Builder** tab in `CloudPC-Host.exe`, enter your public IP (and forward the required ports on your router), and click **Build Client** to generate a ready-to-run `CloudPC-Client.exe` for your friend.

### On the Client Laptop
1. Run **`CloudPC-Client.exe`**.
2. Click **Install Viewer** (first time only), **Pair**, and **Launch Cloud PC**.

### Building from Source
No Visual Studio or `.NET SDK` is needed — Windows includes `csc.exe` out of the box:
```powershell
.\native\build-apps.ps1 -FriendlyName "My Cloud PC" -HostIp "YOUR_PUBLIC_IP" -SecretToken "your-secret-token"
```

---

## Repository Structure
- `CloudPC-Host.exe` — Compiled native Host Manager
- `CloudPC-Client.exe` — Compiled generic native Client App
- `FLCoOp-MidiBridge.exe` — Compiled UDP MIDI sync bridge
- `native/` — C# source code (`HostApp.cs`, `ClientApp.cs`, `FLCoOpMidiBridge.cs`), icon generator, manifest, and `build-apps.ps1`
- `scripts/` — PowerShell automation for Hyper-V, VM creation, GPU-PV driver sync, Apollo/ViGEmBus setup, first-boot fixes, and VM checkpoint reset
- `fl-coop/` — FL Studio Python MIDI sync controller script
