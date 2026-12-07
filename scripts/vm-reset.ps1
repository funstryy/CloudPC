# vm-reset.ps1 - GPU-PV-safe Clean Backup & Instant Full Reset (wipes malware / broken files completely)
param(
    [Parameter(Mandatory=$true)][string]$VmName,
    [Parameter(Mandatory=$true)][ValidateSet('save','reset')][string]$Action
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Output "[ERROR] Must run as Administrator."; exit 1 }

$vm = Get-VM -Name $VmName -ErrorAction SilentlyContinue
if (-not $vm) { Write-Output "[ERROR] Cloud PC '$VmName' not found."; exit 1 }

$vhd = Get-VMHardDiskDrive -VMName $VmName | Select-Object -First 1
if (-not $vhd -or -not (Test-Path $vhd.Path)) {
    Write-Output "[ERROR] Virtual hard disk not found for '$VmName'."
    exit 1
}

$vhdPath = $vhd.Path
$vmDir = Split-Path $vhdPath -Parent
$backupPath = Join-Path $vmDir "$VmName.clean.vhdx"

if ($Action -eq 'save') {
    $wasRunning = ($vm.State -eq 'Running')
    if ($wasRunning) {
        Write-Output "[STEP 1/3] Shutting down '$VmName' cleanly so the backup isn't corrupted..."
        Stop-VM -Name $VmName -Force
        Start-Sleep -Seconds 2
    }

    Write-Output "[STEP 2/3] Saving Clean Backup image -> $backupPath ..."
    $srcFile = Split-Path $vhdPath -Leaf
    Copy-Item -Path $vhdPath -Destination $backupPath -Force
    $sizeGB = [math]::Round((Get-Item $backupPath).Length / 1GB, 2)
    Write-Output "[OK] Clean Backup saved ($sizeGB GB)!"

    if ($wasRunning) {
        Write-Output "[STEP 3/3] Booting '$VmName' back up..."
        Start-VM -Name $VmName
    }
    Write-Output "[SUCCESS] Clean Backup ready! You can now revert '$VmName' to this exact clean state anytime."
    exit 0
}

if ($Action -eq 'reset') {
    if (-not (Test-Path $backupPath)) {
        Write-Output "[ERROR] No Clean Backup exists yet for '$VmName'. Click 'Save Clean Backup' first!"
        exit 1
    }

    Write-Output "[STEP 1/3] Powering off '$VmName' immediately..."
    if ($vm.State -ne 'Off') {
        Stop-VM -Name $VmName -TurnOff -Force
        Start-Sleep -Seconds 2
    }

    Write-Output "[STEP 2/3] Wiping current disk and restoring Clean Backup..."
    Remove-Item -Path $vhdPath -Force -ErrorAction SilentlyContinue
    Copy-Item -Path $backupPath -Destination $vhdPath -Force
    Write-Output "[OK] Disk wiped and restored to Clean Backup!"

    Write-Output "[STEP 3/3] Booting clean '$VmName'..."
    Start-VM -Name $VmName
    Write-Output "[SUCCESS] Full Reset complete! All files/malware wiped — '$VmName' is back to its clean state."
    exit 0
}
