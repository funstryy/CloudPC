# create-vm.ps1 - Builds a FULLY INSTALLED Windows 10 Cloud PC straight from the ISO (no clicking through setup!)
# 1) Applies Windows from the ISO into a VHDX on D:   2) Injects unattend (auto user + auto-login, skips OOBE)
# 3) Injects host RX 5600 XT drivers for GPU-PV      4) Creates + boots the VM   5) Pushes the stream engine in
param(
    [Parameter(Mandatory=$true)][string]$VmName,
    [Parameter(Mandatory=$true)][string]$IsoPath,
    [Parameter(Mandatory=$true)][string]$StorageDir,
    [int]$RamGB = 12,
    [int]$CpuCount = 6,
    [int]$DiskGB = 200,
    [int]$GpuPercent = 50,
    [string]$GuestUser = 'cloudpc',
    [Parameter(Mandatory=$true)][string]$GuestPass,
    [Parameter(Mandatory=$true)][string]$Token
)

$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Write-Output "[ERROR] Must run as Administrator."; exit 1 }
if (-not (Get-Command Get-VM -ErrorAction SilentlyContinue)) {
    Write-Output "[ERROR] Hyper-V is not enabled yet! Unlock Hyper-V on Home, then restart your PC once."
    exit 1
}
if (-not (Test-Path -LiteralPath $IsoPath)) { Write-Output "[ERROR] Windows 10 ISO not found at: $IsoPath"; exit 1 }
if (Get-VM -Name $VmName -ErrorAction SilentlyContinue) {
    Write-Output "[ERROR] A Cloud PC named '$VmName' already exists. Delete it first or pick another name."
    exit 1
}

New-Item -ItemType Directory -Path $StorageDir -Force | Out-Null
Set-VMHost -VirtualHardDiskPath $StorageDir -VirtualMachinePath $StorageDir -ErrorAction SilentlyContinue
$vmDir = Join-Path $StorageDir $VmName
New-Item -ItemType Directory -Path $vmDir -Force | Out-Null
$vhdPath = Join-Path $vmDir "$VmName.vhdx"

