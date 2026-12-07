# Builds the overlay app for members: out\OrgBotOverlay.exe (one file, no .NET needed) and OrgBotOverlay-win-x64.zip.
param([string]$Runtime = "win-x64")
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot
if (Test-Path out) { Remove-Item out -Recurse -Force }
$zip = "OrgBotOverlay-$Runtime.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
dotnet publish src/OrgBot.Overlay -c Release -r $Runtime --self-contained `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true `
  -p:DebugType=none -o out
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Compress-Archive -Path out\* -DestinationPath $zip
Write-Host "Overlay built: out\OrgBotOverlay.exe and $zip"
