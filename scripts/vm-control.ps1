# vm-control.ps1 - Start (headless), Stop, ForceStop, Restart, Console, EjectISO, Delete
param(
    [Parameter(Mandatory=$true)][string]$VmName,
    [Parameter(Mandatory=$true)][ValidateSet('start','stop','forcestop','restart','console','ejectiso','delete')][string]$Action
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Output "[ERROR] Must run as Administrator."
    exit 1
}

$vm = Get-VM -Name $VmName -ErrorAction SilentlyContinue
if (-not $vm) {
    Write-Output "[ERROR] VM '$VmName' not found."
    exit 1
}

switch ($Action) {
    'start' {
        Write-Output "[INFO] Starting '$VmName' headlessly in the background (invisible on your screen)..."
        Start-VM -Name $VmName
        Write-Output "[SUCCESS] '$VmName' is now running in the background!"
    }
    'stop' {
        Write-Output "[INFO] Sending clean Windows shutdown to '$VmName' so all files and settings save safely..."
        Stop-VM -Name $VmName
        Write-Output "[SUCCESS] '$VmName' shut down cleanly and saved."
    }
    'forcestop' {
        Write-Output "[INFO] Turning off '$VmName' immediately..."
        Stop-VM -Name $VmName -TurnOff -Force
        Write-Output "[SUCCESS] '$VmName' powered off."
    }
    'restart' {
        Write-Output "[INFO] Restarting '$VmName'..."
        Restart-VM -Name $VmName -Force
        Write-Output "[SUCCESS] '$VmName' restarted."
    }
    'console' {
        Write-Output "[INFO] Opening Hyper-V VMConnect console for '$VmName' (for initial Windows setup)..."
        Start-Process -FilePath "$env:SystemRoot\System32\vmconnect.exe" -ArgumentList "localhost `"$VmName`""
        Write-Output "[SUCCESS] Console window launched."
    }
    'ejectiso' {
        Write-Output "[INFO] Ejecting installation ISO from '$VmName'..."
        Get-VMDvdDrive -VMName $VmName | Set-VMDvdDrive -Path $null
        Write-Output "[SUCCESS] ISO ejected."
    }
    'delete' {
        Write-Output "[INFO] Stopping and deleting '$VmName'..."
        if ($vm.State -ne 'Off') {
            Stop-VM -Name $VmName -TurnOff -Force
        }
        $vhd = Get-VMHardDiskDrive -VMName $VmName | Select-Object -First 1
        Remove-VM -Name $VmName -Force
        if ($vhd -and (Test-Path $vhd.Path)) {
            $dir = Split-Path $vhd.Path -Parent
            Remove-Item -Path $dir -Recurse -Force -ErrorAction SilentlyContinue
        }
        Write-Output "[SUCCESS] '$VmName' and its virtual disk have been deleted."
    }
}
exit 0
