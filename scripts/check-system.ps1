# check-system.ps1 - Inspects host hardware, Hyper-V, GPU-PV, Tailscale, drives, ISOs, and CloudPC VMs
$ErrorActionPreference = 'SilentlyContinue'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$os = Get-CimInstance Win32_OperatingSystem
$cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
$gpus = @(Get-CimInstance Win32_VideoController | Select-Object Name, DriverVersion, AdapterRAM)

# Check Hyper-V service & module
$vmms = Get-Service -Name vmms -ErrorAction SilentlyContinue
$hyperVInstalled = ($null -ne $vmms)
$hyperVRunning = ($null -ne $vmms -and $vmms.Status -eq 'Running')

# Check partitionable GPUs (requires Admin + Hyper-V)
$partitionableGpus = @()
if ($isAdmin -and $hyperVRunning) {
    try {
        $pg = Get-VMHostPartitionableGpu -ErrorAction SilentlyContinue
        foreach ($g in $pg) {
            $partitionableGpus += [PSCustomObject]@{
                Name = $g.Name
                ValidPartitionCounts = ($g.ValidPartitionCounts -join ',')
            }
        }
    } catch {}
}

# Check drives
$drives = @(Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Free -ne $null } | ForEach-Object {
    [PSCustomObject]@{
        Name   = $_.Name
        Root   = $_.Root
        FreeGB = [math]::Round($_.Free / 1GB, 1)
        UsedGB = [math]::Round($_.Used / 1GB, 1)
    }
})

# Scan Downloads, Desktop, and D:\ folders for Windows ISOs
$isoCandidates = New-Object System.Collections.ArrayList
$searchDirs = @(
    (Join-Path $env:USERPROFILE 'Downloads'),
    (Join-Path $env:USERPROFILE 'Desktop'),
    'D:\',
    'D:\fuck will'
)
$seenIsos = @{}
foreach ($dir in $searchDirs) {
    if ($dir -and (Test-Path -LiteralPath $dir)) {
        $files = Get-ChildItem -LiteralPath $dir -Filter '*.iso' -File -ErrorAction SilentlyContinue
        foreach ($f in $files) {
            if ($f -and -not $seenIsos.ContainsKey($f.FullName)) {
                $seenIsos[$f.FullName] = $true
                [void]$isoCandidates.Add([PSCustomObject]@{
                    Name     = $f.Name
                    Path     = $f.FullName
                    SizeGB   = [math]::Round($f.Length / 1GB, 2)
                    Modified = $f.LastWriteTime.ToString('yyyy-MM-dd HH:mm')
                })
            }
        }
    }
}

# List existing Hyper-V VMs
$vms = @()
if ($isAdmin -and $hyperVRunning) {
    try {
        $allVms = Get-VM -ErrorAction SilentlyContinue
        foreach ($v in $allVms) {
            $gpuAdapters = @(Get-VMGpuPartitionAdapter -VMName $v.Name -ErrorAction SilentlyContinue)
            $dvd = Get-VMDvdDrive -VMName $v.Name -ErrorAction SilentlyContinue | Select-Object -First 1
            $vhd = Get-VMHardDiskDrive -VMName $v.Name -ErrorAction SilentlyContinue | Select-Object -First 1
            $net = Get-VMNetworkAdapter -VMName $v.Name -ErrorAction SilentlyContinue | Select-Object -First 1
            $ipList = @()
            if ($net -and $net.IPAddresses) {
                $ipList = @($net.IPAddresses | Where-Object { $_ -match '^\d+\.\d+\.\d+\.\d+$' -and $_ -notlike '169.254.*' })
            }
            # Fallback: resolve VM IP via ARP table matching VM's MAC address if KVP didn't report IP!
            if ($ipList.Count -eq 0 -and $net -and $net.MacAddress -and $v.State -eq 'Running') {
                $macFormatted = ($net.MacAddress -replace '(..)(?!$)', '$1-').ToUpper()
                $neighbors = Get-NetNeighbor -AddressFamily IPv4 -ErrorAction SilentlyContinue | Where-Object {
                    $_.LinkLayerAddress -and $_.LinkLayerAddress.ToUpper() -eq $macFormatted -and $_.IPAddress -notlike '169.254.*'
                }
                if ($neighbors) {
                    $ipList = @($neighbors | Select-Object -ExpandProperty IPAddress)
                }
            }
            $vms += [PSCustomObject]@{
                Name            = $v.Name
                State           = $v.State.ToString()
                CPUUsage        = $v.CPUUsage
                ProcessorCount  = $v.ProcessorCount
                MemoryAssignedGB = [math]::Round($v.MemoryAssigned / 1GB, 2)
                MemoryStartupGB = [math]::Round($v.MemoryStartup / 1GB, 2)
                Uptime          = $v.Uptime.ToString()
                HasGpuPV        = ($gpuAdapters.Count -gt 0)
                IsoPath         = if ($dvd) { $dvd.Path } else { $null }
                VhdPath         = if ($vhd) { $vhd.Path } else { $null }
                IPs             = $ipList
            }
        }
    } catch {}
}

$result = [PSCustomObject]@{
    isAdmin            = $isAdmin
    osCaption          = $os.Caption
    osVersion          = $os.Version
    isWindowsHome      = ($os.Caption -match 'Home')
    ramGB              = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1)
    cpuName            = $cpu.Name.Trim()
    cpuCores           = $cpu.NumberOfCores
    cpuThreads         = $cpu.NumberOfLogicalProcessors
    gpus               = $gpus
    hyperVInstalled    = $hyperVInstalled
    hyperVRunning      = $hyperVRunning
    partitionableGpus  = $partitionableGpus
    drives             = $drives
    isoCandidates      = $isoCandidates
    vms                = $vms
}

$result | ConvertTo-Json -Depth 6
