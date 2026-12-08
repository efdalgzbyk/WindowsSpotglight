<#
.SYNOPSIS
    Builds release single-file .exe distributions of WinSpotlight into .\publish\
.PARAMETER Mode
    "Portable" (framework-dependent, ~2 MB), "Standalone" (self-contained, ~70 MB), or "Both" (default).
#>
param(
    [ValidateSet("Portable", "Standalone", "Both")]
    [string]$Mode = "Both"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "src\WinSpotlight\WinSpotlight.csproj"
$publishRoot = Join-Path $repoRoot "publish"

New-Item -ItemType Directory -Force -Path $publishRoot | Out-Null

if ($Mode -in @("Portable", "Both")) {
    $outPortable = Join-Path $publishRoot "portable"
    Write-Host "Publishing Portable single-file WinSpotlight.exe (framework-dependent, win-x64)..." -ForegroundColor Cyan
    dotnet publish $projectPath -c Release -r win-x64 --self-contained false `
        -p:PublishSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $outPortable

    $exe = Join-Path $outPortable "WinSpotlight.exe"
    Write-Host "Created: $exe ($([Math]::Round((Get-Item $exe).Length / 1MB, 2)) MB)" -ForegroundColor Green
}

if ($Mode -in @("Standalone", "Both")) {
    $outStandalone = Join-Path $publishRoot "standalone"
    Write-Host "Publishing Standalone single-file WinSpotlight.exe (self-contained, win-x64)..." -ForegroundColor Cyan
    dotnet publish $projectPath -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $outStandalone

    $exe = Join-Path $outStandalone "WinSpotlight.exe"
    Write-Host "Created: $exe ($([Math]::Round((Get-Item $exe).Length / 1MB, 2)) MB)" -ForegroundColor Green
}
