# guest-setup.ps1 - Complete 1-Command CloudPC VM Setup (run inside VM in Admin PowerShell)
# Installs: VB-Audio Virtual Cable (fixes red X audio) + Webcam & USB Devices.exe + Apollo Stream Engine + ViGEmBus + RX 5600 XT tuning
# Usage inside VM: irm http://172.25.96.1:4780/guest-setup.ps1 | iex
$ErrorActionPreference = 'Continue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$ProgressPreference = 'SilentlyContinue'

$hostToken = '__SUNSHINE_PASS__'
$gw = (Get-NetIPConfiguration | Where-Object { $_.IPv4DefaultGateway } | Select-Object -First 1).IPv4DefaultGateway.NextHop
$hostBase = if ($gw) { "http://${gw}:4780" } else { "http://172.25.96.1:4780" }

Write-Host "=================================================" -ForegroundColor Cyan
Write-Host "   CloudPC Complete VM Setup (Audio + Mic + Stream)" -ForegroundColor Cyan
Write-Host "=================================================" -ForegroundColor Cyan

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host "[ERROR] Right-click PowerShell -> Run as Administrator inside the VM, then paste the command again!" -ForegroundColor Red
    return
}

$dlDir = "$env:TEMP\CloudPC-Setup"
New-Item -ItemType Directory -Path $dlDir -Force | Out-Null

# 1. Fix VM Audio (pull VBCable.zip directly from Host at LAN speed & install kernel driver!)
Write-Host "`n[1/5] Installing VB-Audio Virtual Cable (fixing red X speaker icon)..." -ForegroundColor Yellow
foreach ($svc in @('AudioEndpointBuilder', 'Audiosrv')) {
    Set-Service -Name $svc -StartupType Automatic -ErrorAction SilentlyContinue
    Start-Service -Name $svc -ErrorAction SilentlyContinue
}
try {
    $vbZip = Join-Path $dlDir 'VBCable.zip'
    $vbDir = Join-Path $dlDir 'VBCable'
    Invoke-WebRequest -Uri "$hostBase/api/files/download?name=VBCable.zip" -Headers @{ 'X-CloudPC-Token' = $hostToken } -OutFile $vbZip -UseBasicParsing
    if (Test-Path $vbDir) { Remove-Item $vbDir -Recurse -Force -ErrorAction SilentlyContinue }
    Expand-Archive -Path $vbZip -DestinationPath $vbDir -Force

    $vbCat = Join-Path $vbDir 'vbaudio_cable64_win7.cat'
    if (Test-Path $vbCat) {
        $sig = Get-AuthenticodeSignature -FilePath $vbCat
        if ($sig.SignerCertificate) {
            $store = New-Object System.Security.Cryptography.X509Certificates.X509Store('TrustedPublisher', 'LocalMachine')
            $store.Open('ReadWrite')
            $store.Add($sig.SignerCertificate)
            $store.Close()
        }
    }
    $vbInf = Join-Path $vbDir 'vbMmeCable64_win7.inf'
    if (Test-Path $vbInf) { pnputil.exe /add-driver "$vbInf" /install 2>$null | Out-Null }
    $vbExe = Join-Path $vbDir 'VBCABLE_Setup_x64.exe'
    if (Test-Path $vbExe) {
        Start-Process -FilePath $vbExe -ArgumentList '-i', '-h' -WorkingDirectory $vbDir -Wait
    }
    Restart-Service -Name Audiosrv -Force -ErrorAction SilentlyContinue
    Write-Host "[OK] VB-Audio Virtual Cable installed — VM audio active!" -ForegroundColor Green
} catch {
    Write-Host "[WARN] Audio driver step note: $($_.Exception.Message)" -ForegroundColor Yellow
}

