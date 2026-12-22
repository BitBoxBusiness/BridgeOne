#!/usr/bin/env python3
"""Schreibt BridgeOne.deps.json passend zu den Dateien im Programmordner.

Ohne diese Datei hält sich BridgeOne.exe für das .NET-Werkzeug "dotnet" und beendet
sich sofort, wenn der Arbeitsordner der Programmordner ist. Das ist bei Verknüpfungen
und beim Doppelklick der Fall. Aufruf: deps.py <Programmordner> [Zieldatei]
"""
import json, struct, sys
from pathlib import Path


def is_managed(file):
    data = file.read_bytes()
    pe = struct.unpack_from("<I", data, 0x3C)[0]
    directories = pe + 24 + (112 if struct.unpack_from("<H", data, pe + 24)[0] == 0x20B else 96)
    return struct.unpack_from("<II", data, directories + 14 * 8)[1] != 0


folder = Path(sys.argv[1])
target = Path(sys.argv[2]) if len(sys.argv) > 2 else folder / "BridgeOne.deps.json"
config = json.loads((folder / "BridgeOne.runtimeconfig.json").read_text("utf-8-sig"))
version = config["runtimeOptions"]["includedFrameworks"][0]["version"]
files = sorted((f for f in folder.glob("*.dll") if f.name != "BridgeOne.dll"), key=lambda f: f.name.lower())
managed = {f.name: {} for f in files if is_managed(f)}
native = {f.name: {} for f in files if f.name not in managed}
if "coreclr.dll" not in native or "hostpolicy.dll" not in native or "System.Private.CoreLib.dll" not in managed:
    sys.exit("Der Programmordner ist unvollständig.")

app, pack = "BridgeOne/1.1.0", f"runtimepack.BridgeOne.Runtime.win-x64/{version}"
name = ".NETCoreApp,Version=v10.0/win-x64"
target.write_text(json.dumps({
    "runtimeTarget": {"name": name, "signature": ""},
    "compilationOptions": {},
    "targets": {name: {
        app: {"dependencies": {pack.split("/")[0]: version}, "runtime": {"BridgeOne.dll": {}}},
        pack: {"runtime": managed, "native": native},
    }},
    "libraries": {
        app: {"type": "project", "serviceable": False, "sha512": ""},
        pack: {"type": "runtimepack", "serviceable": False, "sha512": ""},
    },
}, indent=2), "utf-8")
print(f"{target.name}: {len(managed)} .NET-Dateien, {len(native)} native Dateien")
