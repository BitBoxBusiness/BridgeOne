#!/bin/bash
# Baut Setup.exe unter Linux. Braucht: dotnet-sdk-10.0, nsis.
set -euo pipefail
cd "$(dirname "$0")"; ROOT=$PWD; STAGE=${STAGE:-$ROOT/out/stage}
rm -rf "$STAGE"; mkdir -p "$STAGE"
dotnet publish src/BridgeOne.csproj -c Release -o "$STAGE"
cp installer/codex-LICENSE.txt installer/codex-NOTICE.txt "$STAGE/"
# WinForms wird nicht benutzt
rm -f "$STAGE"/System.Windows.Forms*.dll "$STAGE"/Microsoft.VisualBasic*.dll "$STAGE"/System.Design*.dll "$STAGE"/WindowsFormsIntegration.dll "$STAGE"/mscordaccore*.dll "$STAGE"/mscordbi.dll "$STAGE"/Microsoft.DiaSymReader*.dll
rm -rf "$STAGE/de" "$STAGE/BridgeOne.deps.json" # ohne deps.json nimmt .NET einfach die vorhandenen Dateien
makensis -V2 -DSTAGE="$STAGE" -DOUT="$ROOT/out/Setup.exe" installer/bridgeone.nsi
sha256sum out/Setup.exe; ls -la out/Setup.exe