# 2. Place 'Webcam & USB Devices.exe' onto VM Desktop (pulled directly from Host!)
Write-Host "`n[2/5] Placing 'Webcam & USB Devices.exe' onto Desktop (for Fifine USB Mic)..." -ForegroundColor Yellow
try {
    $desktop = [Environment]::GetFolderPath('Desktop')
    if (-not $desktop -or -not (Test-Path $desktop)) { $desktop = 'C:\Users\Public\Desktop' }
    $vhClient = Join-Path $desktop 'Webcam & USB Devices.exe'
    Invoke-WebRequest -Uri "$hostBase/api/files/download?name=Webcam_USB.exe" -Headers @{ 'X-CloudPC-Token' = $hostToken } -OutFile $vhClient -UseBasicParsing
    Copy-Item -LiteralPath $vhClient -Destination 'C:\Users\Public\Desktop\Webcam & USB Devices.exe' -Force -ErrorAction SilentlyContinue
    Write-Host "[OK] 'Webcam & USB Devices.exe' placed on Desktop!" -ForegroundColor Green
} catch {
    Write-Host "[WARN] USB client download note: $($_.Exception.Message)" -ForegroundColor Yellow
}

# 2b. Install 2-Monitor Virtual Display Driver (MttVDD) + Set Windows to Extend Displays
Write-Host "`n[2.5/5] Configuring 2 Virtual Monitors (Extended Desktop)..." -ForegroundColor Yellow
try {
    $vddZip = Join-Path $dlDir 'VDD-x64.zip'
    $nefZip = Join-Path $dlDir 'nefcon.zip'
    $vddExtract = 'C:\VirtualDisplayDriver'
    $nefExtract = Join-Path $dlDir 'nefcon'

    Invoke-WebRequest -Uri "$hostBase/api/files/download?name=VDD-x64.zip" -Headers @{ 'X-CloudPC-Token' = $hostToken } -OutFile $vddZip -UseBasicParsing
    Invoke-WebRequest -Uri "$hostBase/api/files/download?name=nefcon.zip"  -Headers @{ 'X-CloudPC-Token' = $hostToken } -OutFile $nefZip -UseBasicParsing

    if (-not (Test-Path $vddExtract)) { New-Item -ItemType Directory -Path $vddExtract -Force | Out-Null }
    Expand-Archive -Path $vddZip -DestinationPath $vddExtract -Force
    if (Test-Path $nefExtract) { Remove-Item $nefExtract -Recurse -Force -ErrorAction SilentlyContinue }
    Expand-Archive -Path $nefZip -DestinationPath $nefExtract -Force

    # Set monitor count to 2 in C:\VirtualDisplayDriver\vdd_settings.xml
    $xmlPath = Join-Path $vddExtract 'vdd_settings.xml'
    if (Test-Path $xmlPath) {
        $xmlText = (Get-Content -Path $xmlPath -Raw) -replace '<count>\d+</count>', '<count>2</count>'
        Set-Content -Path $xmlPath -Value $xmlText -Encoding UTF8 -Force
    }

    # Trust MttVDD certificate so install is 100% silent
    $vddCat = Join-Path $vddExtract 'MttVDD.cat'
    if (Test-Path $vddCat) {
        $sig = Get-AuthenticodeSignature -FilePath $vddCat
        if ($sig.SignerCertificate) {
            foreach ($storeName in @('Root', 'TrustedPublisher')) {
                $st = New-Object System.Security.Cryptography.X509Certificates.X509Store($storeName, 'LocalMachine')
                $st.Open('ReadWrite')
                $st.Add($sig.SignerCertificate)
                $st.Close()
            }
        }
    }

    $nefconc = Join-Path $nefExtract 'x64\nefconc.exe'
    $vddInf  = Join-Path $vddExtract 'MttVDD.inf'
    if ((Test-Path $nefconc) -and (Test-Path $vddInf)) {
        $existingVdd = Get-PnpDevice -ErrorAction SilentlyContinue | Where-Object { $_.InstanceId -like 'ROOT\MTTVDD*' -or $_.FriendlyName -like '*Virtual Display Driver*' }
        if (-not $existingVdd) {
            & $nefconc --create-device-node --hardware-id Root\MttVDD --class-name Display --class-guid "{4D36E968-E325-11CE-BFC1-08002BE10318}" 2>$null | Out-Null
        }
        & $nefconc --install-driver --inf-path "$vddInf" 2>$null | Out-Null
    }
    Start-Process 'DisplaySwitch.exe' -ArgumentList '/extend' -ErrorAction SilentlyContinue
    Write-Host "[OK] 2 Virtual Monitors configured & set to Extended Desktop!" -ForegroundColor Green
} catch {
    Write-Host "[WARN] Dual-monitor VDD setup note: $($_.Exception.Message)" -ForegroundColor Yellow
}

