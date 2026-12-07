# fix-first-boot.ps1 - Unsticks Windows 10 "Getting ready" caused by AMD GPU-PV being attached before OOBE finishes
param(
    [string]$VmName = "",
    [int]$GpuPercent = 50
)
$ErrorActionPreference = 'Continue'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Host "[ERROR] Run as Administrator!" -ForegroundColor Red
    exit 1
}

if (-not $VmName) {
    $v = Get-VM | Select-Object -First 1
    if (-not $v) { Write-Host "[ERROR] No Hyper-V VM found." -ForegroundColor Red; exit 1 }
    $VmName = $v.Name
}

Write-Host "=== Unsticking '$VmName' (Preserving your Windows 10 install!) ===" -ForegroundColor Cyan

Write-Host "[1/4] Powering off '$VmName'..." -ForegroundColor Yellow
Stop-VM -Name $VmName -TurnOff -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 2

Write-Host "[2/4] Temporarily detaching RX 5600 XT GPU-PV so Windows finishes 'Getting ready' fast..." -ForegroundColor Yellow
Get-VMGpuPartitionAdapter -VMName $VmName -ErrorAction SilentlyContinue | Remove-VMGpuPartitionAdapter -ErrorAction SilentlyContinue

Write-Host "[3/4] Starting '$VmName' and opening screen — watch it finish into the Desktop (~1-2 min)!" -ForegroundColor Yellow
Start-VM -Name $VmName
Start-Process "$env:SystemRoot\System32\vmconnect.exe" -ArgumentList "localhost `"$VmName`""

Write-Host "`n>>> WAIT until you see the Windows 10 Desktop appear in the VM window, then press ENTER here to re-attach your RX 5600 XT GPU! <<<" -ForegroundColor Green
Read-Host

Write-Host "[4/4] Shutting down cleanly & re-attaching your RX 5600 XT ($GpuPercent% GPU-PV)..." -ForegroundColor Yellow
Stop-VM -Name $VmName -Force -ErrorAction SilentlyContinue
Start-Sleep -Seconds 3

Add-VMGpuPartitionAdapter -VMName $VmName
$scale = [math]::Max(10, [math]::Min(90, $GpuPercent)) / 100.0
$minV = [uint64]80000000; $maxV = [uint64](1000000000 * $scale); $optV = [uint64](100000000 * $scale)
Set-VMGpuPartitionAdapter -VMName $VmName `
    -MinPartitionVRAM $minV -MaxPartitionVRAM $maxV -OptimalPartitionVRAM $optV `
    -MinPartitionEncode $minV -MaxPartitionEncode $maxV -OptimalPartitionEncode $optV `
    -MinPartitionDecode $minV -MaxPartitionDecode $maxV -OptimalPartitionDecode $optV `
    -MinPartitionCompute $minV -MaxPartitionCompute $maxV -OptimalPartitionCompute $optV

Start-VM -Name $VmName
Write-Host "`n[SUCCESS] '$VmName' is now booted with your RX 5600 XT GPU-PV active!" -ForegroundColor Green
Write-Host "Next: Close CloudPC-Host.exe so we can update it with FL CO-OP, then click 'Repair Stream Engine' once!" -ForegroundColor Cyan
pause
