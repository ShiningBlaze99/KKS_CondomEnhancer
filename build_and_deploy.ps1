# Build KKS_CondomEnhancer and install to ..\BepInEx\plugins\KKS_CondomEnhancer.
# This folder must sit directly under the game folder. Requires the .NET SDK.
$ErrorActionPreference = "Stop"

$Project   = "$PSScriptRoot\KKS_CondomEnhancer\KKS_CondomEnhancer.csproj"
$DeployDir = "$PSScriptRoot\..\BepInEx\plugins\KKS_CondomEnhancer"
$Dll       = "$PSScriptRoot\KKS_CondomEnhancer\bin\Release\KKS_CondomEnhancer.dll"

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error "dotnet was not found. Install the .NET SDK and run this again."
    exit 1
}
if (-not (Test-Path $DeployDir)) { New-Item -ItemType Directory -Force -Path $DeployDir | Out-Null }

Write-Host "Building..." -ForegroundColor Cyan
dotnet build $Project --configuration Release
if ($LASTEXITCODE -ne 0) { Write-Host "Build FAILED. Copy the whole window text back to Claude." -ForegroundColor Red; exit 1 }
if (-not (Test-Path $Dll)) { Write-Host "Not found: $Dll" -ForegroundColor Red; exit 1 }
try {
    Copy-Item $Dll -Destination $DeployDir -Force
    Write-Host "Installed: KKS_CondomEnhancer.dll -> $DeployDir" -ForegroundColor Green
} catch {
    Write-Host "Could not copy the DLL (is the game running?): $_" -ForegroundColor Red
    exit 1
}
Write-Host "Done." -ForegroundColor Green
