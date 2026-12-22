#!/bin/bash
# Baut Setup.exe unter Windows (Git Bash), ohne etwas herunterzuladen.
# Die .NET-Dateien kommen unverändert aus einer vorhandenen BridgeOne-Installation (RUNTIME).
# Braucht: DOTNET (dotnet.exe aus SDK 10), MAKENSIS (makensis.exe), python. WORK muss außerhalb des Projekts liegen.
set -euo pipefail
cd "$(dirname "$0")"; ROOT=$PWD
RUNTIME=${RUNTIME:-$LOCALAPPDATA/Programs/BridgeOne}; WORK=${WORK:?}; STAGE=$WORK/stage
rm -rf "$WORK/src" "$WORK/out" "$STAGE"; mkdir -p "$WORK" "$STAGE" out
cp -r src "$WORK/src"
"$DOTNET" build "$(cygpath -w "$WORK/src/BridgeOne.csproj")" -c Release -p:SelfContained=false -o "$(cygpath -w "$WORK/out")" --nologo -v q
# nur Programmdateien, keine Codex-Ordner, Sicherungen oder das alte Deinstallationsprogramm
find "$RUNTIME" -maxdepth 1 -type f ! -name 'BridgeOne.*' ! -name 'Uninstall.exe' ! -name '*.tmp' -exec cp {} "$STAGE/" \;
cp "$RUNTIME/BridgeOne.runtimeconfig.json" "$WORK/out/BridgeOne.dll" "$WORK/out/BridgeOne.exe" installer/codex-LICENSE.txt installer/codex-NOTICE.txt "$STAGE/"
python installer/deps.py "$(cygpath -w "$STAGE")"
MSYS_NO_PATHCONV=1 "$MAKENSIS" /V2 /INPUTCHARSET UTF8 "/DSTAGE=$(cygpath -w "$STAGE")" "/DOUT=$(cygpath -w "$ROOT/out/Setup.exe")" "$(cygpath -w installer/bridgeone.nsi)"
sha256sum out/Setup.exe "$STAGE/BridgeOne.dll"; ls -la out/Setup.exe
