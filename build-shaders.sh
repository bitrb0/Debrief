#!/bin/sh
# Packs shaders/Assets/*.compute into src/Shaders/debrief.shaders, which goes inside Debrief.dll. Only needed after changing a shader.
# Needs the Unity version of the game (6000.3.28f1). UNITY is the path of its Unity.exe. WORK is a folder for Unity's own files, best outside of OneDrive and the like.
set -e
[ -n "$UNITY" ] || { echo "Set UNITY to the Unity.exe of 6000.3.28f1 first."; exit 1; }
HERE="$(cd "$(dirname "$0")" && pwd)"; WORK="${WORK:-$HERE/tmp/shaders}"
mkdir -p "$WORK" "$HERE/src/Shaders"; rm -rf "$WORK/Assets"; cp -r "$HERE/shaders/." "$WORK/"
"$UNITY" -batchmode -nographics -projectPath "$WORK" -buildTarget Win64 -executeMethod Pack.All -logFile "$WORK/build.log" || { grep -E "SHADER|error" "$WORK/build.log"; exit 1; }
grep "SHADER" "$WORK/build.log"; cp "$WORK/Bundle/debrief.shaders" "$HERE/src/Shaders/debrief.shaders"