# 3. Install Apollo + ViGEmBus if not already present
function Install-FromGitHub($label, $repo, $pattern, $silentArgs) {
    Write-Host "`n[$label] Downloading from GitHub..." -ForegroundColor Yellow
    try {
        $rel = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/latest" -Headers @{ 'User-Agent' = 'CloudPC' }
        $asset = $rel.assets | Where-Object { $_.name -match $pattern } | Select-Object -First 1
        if ($asset) {
            $file = Join-Path $dlDir $asset.name
            Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $file -UseBasicParsing
            Start-Process -FilePath $file -ArgumentList $silentArgs -Wait
            Write-Host "[OK] $label installed." -ForegroundColor Green
        }
    } catch {
        Write-Host "[WARN] $label skipped: $($_.Exception.Message)" -ForegroundColor Yellow
    }
}

$engineDir = @("$env:ProgramFiles\Apollo", "$env:ProgramFiles\Sunshine") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $engineDir) {
    Install-FromGitHub "3/5 Stream Engine (Apollo)" "ClassicOldSong/Apollo" '(?i)apollo.*\.exe$' "/S"
    $engineDir = @("$env:ProgramFiles\Apollo", "$env:ProgramFiles\Sunshine") | Where-Object { Test-Path $_ } | Select-Object -First 1
} else {
    Write-Host "`n[3/5] Apollo Stream Engine already installed ($engineDir)." -ForegroundColor Green
}

if (-not (Get-CimInstance Win32_SystemDriver -Filter "Name='ViGEmBus'" -ErrorAction SilentlyContinue)) {
    Install-FromGitHub "Controller Driver (ViGEmBus)" "nefarius/ViGEmBus" '(?i)vigembus.*\.exe$' "/quiet /norestart"
}

