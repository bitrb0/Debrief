#!/bin/sh
# Downloads the Unity and BepInEx reference files that Debrief is compiled against. Run once, from this folder.
set -e
mkdir -p lib/unity lib/bepinex tmp
curl -fsSL -o tmp/unity.zip https://api.nuget.org/v3-flatcontainer/unityengine.modules/2021.3.33/unityengine.modules.2021.3.33.nupkg
curl -fsSL -o tmp/bepinex.zip https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip
unzip -qoj tmp/unity.zip 'lib/netstandard2.0/*.dll' -d lib/unity
unzip -qoj tmp/bepinex.zip BepInEx/core/BepInEx.dll BepInEx/core/0Harmony.dll -d lib/bepinex
rm -r tmp
