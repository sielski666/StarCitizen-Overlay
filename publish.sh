#!/usr/bin/env bash
# Builds the overlay app for members: out/OrgBotOverlay.exe (one file, no .NET needed) and OrgBotOverlay-win-x64.zip.
set -euo pipefail
cd "$(dirname "$0")"
RID="${RID:-win-x64}"
rm -rf out "OrgBotOverlay-$RID.zip"
dotnet publish src/OrgBot.Overlay -c Release -r "$RID" --self-contained \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
  -p:DebugType=none -o out
(cd out && zip -qr "../OrgBotOverlay-$RID.zip" .)
echo "Overlay built: out/OrgBotOverlay.exe and OrgBotOverlay-$RID.zip"