# 4. Tune Apollo for RX 5600 XT + set auto-pair password (STOP service first so creds & apps.json stick!)
Write-Host "`n[4/5] Tuning Apollo for RX 5600 XT (HEVC ultra-low-latency + auto-pair + Screen 1/2)..." -ForegroundColor Yellow
if ($engineDir) {
    $svc = Get-Service | Where-Object { $_.Name -match '(?i)^(apollo|sunshine)' } | Select-Object -First 1
    if ($svc) {
        Stop-Service -Name $svc.Name -Force -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 2
    }
    Stop-Process -Name apollo, sunshine -Force -ErrorAction SilentlyContinue
    Start-Sleep -Seconds 1

    $engineExe = Get-ChildItem -Path $engineDir -Filter '*.exe' -File | Where-Object { $_.Name -match '^(sunshine|apollo)\.exe$' } | Select-Object -First 1
    $confDir = Join-Path $engineDir 'config'
    New-Item -ItemType Directory -Path $confDir -Force | Out-Null
    $conf = @"
sunshine_name = CloudPC
encoder = amdvce
hevc_mode = 2
av1_mode = 0
amd_usage = ultralowlatency
amd_quality = speed
amd_rc = cbr
amd_preanalysis = disabled
amd_vbaq = enabled
amd_enforce_hrd = disabled
fec_percentage = 10
min_threads = 2
max_bitrate = 40000
channels = 2
audio_sink =
headless_mode = enabled
"@
    Set-Content -Path (Join-Path $confDir 'sunshine.conf') -Value $conf -Encoding ASCII -Force

    # Configure Desktop (Dual), Screen 1, and Screen 2 stream targets in apps.json
    $appsJson = @"
{
  "env": {},
  "apps": [
    {
      "name": "Desktop",
      "image-path": "desktop.png"
    },
    {
      "name": "Screen 1",
      "output": "\\\\.\\DISPLAY1",
      "image-path": "desktop.png"
    },
    {
      "name": "Screen 2",
      "output": "\\\\.\\DISPLAY2",
      "image-path": "desktop.png"
    }
  ]
}
"@
    Set-Content -Path (Join-Path $confDir 'apps.json') -Value $appsJson -Encoding UTF8 -Force
    if ($engineExe) {
        Push-Location $engineDir
        & $engineExe.FullName (Join-Path $confDir 'sunshine.conf') --creds cloudpc "$hostToken" 2>$null | Out-Null
        & $engineExe.FullName --creds cloudpc "$hostToken" 2>$null | Out-Null
        Pop-Location

        # Ensure Apollo auto-starts on boot AND drop a 1-click Start-Apollo.bat on Desktop
        if ($svc) {
            Set-Service -Name $svc.Name -StartupType Automatic -ErrorAction SilentlyContinue
            sc.exe failure "$($svc.Name)" reset= 0 actions= restart/3000/restart/3000/restart/3000 2>$null | Out-Null
            Start-Service -Name $svc.Name -ErrorAction SilentlyContinue
        } else {
            # Register startup entry if no Windows service exists
            $runKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run'
            New-ItemProperty -Path $runKey -Name 'ApolloStream' -PropertyType String -Value "`"$($engineExe.FullName)`"" -Force | Out-Null
            Start-Process -FilePath $engineExe.FullName -WorkingDirectory $engineDir -WindowStyle Hidden
        }

        $apolloBat = @"
@echo off
net session >nul 2>&1
if %errorlevel% neq 0 (
    powershell -Command "Start-Process '%~f0' -Verb RunAs"
    exit /b
)
echo Starting / Restarting Apollo Stream Engine...
powershell -NoProfile -Command "`$s = Get-Service | Where-Object { `$_.Name -match '(?i)^(apollo|sunshine)' } | Select-Object -First 1; if (`$s) { Set-Service `$s.Name -StartupType Automatic; Restart-Service `$s.Name -Force; Write-Host '[OK] Service restarted!' -ForegroundColor Green } else { Stop-Process -Name apollo,sunshine -Force -ErrorAction SilentlyContinue; Start-Process '$($engineExe.FullName)' -WorkingDirectory '$engineDir'; Write-Host '[OK] Apollo launched!' -ForegroundColor Green }"
timeout /t 3
"@
        $desk = [Environment]::GetFolderPath('Desktop')
        if ($desk -and (Test-Path $desk)) { Set-Content -Path (Join-Path $desk 'Start-Apollo.bat') -Value $apolloBat -Encoding ASCII }
        Set-Content -Path 'C:\Users\Public\Desktop\Start-Apollo.bat' -Value $apolloBat -Encoding ASCII -ErrorAction SilentlyContinue
        Write-Host "[OK] Apollo configured, auto-start enabled, and 'Start-Apollo.bat' placed on Desktop!" -ForegroundColor Green
    }
}

# 5. Firewall + Zero-Throttling Network + High Performance Power
Write-Host "`n[5/5] Opening VM Firewall ports & applying low-latency tweaks..." -ForegroundColor Yellow
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' -Name 'NetworkThrottlingIndex' -Value 0xffffffff -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
New-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' -Name 'SystemResponsiveness' -Value 0 -PropertyType DWord -Force -ErrorAction SilentlyContinue | Out-Null
netsh advfirewall firewall delete rule name="CloudPC Engine TCP" 2>$null | Out-Null
netsh advfirewall firewall delete rule name="CloudPC Engine UDP" 2>$null | Out-Null
netsh advfirewall firewall add rule name="CloudPC Engine TCP" dir=in action=allow protocol=TCP localport=7575,47984,47989,47990,48010 profile=any | Out-Null
netsh advfirewall firewall add rule name="CloudPC Engine UDP" dir=in action=allow protocol=UDP localport=47998-48010 profile=any | Out-Null
powercfg /setactive SCHEME_MIN 2>$null
powercfg /change standby-timeout-ac 0 2>$null
powercfg /change monitor-timeout-ac 0 2>$null
powercfg /change hibernate-timeout-ac 0 2>$null

Write-Host "`n=================================================" -ForegroundColor Green
Write-Host "   ALL DONE! Audio, Fifine Mic Client & Apollo Ready!" -ForegroundColor Green
Write-Host "   (Reboot the VM once if the speaker icon still shows X)" -ForegroundColor Cyan
Write-Host "=================================================" -ForegroundColor Green
