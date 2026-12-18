#!/usr/bin/env bash
# Decompiles Silksong's Assembly-CSharp.dll and searches it for hazard code.
# Usage: ./decompile.sh [keywords-regex]
set -e
KEYS="${1:-salt|frost|muck|maggot|freez}"
GAME="$HOME/Library/Application Support/Steam/steamapps/common/Hollow Knight Silksong/Hollow Knight Silksong.app/Contents/Resources/Data/Managed/Assembly-CSharp.dll"
[ -f "$GAME" ] || { echo "Assembly-CSharp.dll not found. Edit GAME= in this script."; exit 1; }

command -v dotnet >/dev/null || { echo "Install the .NET SDK first: brew install dotnet"; exit 1; }
command -v ilspycmd >/dev/null || dotnet tool install -g ilspycmd
export PATH="$PATH:$HOME/.dotnet/tools"

rm -rf decompiled && mkdir decompiled
ilspycmd -p -o decompiled "$GAME"
echo "Decompiled to ./decompiled  (open it in VS Code to browse)"
grep -rniE "$KEYS" decompiled --include=*.cs | cut -c1-220 > decompiled-hits.txt || true
echo "$(wc -l < decompiled-hits.txt) matching lines saved to decompiled-hits.txt"
