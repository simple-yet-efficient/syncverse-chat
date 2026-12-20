#!/usr/bin/env bash
# Licence-free compile check + EditMode test run for com.syncverse.chat, using the Roslyn compiler, the managed Unity
# assemblies and the .NET runtime inside the GameCI editor image. No Unity project, no licence.
#
#   docker run --rm -v "$PWD:/pkg" -v "/path/to/syncverse-unity:/sdk" -w /pkg \
#       unityci/editor:ubuntu-6000.3.30f1-webgl-4 bash "Tools~/compile-check.sh"
#
# The 2021.3 image works too (defines follow the ugui version found in the image). Output goes to Tools~/out
# (ignored by Unity and git). It compiles every assembly of the package for the WebGL and Standalone players and for
# the editor, then runs Tests/Editor with a tiny NUnit-attribute runner. It cannot catch Unity-only problems
# (serialization, lifecycle order, IL2CPP stripping, UI layout): those need the editor.
set -euo pipefail
U=/opt/unity/Editor/Data
SDK=${SDK:-/sdk}
OUT="Tools~/out"
rm -rf "$OUT"; mkdir -p "$OUT"
CSC=("$U/NetCoreRuntime/dotnet" "$U/DotNetSdkRoslyn/csc.dll" -nologo -noconfig -nostdlib -langversion:9.0 -warnaserror- -nowarn:CS0649,CS0169,CS0414,CS1591,CS0618)
BASE=(-r:"$U/NetStandard/ref/2.1.0/netstandard.dll")
for f in "$U"/NetStandard/compat/2.1.0/shims/netfx/*.dll; do [ -f "$f" ] && BASE+=(-r:"$f"); done
ENGINE=(); for f in "$U"/Managed/UnityEngine/UnityEngine.*Module.dll; do ENGINE+=(-r:"$f"); done
EDITOR=(); for f in "$U"/Managed/UnityEngine/UnityEditor.*Module.dll; do EDITOR+=(-r:"$f"); done
NEWTON="$U/Managed/Newtonsoft.Json.dll"
# Unity 6 images ship NUnit as a built-in package; 2021.3 images do not (pass one with -e NUNIT=/path/in/container).
NUNIT=${NUNIT:-$U/Resources/PackageManager/BuiltInPackages/com.unity.ext.nunit/net40/unity-custom/nunit.framework.dll}
UGUI="$U/Resources/PackageManager/BuiltInPackages/com.unity.ugui"
UGUI_VERSION=$(grep -o '"version": *"[^"]*"' "$UGUI/package.json" | head -1 | grep -o '[0-9][0-9.]*')
if [[ "$UGUI_VERSION" == 2.* ]]; then
  VERSION_DEFINES="UNITY_6000_0_OR_NEWER;UNITY_2023_1_OR_NEWER;UNITY_2022_3_OR_NEWER;UNITY_2022_2_OR_NEWER;UNITY_2022_1_OR_NEWER;UNITY_2021_3_OR_NEWER"
else
  VERSION_DEFINES="UNITY_2021_3_OR_NEWER;UNITY_2021_3"
fi
COMMON="$VERSION_DEFINES;UNITY_2021_2_OR_NEWER;UNITY_2021_1_OR_NEWER;UNITY_2020_1_OR_NEWER;UNITY_2019_4_OR_NEWER;CSHARP_7_3_OR_NEWER;NET_STANDARD_2_0;NET_STANDARD;NET_STANDARD_2_1"
echo "image ugui $UGUI_VERSION"

cs () { find "$@" -name '*.cs' 2>/dev/null | sort; }

build () { # name defines: compiles the whole package for one configuration
  local cfg=$1 defs=$2; shift 2
  local d="$OUT/$cfg"; mkdir -p "$d"
  local refs=("${BASE[@]}" "${ENGINE[@]}" "$@")
  echo "== $cfg: SyncVerse (dependency, from $SDK)"
  "${CSC[@]}" -t:library -unsafe -define:"$defs" -out:"$d/SyncVerse.dll" "${refs[@]}" -r:"$NEWTON" \
    $(cs "$SDK/Runtime" "$SDK/ThirdParty/SimpleWebTransport/Runtime")
  echo "== $cfg: UnityEngine.UI"
  "${CSC[@]}" -t:library -define:"$defs" -out:"$d/UnityEngine.UI.dll" "${refs[@]}" \
    $(if [ -d "$UGUI/Runtime/UGUI" ]; then cs "$UGUI/Runtime/UGUI"; else cs "$UGUI/Runtime"; fi)
  echo "== $cfg: SyncVerse.Chat"
  "${CSC[@]}" -t:library -define:"$defs" -out:"$d/SyncVerse.Chat.dll" "${refs[@]}" -r:"$d/SyncVerse.dll" \
    $(find Runtime -name '*.cs' -not -path 'Runtime/UGUI/*' -not -path 'Runtime/UIToolkit/*' | sort)
  echo "== $cfg: SyncVerse.Chat.UGUI"
  "${CSC[@]}" -t:library -define:"$defs" -out:"$d/SyncVerse.Chat.UGUI.dll" "${refs[@]}" -r:"$d/SyncVerse.dll" -r:"$d/SyncVerse.Chat.dll" -r:"$d/UnityEngine.UI.dll" \
    $(cs Runtime/UGUI)
  echo "== $cfg: SyncVerse.Chat.UIToolkit"
  "${CSC[@]}" -t:library -define:"$defs" -out:"$d/SyncVerse.Chat.UIToolkit.dll" "${refs[@]}" -r:"$d/SyncVerse.dll" -r:"$d/SyncVerse.Chat.dll" \
    $(cs Runtime/UIToolkit)
  echo "== $cfg: sample (Samples~/ChatDemo)"
  "${CSC[@]}" -t:library -define:"$defs" -out:"$d/ChatDemo.dll" "${refs[@]}" -r:"$d/SyncVerse.dll" -r:"$d/SyncVerse.Chat.dll" \
    -r:"$d/SyncVerse.Chat.UGUI.dll" -r:"$d/SyncVerse.Chat.UIToolkit.dll" -r:"$d/UnityEngine.UI.dll" $(cs "Samples~/ChatDemo")
}

build player-webgl "$COMMON;UNITY_WEBGL"
build player-standalone "$COMMON;UNITY_STANDALONE;UNITY_STANDALONE_LINUX;ENABLE_MONO"
build editor "$COMMON;UNITY_WEBGL;UNITY_EDITOR;UNITY_EDITOR_LINUX;ENABLE_MONO;UNITY_INCLUDE_TESTS" "${EDITOR[@]}"
E="$OUT/editor"
# The panels build on the SDK's editor kit (SyncVerse.Editor grants this package its internals).
echo "== editor: SyncVerse.Editor (dependency, from $SDK)"
"${CSC[@]}" -t:library -define:"$COMMON;UNITY_EDITOR" -out:"$E/SyncVerse.Editor.dll" "${BASE[@]}" "${ENGINE[@]}" "${EDITOR[@]}" \
  -r:"$E/SyncVerse.dll" -r:"$NEWTON" $(cs "$SDK/Editor")
echo "== editor: SyncVerse.Chat.Editor"
"${CSC[@]}" -t:library -define:"$COMMON;UNITY_EDITOR" -out:"$E/SyncVerse.Chat.Editor.dll" "${BASE[@]}" "${ENGINE[@]}" "${EDITOR[@]}" \
  -r:"$E/SyncVerse.dll" -r:"$E/SyncVerse.Chat.dll" -r:"$E/SyncVerse.Chat.UGUI.dll" -r:"$E/SyncVerse.Chat.UIToolkit.dll" -r:"$E/UnityEngine.UI.dll" -r:"$E/SyncVerse.Editor.dll" $(cs Editor)
if [ ! -f "$NUNIT" ]; then echo "COMPILE OK (tests skipped: no nunit.framework.dll in this image; set NUNIT)"; exit 0; fi
echo "== editor: SyncVerse.Chat.Tests.Editor"
"${CSC[@]}" -t:library -define:"$COMMON;UNITY_EDITOR;UNITY_INCLUDE_TESTS" -out:"$E/SyncVerse.Chat.Tests.Editor.dll" "${BASE[@]}" "${ENGINE[@]}" "${EDITOR[@]}" \
  -r:"$E/SyncVerse.dll" -r:"$E/SyncVerse.Chat.dll" -r:"$E/SyncVerse.Editor.dll" -r:"$E/SyncVerse.Chat.Editor.dll" -r:"$NUNIT" $(cs Tests/Editor)
echo "COMPILE OK"

echo "== EditMode tests (outside the editor)"
"${CSC[@]}" -t:exe -out:"$E/Runner.dll" "${BASE[@]}" "Tools~/TestRunner/Runner.cs"
NET=$(ls "$U/NetCoreRuntime/shared/Microsoft.NETCore.App" | head -1)
printf '{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"%s"},"rollForward":"LatestMajor"}}' "$NET" > "$E/Runner.runtimeconfig.json"
cp "$NUNIT" "$E/"
"$U/NetCoreRuntime/dotnet" "$E/Runner.dll" "$E/SyncVerse.Chat.Tests.Editor.dll" "$U/Managed/UnityEngine"
echo "TESTS OK"
