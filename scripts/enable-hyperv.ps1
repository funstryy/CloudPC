# enable-hyperv.ps1 - Fast single-batch Hyper-V installer for Windows 10/11 Home & Pro
$ErrorActionPreference = 'Stop'

$isAdmin = ([Security.Principal.WindowsPrincipal] [Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    Write-Output "[ERROR] Administrator privileges are required. Please run CloudPC-Host.exe as Administrator."
    exit 1
}

$os = Get-CimInstance Win32_OperatingSystem
Write-Output "[INFO] Detected OS: $($os.Caption)"

if ($os.Caption -match 'Home') {
    Write-Output "[INFO] Collecting Hyper-V packages for single-batch fast install..."
    $packages = @(Get-ChildItem -Path "$env:SystemRoot\servicing\Packages\*Hyper-V*.mum" -ErrorAction SilentlyContinue)
    if ($packages.Count -eq 0) {
        Write-Output "[ERROR] No Hyper-V servicing packages found."
        exit 1
    }

    # Pass ALL packages in ONE single DISM transaction (4-6x faster than calling DISM 26 times!)
    $dismArgs = New-Object System.Collections.ArrayList
    [void]$dismArgs.Add('/online')
    [void]$dismArgs.Add('/norestart')
    [void]$dismArgs.Add('/quiet')
    foreach ($pkg in $packages) {
        [void]$dismArgs.Add("/add-package:$($pkg.FullName)")
    }

    Write-Output "[FAST DISM] Installing $($packages.Count) Hyper-V packages in one batch..."
    $p1 = Start-Process -FilePath 'dism.exe' -ArgumentList $dismArgs -Wait -PassThru -NoNewWindow
    Write-Output "[INFO] Package batch completed (code $($p1.ExitCode)). Enabling Microsoft-Hyper-V feature..."

    $p2 = Start-Process -FilePath 'dism.exe' -ArgumentList '/online','/enable-feature','/featurename:Microsoft-Hyper-V','/All','/LimitAccess','/NoRestart','/quiet' -Wait -PassThru -NoNewWindow
    if ($p2.ExitCode -eq 3010 -or $p2.ExitCode -eq 0) {
        Write-Output "[SUCCESS] Hyper-V enabled! Click 'Restart PC Now' to finish activation."
        exit 0
    } else {
        Write-Output "[ERROR] DISM enable-feature exited with code $($p2.ExitCode)."
        exit 1
    }
} else {
    Write-Output "[INFO] Enabling Microsoft-Hyper-V-All..."
    Enable-WindowsOptionalFeature -Online -FeatureName Microsoft-Hyper-V-All -All -NoRestart | Out-Null
    Write-Output "[SUCCESS] Hyper-V enabled! Click 'Restart PC Now' to finish activation."
    exit 0
}
