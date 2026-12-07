# sync-gpu-drivers.ps1 - Copies host GPU DriverStore files into the VM's VHDX so GPU-PV works inside Windows 10
param(
    [Parameter(Mandatory=$true)][string]$VmName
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
if ($vm.State -ne 'Off') {
    Write-Output "[ERROR] VM '$VmName' must be powered OFF before syncing GPU drivers into its disk."
    exit 1
}

$vhd = Get-VMHardDiskDrive -VMName $VmName | Select-Object -First 1
if (-not $vhd -or -not (Test-Path $vhd.Path)) {
    Write-Output "[ERROR] VHDX not found for '$VmName'."
    exit 1
}

Write-Output "[INFO] Mounting VHDX: $($vhd.Path)"
$disk = Mount-VHD -Path $vhd.Path -Passthru
try {
    Start-Sleep -Seconds 2
    $partitions = Get-Partition -DiskNumber $disk.Number | Where-Object { $_.DriveLetter }
    $winDrive = $null
    foreach ($p in $partitions) {
        if (Test-Path "$($p.DriveLetter):\Windows\System32") {
            $winDrive = "$($p.DriveLetter):"
            break
        }
    }

    if (-not $winDrive) {
        Write-Output "[ERROR] Could not find a Windows installation on the VM disk yet. Finish installing Windows 10 first!"
        exit 1
    }

    Write-Output "[INFO] Found VM Windows partition at $winDrive"
    $destRepo = "$winDrive\Windows\System32\HostDriverStore\FileRepository"
    New-Item -ItemType Directory -Path $destRepo -Force | Out-Null

    # Locate host display adapter driver folders (AMD / NVIDIA / Intel)
    $displayDrivers = Get-CimInstance Win32_PnPSignedDriver | Where-Object { $_.DeviceClass -eq 'DISPLAY' -and $_.InfName }
    $copiedCount = 0

    foreach ($drv in $displayDrivers) {
        $infBase = [System.IO.Path]::GetFileNameWithoutExtension($drv.InfName)
        Write-Output "[INFO] Found host display driver: $($drv.DeviceName) ($($drv.InfName))"

        # Match folders in DriverStore\FileRepository matching display drivers (u0*, amd*, nv*, igdlh*, etc.)
        $repoRoot = "$env:SystemRoot\System32\DriverStore\FileRepository"
        $matchingFolders = Get-ChildItem -Path $repoRoot -Directory | Where-Object {
            $_.Name -match '^(u0|amd|ati|nv|igdlh|iigd)'
        }

        foreach ($folder in $matchingFolders) {
            $target = Join-Path $destRepo $folder.Name
            Write-Output "[FAST COPY] $($folder.Name)..."
            & robocopy.exe "$($folder.FullName)" "$target" /E /MT:16 /R:1 /W:1 /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
            $copiedCount++
        }
    }

    # Also copy critical AMD/NVIDIA System32 DLLs if present
    $sys32Dest = "$winDrive\Windows\System32"
    $dllPatterns = @('amdxn*.dll', 'amdihk*.dll', 'aticfx*.dll', 'atidxx*.dll', 'nvapi*.dll', 'nvcuda*.dll')
    foreach ($pat in $dllPatterns) {
        Get-ChildItem -Path "$env:SystemRoot\System32\$pat" -ErrorAction SilentlyContinue | ForEach-Object {
            Copy-Item -Path $_.FullName -Destination (Join-Path $sys32Dest $_.Name) -Force -ErrorAction SilentlyContinue
        }
    }

    Write-Output "[SUCCESS] Synced $copiedCount GPU driver package(s) into '$VmName'! You can now start the VM headless."
} finally {
    Write-Output "[INFO] Dismounting VHDX..."
    Dismount-VHD -Path $vhd.Path -ErrorAction SilentlyContinue
}
exit 0
