# build-apps.ps1 - Compiles 100% native Windows desktop apps CloudPC-Host.exe & CloudPC-Client.exe (ZERO browser!)
param(
    [string]$FriendlyName = "My Cloud PC",
    [string]$WelcomeSub = "GPU-Accelerated Gaming & Studio",
    [string]$HostIp = "PENDING_HOST_IP",
    [string]$AppName = "Desktop",
    [string]$SecretToken = "cloudpc",
    [int]$AccentR = 79,
    [int]$AccentG = 140,
    [int]$AccentB = 255,
    [string]$ClientOutPath = "",
    [switch]$ClientOnly
)

$ErrorActionPreference = 'Stop'
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Windows C# compiler not found at $csc"
}

$nativeDir = $PSScriptRoot
$rootDir = Split-Path $nativeDir -Parent
$icoPath = Join-Path $nativeDir 'cloudpc.ico'

if (-not (Test-Path $icoPath)) {
    & (Join-Path $nativeDir 'make-icon.ps1') | Out-Null
}

# 1. Build 100% Native CloudPC-Host.exe (NO browser, NO Node.js!)
if (-not $ClientOnly) {
    $hostOut = Join-Path $rootDir 'CloudPC-Host.exe'
    $hostCs = Join-Path $nativeDir 'HostApp.cs'
    $manifest = Join-Path $nativeDir 'host.manifest'
    & $csc /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:"$icoPath" /win32manifest:"$manifest" /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:"$hostOut" "$hostCs"
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile CloudPC-Host.exe" }
    Write-Output "[OK] Compiled native desktop app: $hostOut"
}

# 2. Build 100% Native Single-File CloudPC-Client.exe (NO browser, NO Tailscale!)
if (-not $ClientOutPath) {
    $ClientOutPath = Join-Path $rootDir 'CloudPC-Client.exe'
}

$tempCs = Join-Path $env:TEMP ("CloudPCClient_" + [guid]::NewGuid().ToString('N') + ".cs")
$clientTemplate = Get-Content (Join-Path $nativeDir 'ClientApp.cs') -Raw -Encoding UTF8
$safeName = $FriendlyName.Replace('\', '\\').Replace('"', '\"')
$safeSub = $WelcomeSub.Replace('\', '\\').Replace('"', '\"')
$safeIp = $HostIp.Replace('\', '\\').Replace('"', '\"')
$safeApp = $AppName.Replace('\', '\\').Replace('"', '\"')
$safeTok = $SecretToken.Replace('\', '\\').Replace('"', '\"')

$clientSrc = $clientTemplate.Replace('__FRIENDLY_NAME__', $safeName).Replace('__WELCOME_SUB__', $safeSub).Replace('__HOST_IP__', $safeIp).Replace('__APP_NAME__', $safeApp).Replace('__SECRET_TOKEN__', $safeTok).Replace('__ACCENT_R__', [string]$AccentR).Replace('__ACCENT_G__', [string]$AccentG).Replace('__ACCENT_B__', [string]$AccentB)
[System.IO.File]::WriteAllText($tempCs, $clientSrc, [System.Text.Encoding]::UTF8)

try {
    & $csc /nologo /codepage:65001 /target:winexe /optimize+ /win32icon:"$icoPath" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /out:"$ClientOutPath" "$tempCs"
    if ($LASTEXITCODE -ne 0) { throw "Failed to compile CloudPC-Client.exe" }
    Write-Output "[OK] Compiled native desktop app: $ClientOutPath"
} finally {
    Remove-Item $tempCs -Force -ErrorAction SilentlyContinue
}