$isoMounted = $false
$vhdMounted = $false
try {
    # ---------- 1. Mount ISO & pick Windows 10 Pro ----------
    Write-Output "[STEP 1/7] Opening Windows 10 ISO..."
    $isoImg = Mount-DiskImage -ImagePath $IsoPath -PassThru
    $isoMounted = $true
    Start-Sleep -Seconds 2
    $isoLetter = ($isoImg | Get-Volume).DriveLetter
    $wim = "$($isoLetter):\sources\install.wim"
    if (-not (Test-Path $wim)) { $wim = "$($isoLetter):\sources\install.esd" }
    if (-not (Test-Path $wim)) { throw "No install.wim / install.esd found in the ISO." }

    $images = @(Get-WindowsImage -ImagePath $wim)
    $pick = $images | Where-Object { $_.ImageName -eq 'Windows 10 Pro' } | Select-Object -First 1
    if (-not $pick) { $pick = $images | Where-Object { $_.ImageName -match 'Pro' } | Select-Object -First 1 }
    if (-not $pick) { $pick = $images[0] }
    Write-Output "[OK] Using edition: $($pick.ImageName) (index $($pick.ImageIndex))"

    # ---------- 2. Create & partition the VHDX on D: ----------
    Write-Output "[STEP 2/7] Creating $DiskGB GB virtual disk on $StorageDir ..."
    New-VHD -Path $vhdPath -SizeBytes ($DiskGB * 1GB) -Dynamic | Out-Null
    $diskNum = (Mount-VHD -Path $vhdPath -Passthru | Get-Disk).Number
    $vhdMounted = $true
    Initialize-Disk -Number $diskNum -PartitionStyle GPT

    $efiPart = New-Partition -DiskNumber $diskNum -Size 260MB -AssignDriveLetter
    Format-Volume -Partition $efiPart -FileSystem FAT32 -NewFileSystemLabel 'System' -Confirm:$false | Out-Null
    $winPart = New-Partition -DiskNumber $diskNum -UseMaximumSize -AssignDriveLetter
    Format-Volume -Partition $winPart -FileSystem NTFS -NewFileSystemLabel 'Windows' -Confirm:$false | Out-Null
    Start-Sleep -Seconds 2
    $efiLetter = (Get-Partition -DiskNumber $diskNum -PartitionNumber $efiPart.PartitionNumber).DriveLetter
    $winLetter = (Get-Partition -DiskNumber $diskNum -PartitionNumber $winPart.PartitionNumber).DriveLetter
    $winRoot = "$($winLetter):\"

    # ---------- 3. Apply Windows ----------
    Write-Output "[STEP 3/7] Installing Windows 10 onto the virtual disk (5-10 min, hang tight)..."
    Expand-WindowsImage -ImagePath $wim -Index $pick.ImageIndex -ApplyPath $winRoot | Out-Null
    Write-Output "[OK] Windows 10 files applied."

    Write-Output "[STEP 4/7] Making it bootable (UEFI)..."
    & bcdboot.exe "$($winLetter):\Windows" /s "$($efiLetter):" /f UEFI | Out-Null

    # ---------- 4. Unattend: auto user, auto-login, skip all OOBE screens ----------
    Write-Output "[STEP 5/7] Pre-configuring Windows (auto-login, no setup screens)..."
    $pantherDir = Join-Path $winRoot 'Windows\Panther'
    New-Item -ItemType Directory -Path $pantherDir -Force | Out-Null
    $tz = (Get-TimeZone).Id
    $unattend = @"
<?xml version="1.0" encoding="utf-8"?>
<unattend xmlns="urn:schemas-microsoft-com:unattend" xmlns:wcm="http://schemas.microsoft.com/WMIConfig/2002/State">
  <settings pass="specialize">
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <ComputerName>CLOUDPC-ALIJAH</ComputerName>
      <TimeZone>$tz</TimeZone>
    </component>
    <component name="Microsoft-Windows-Deployment" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <RunSynchronous>
        <RunSynchronousCommand wcm:action="add">
          <Order>1</Order>
          <Path>reg add HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System /v LocalAccountTokenFilterPolicy /t REG_DWORD /d 1 /f</Path>
        </RunSynchronousCommand>
      </RunSynchronous>
    </component>
  </settings>
  <settings pass="oobeSystem">
    <component name="Microsoft-Windows-International-Core" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <InputLocale>en-US</InputLocale>
      <SystemLocale>en-US</SystemLocale>
      <UILanguage>en-US</UILanguage>
      <UserLocale>en-US</UserLocale>
    </component>
    <component name="Microsoft-Windows-Shell-Setup" processorArchitecture="amd64" publicKeyToken="31bf3856ad364e35" language="neutral" versionScope="nonSxS">
      <OOBE>
        <HideEULAPage>true</HideEULAPage>
        <HideOEMRegistrationScreen>true</HideOEMRegistrationScreen>
        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>
        <HideWirelessSetupInOOBE>true</HideWirelessSetupInOOBE>
        <HideLocalAccountScreen>true</HideLocalAccountScreen>
        <ProtectYourPC>3</ProtectYourPC>
      </OOBE>
      <UserAccounts>
        <LocalAccounts>
          <LocalAccount wcm:action="add">
            <Name>$GuestUser</Name>
            <Group>Administrators</Group>
            <Password><Value>$GuestPass</Value><PlainText>true</PlainText></Password>
          </LocalAccount>
        </LocalAccounts>
      </UserAccounts>
      <AutoLogon>
        <Enabled>true</Enabled>
        <Username>$GuestUser</Username>
        <Password><Value>$GuestPass</Value><PlainText>true</PlainText></Password>
        <LogonCount>9999999</LogonCount>
      </AutoLogon>
    </component>
  </settings>
</unattend>
"@
    Set-Content -Path (Join-Path $pantherDir 'unattend.xml') -Value $unattend -Encoding UTF8

    # ---------- 5. Inject host GPU drivers for GPU-PV (before first boot!) ----------
    Write-Output "[STEP 6/7] Injecting your GPU drivers into the Cloud PC..."
    $destRepo = Join-Path $winRoot 'Windows\System32\HostDriverStore\FileRepository'
    New-Item -ItemType Directory -Path $destRepo -Force | Out-Null
    $repoRoot = "$env:SystemRoot\System32\DriverStore\FileRepository"
    $gpuFolders = Get-ChildItem -Path $repoRoot -Directory | Where-Object { $_.Name -match '^(u0|amd|ati|nv|igdlh|iigd)' }
    foreach ($f in $gpuFolders) {
        & robocopy.exe $f.FullName (Join-Path $destRepo $f.Name) /E /MT:16 /R:1 /W:1 /NFL /NDL /NJH /NJS /NC /NS /NP | Out-Null
    }
    foreach ($pat in @('amdxn*.dll','amdihk*.dll','aticfx*.dll','atidxx*.dll','amdvlk*.dll','nvapi*.dll','nvcuda*.dll')) {
        Get-ChildItem -Path "$env:SystemRoot\System32\$pat" -ErrorAction SilentlyContinue | ForEach-Object {
            Copy-Item $_.FullName (Join-Path $winRoot "Windows\System32\$($_.Name)") -Force -ErrorAction SilentlyContinue
        }
    }
    Write-Output "[OK] Injected $(@($gpuFolders).Count) GPU driver package(s)."

    # Turn the FAT32 partition into a real EFI System Partition
    $efiPart | Remove-PartitionAccessPath -AccessPath "$($efiLetter):\" -ErrorAction SilentlyContinue
    $dp = Join-Path $env:TEMP 'cloudpc-esp.txt'
    "select disk $diskNum`r`nselect partition $($efiPart.PartitionNumber)`r`nset id=c12a7328-f81f-11d2-ba4b-00a0c93ec93b override" | Set-Content $dp -Encoding ASCII
    & diskpart.exe /s $dp | Out-Null
    Remove-Item $dp -Force -ErrorAction SilentlyContinue
}
catch {
    Write-Output "[ERROR] Build failed: $($_.Exception.Message)"
    if ($vhdMounted) { Dismount-VHD -Path $vhdPath -ErrorAction SilentlyContinue; $vhdMounted = $false }
    if ($isoMounted) { Dismount-DiskImage -ImagePath $IsoPath -ErrorAction SilentlyContinue | Out-Null; $isoMounted = $false }
    Remove-Item -Path $vmDir -Recurse -Force -ErrorAction SilentlyContinue
    exit 1
}
finally {
    if ($vhdMounted) { Dismount-VHD -Path $vhdPath -ErrorAction SilentlyContinue }
    if ($isoMounted) { Dismount-DiskImage -ImagePath $IsoPath -ErrorAction SilentlyContinue | Out-Null }
}

