# install-engine.ps1 - Installs/repairs the CloudPC Stream Engine INSIDE the VM from the host (PowerShell Direct, no typing in the VM)
param(
    [Parameter(Mandatory=$true)][string]$VmName,
    [string]$GuestUser = 'cloudpc',
    [Parameter(Mandatory=$true)][string]$GuestPass,
    [Parameter(Mandatory=$true)][string]$Token
)
$ErrorActionPreference = 'Continue'

$vm = Get-VM -Name $VmName -ErrorAction SilentlyContinue
if (-not $vm) { Write-Output "[ERROR] Cloud PC '$VmName' not found."; exit 1 }
if ($vm.State -ne 'Running') {
    Write-Output "[INFO] Starting '$VmName'..."
    Start-VM -Name $VmName
}

$cred = New-Object System.Management.Automation.PSCredential($GuestUser, (ConvertTo-SecureString $GuestPass -AsPlainText -Force))

Write-Output "[INFO] Waiting for Windows inside the Cloud PC to finish booting (first boot can take 3-6 min)..."
$ready = $false
for ($i = 0; $i -lt 120; $i++) {
    try {
        Invoke-Command -VMName $VmName -Credential $cred -ScriptBlock { $true } -ErrorAction Stop | Out-Null
        $ready = $true
        break
    } catch {
        if ($i % 6 -eq 0) { Write-Output "[WAIT] Still booting... ($([int]($i * 5 / 60)) min)" }
        Start-Sleep -Seconds 5
    }
}
if (-not $ready) {
    Write-Output "[ERROR] Couldn't reach Windows inside the Cloud PC after 10 min. Click 'Peek Screen' to see what it's doing, then hit 'Repair Stream Engine'."
    exit 1
}
Write-Output "[OK] Connected to the Cloud PC from the host."

# Give Windows a moment to get network after first login
Start-Sleep -Seconds 15

$scriptText = (Get-Content -Raw -Path (Join-Path $PSScriptRoot 'guest-setup.ps1')).Replace('__SUNSHINE_PASS__', $Token)
Write-Output "[INFO] Installing Stream Engine + controller driver inside the Cloud PC..."
Invoke-Command -VMName $VmName -Credential $cred -ArgumentList $scriptText -ScriptBlock {
    param($s)
    & ([scriptblock]::Create($s))
} 2>&1 | ForEach-Object { Write-Output "  [VM] $_" }

Write-Output "[INFO] Restarting Cloud PC to finish driver setup..."
Restart-VM -Name $VmName -Force
Start-Sleep -Seconds 15
Write-Output "[INFO] Saving automatic Clean Backup restore point..."
& (Join-Path $PSScriptRoot 'vm-reset.ps1') -VmName $VmName -Action save
Write-Output "[SUCCESS] Cloud PC is fully set up with a Clean Backup saved! Build Alijah's app on the 'Alijah's App' tab and send it to him."
exit 0
