<#
.SYNOPSIS
    Cleanly removes all WinSpotlight registry entries, startup links, and %LocalAppData%\WinSpotlight data.
    Useful if WinSpotlight.exe was already deleted manually.
#>
param(
    [switch]$KeepUserData
)

$ErrorActionPreference = "SilentlyContinue"

Write-Host "Stopping any running WinSpotlight instances..." -ForegroundColor Cyan
Get-Process -Name "WinSpotlight" -ErrorAction SilentlyContinue | Stop-Process -Force

Write-Host "Removing Windows Startup, protocol (winspotlight://), .wstheme, and Installed Apps entries..." -ForegroundColor Cyan
Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "WinSpotlight" -Force
Remove-Item -Path "HKCU:\Software\Classes\winspotlight" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Classes\.wstheme" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Classes\WinSpotlight.ThemeFile" -Recurse -Force
Remove-Item -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\WinSpotlight" -Recurse -Force

$shortcuts = @(
    (Join-Path ([Environment]::GetFolderPath("Programs")) "WinSpotlight.lnk"),
    (Join-Path ([Environment]::GetFolderPath("DesktopDirectory")) "WinSpotlight.lnk")
)
foreach ($sc in $shortcuts) {
    if (Test-Path -LiteralPath $sc) { Remove-Item -LiteralPath $sc -Force }
}

if (-not $KeepUserData) {
    $appData = Join-Path $env:LOCALAPPDATA "WinSpotlight"
    if (Test-Path -LiteralPath $appData) {
        Write-Host "Removing $appData..." -ForegroundColor Cyan
        Remove-Item -LiteralPath $appData -Recurse -Force
    }
}

Write-Host "WinSpotlight has been cleanly uninstalled." -ForegroundColor Green