# ---------- 6. Create the VM ----------
Write-Output "[STEP 7/7] Creating Cloud PC '$VmName' ($RamGB GB RAM, $CpuCount vCPU, $GpuPercent% GPU)..."
$switchObj = Get-VMSwitch -Name "Default Switch" -ErrorAction SilentlyContinue
if (-not $switchObj) { $switchObj = Get-VMSwitch -ErrorAction SilentlyContinue | Select-Object -First 1 }
if ($switchObj) {
    New-VM -Name $VmName -Generation 2 -MemoryStartupBytes ($RamGB * 1GB) -VHDPath $vhdPath -SwitchName $switchObj.Name -Path $vmDir | Out-Null
} else {
    New-VM -Name $VmName -Generation 2 -MemoryStartupBytes ($RamGB * 1GB) -VHDPath $vhdPath -Path $vmDir | Out-Null
}
Set-VM -Name $VmName -ProcessorCount $CpuCount -DynamicMemory:$false -CheckpointType Disabled `
    -AutomaticStopAction ShutDown -AutomaticStartAction Nothing -GuestControlledCacheTypes $true `
    -LowMemoryMappedIoSpace 1GB -HighMemoryMappedIoSpace 32GB
Set-VMFirmware -VMName $VmName -EnableSecureBoot On -SecureBootTemplate MicrosoftWindows
Enable-VMIntegrationService -VMName $VmName -Name 'Guest Service Interface' -ErrorAction SilentlyContinue

try {
    if (Get-VMHostPartitionableGpu -ErrorAction SilentlyContinue) {
        Add-VMGpuPartitionAdapter -VMName $VmName
        $scale = [math]::Max(10, [math]::Min(90, $GpuPercent)) / 100.0
        $minV = [uint64]80000000; $maxV = [uint64](1000000000 * $scale); $optV = [uint64](100000000 * $scale)
        Set-VMGpuPartitionAdapter -VMName $VmName `
            -MinPartitionVRAM $minV -MaxPartitionVRAM $maxV -OptimalPartitionVRAM $optV `
            -MinPartitionEncode $minV -MaxPartitionEncode $maxV -OptimalPartitionEncode $optV `
            -MinPartitionDecode $minV -MaxPartitionDecode $maxV -OptimalPartitionDecode $optV `
            -MinPartitionCompute $minV -MaxPartitionCompute $maxV -OptimalPartitionCompute $optV
        Write-Output "[OK] RX 5600 XT linked ($GpuPercent% share)."
    } else {
        Write-Output "[WARN] Hyper-V reports no partitionable GPU - Cloud PC will use basic graphics."
    }
} catch { Write-Output "[WARN] GPU-PV warning: $($_.Exception.Message)" }

Write-Output "[INFO] Booting Cloud PC for first-time setup (runs hidden)..."
Start-VM -Name $VmName

# ---------- 7. Push stream engine in from the host ----------
& (Join-Path $PSScriptRoot 'install-engine.ps1') -VmName $VmName -GuestUser $GuestUser -GuestPass $GuestPass -Token $Token
exit $LASTEXITCODE
