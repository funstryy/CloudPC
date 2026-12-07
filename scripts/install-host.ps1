# install-host.ps1 - 1-Click CloudPC Host Installer
# Installs CloudPC to C:\CloudPC, configures Windows Firewall rules, creates Desktop/Start Menu shortcuts,
# checks/enables Hyper-V, and launches CloudPC-Host.exe.
param(
    [string]$InstallDir = 'C:\CloudPC'
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { throw "Please run Install-CloudPC-Host.bat as Administrator!" }

$srcRoot = Split-Path $PSScriptRoot -Parent

Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host "         CloudPC Host - 1-Click Installer            " -ForegroundColor Cyan
Write-Host "=====================================================" -ForegroundColor Cyan
Write-Host ""

# 1. Copy CloudPC files to C:\CloudPC
Write-Host "[1/5] Installing CloudPC files to $InstallDir ..." -ForegroundColor Yellow
New-Item -ItemType Directory -Path "$InstallDir\native","$InstallDir\scripts","$InstallDir\fl-coop" -Force | Out-Null

foreach ($f in @('CloudPC-Host.exe','CloudPC-Client.exe','FLCoOp-MidiBridge.exe','Launch-CloudPC.bat','Fix-First-Boot.bat','README.md')) {
    $p = Join-Path $srcRoot $f
    if (Test-Path $p) { Copy-Item $p "$InstallDir\" -Force }
}
Copy-Item "$srcRoot\native\*" "$InstallDir\native\" -Recurse -Force
Copy-Item "$srcRoot\scripts\*" "$InstallDir\scripts\" -Recurse -Force
Copy-Item "$srcRoot\fl-coop\*" "$InstallDir\fl-coop\" -Recurse -Force

# 2. Create Desktop & Start Menu shortcuts
Write-Host "[2/5] Creating Desktop and Start Menu shortcuts..." -ForegroundColor Yellow
$wsh = New-Object -ComObject WScript.Shell
$ico = Join-Path $InstallDir 'native\cloudpc.ico'
$targetExe = Join-Path $InstallDir 'CloudPC-Host.exe'

foreach ($lnkPath in @(
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'CloudPC Host.lnk'),
    (Join-Path "$env:ProgramData\Microsoft\Windows\Start Menu\Programs" 'CloudPC Host.lnk')
)) {
    try {
        $sc = $wsh.CreateShortcut($lnkPath)
        $sc.TargetPath = $targetExe
        $sc.WorkingDirectory = $InstallDir
        if (Test-Path $ico) { $sc.IconLocation = $ico }
        $sc.Description = 'CloudPC Host Manager'
        $sc.Save()
    } catch {}
}

# 3. Configure Windows Defender Firewall rules for CloudPC
Write-Host "[3/5] Opening Windows Firewall ports for CloudPC streaming & tools..." -ForegroundColor Yellow
$rules = @(
    @{ Name='CloudPC-Apollo-TCP';    Proto='TCP'; Ports='47984,47989,47990,48010' },
    @{ Name='CloudPC-Apollo-UDP';    Proto='UDP'; Ports='47998-48010' },
    @{ Name='CloudPC-Tools-TCP';     Proto='TCP'; Ports='4780-4786,7575' },
    @{ Name='CloudPC-Tools-UDP';     Proto='UDP'; Ports='4780-4786' }
)
foreach ($r in $rules) {
    Remove-NetFirewallRule -DisplayName $r.Name -ErrorAction SilentlyContinue | Out-Null
    New-NetFirewallRule -DisplayName $r.Name -Direction Inbound -Action Allow -Protocol $r.Proto -LocalPort $r.Ports -Profile Any -ErrorAction SilentlyContinue | Out-Null
}

# 4. Check Hyper-V status
Write-Host "[4/5] Checking Hyper-V virtualization status..." -ForegroundColor Yellow
$hv = Get-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -ErrorAction SilentlyContinue
if ($hv -and $hv.State -eq 'Enabled') {
    Write-Host "  [OK] Hyper-V is already enabled!" -ForegroundColor Green
} else {
    Write-Host "  [!] Hyper-V is not enabled yet." -ForegroundColor Yellow
    $ans = Read-Host "  Enable Hyper-V automatically now? (Y/N)"
    if ($ans -match '^[Yy]') {
        & "$InstallDir\scripts\enable-hyperv.ps1"
        Write-Host "  [!] Please RESTART your PC after this finishes, then open 'CloudPC Host' from your Desktop." -ForegroundColor Cyan
    }
}

# 5. Launch CloudPC-Host.exe
Write-Host "[5/5] Launching CloudPC Host..." -ForegroundColor Green
Start-Process $targetExe -WorkingDirectory $InstallDir
Write-Host ""
Write-Host "[SUCCESS] CloudPC Host is installed at $InstallDir!" -ForegroundColor Green
