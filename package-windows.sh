#!/usr/bin/env bash
# Builds a Windows installer in dist/. Needs makensis (package nsis) and Godot's .NET export templates.
#   ./package-windows.sh              the engine alone, which plays the built-in map; the original files can be added later
#   ./package-windows.sh --with-data  also packs your own copy of the original files from gamedata/: only for yourself, never pass it on
set -euo pipefail
cd "$(dirname "$0")"
suffix=
case "${1:-}" in
  '') ;;
  --with-data) suffix=-PERSONAL-with-game-files ;;
  *) echo "Usage: $0 [--with-data]" >&2; exit 1 ;;
esac
godot="${GODOT:-$(ls -d "$PWD"/tools/Godot_v*_mono_linux_x86_64/Godot_v*_mono_linux.x86_64 2>/dev/null | sort -V | tail -1)}"
[ -x "$godot" ] || { echo "Godot not found. Unpack the Linux .NET build into tools/ or set GODOT." >&2; exit 1; }
command -v makensis >/dev/null || { echo "makensis not found. Install the package nsis." >&2; exit 1; }
[ -z "$suffix" ] || [ -f gamedata/extracted/MODEL0001/Rules.txt ] || { echo "There are no original files in gamedata/extracted; see README.md." >&2; exit 1; }

version="$(git log -1 --format=%cd --date=format:%Y.%m.%d)-$(git rev-parse --short HEAD)"
[ -z "$(git status --porcelain)" ] || version="$version-changed"
mkdir -p dist
stage="$(mktemp -d "$PWD/dist/stage.XXXXXX")" # /tmp can be too small for the game files
trap 'rm -rf "$stage"' EXIT
mkdir "$stage/app"
# Godot reports success even when the .NET part failed, so check for that part.
"$godot" --headless --path game --export-release Windows "$stage/app/EmperorEngine.exe" > "$stage/log" 2>&1 || { cat "$stage/log" >&2; exit 1; }
[ -f "$stage/app/data_EmperorGame_windows_x86_64/EmperorGame.dll" ] || { cat "$stage/log" >&2; exit 1; }
cp LICENSE "$stage/app/LICENSE.txt"
# The licences of Godot and .NET ask for their notices to come along. The runtime's version is the one that was packed.
"$godot" --headless --path game --script "$PWD/packaging/notices.gd" -- "$stage/godot.txt" > "$stage/log" 2>&1 || { cat "$stage/log" >&2; exit 1; }
runtime="$(grep -oP '"Microsoft\.NETCore\.App",?\s*"version":\s*"\K[^"]+|runtimepack\.Microsoft\.NETCore\.App\.Runtime\.win-x64/\K[0-9.]+' "$stage/app/data_EmperorGame_windows_x86_64/EmperorGame.deps.json" | head -1)"
notices="${NUGET_PACKAGES:-$HOME/.nuget/packages}/microsoft.netcore.app.runtime.win-x64/$runtime"
[ -s "$stage/godot.txt" ] && [ -n "$runtime" ] && [ -f "$notices/LICENSE.TXT" ] && [ -f "$notices/THIRD-PARTY-NOTICES.TXT" ] || { echo "The licence notices of Godot or .NET were not found." >&2; exit 1; }
{
  printf 'Emperor engine is free software under the GNU General Public License, version 3; see LICENSE.txt.\nIts source code: https://github.com/crimea82/Emperor-Battle-for-Dune-New-Engine (this build: %s)\n' "$version"
  printf 'Parts are adapted from CorrinoEngine (GPL-3.0), https://github.com/cookgreen/CorrinoEngine\n\nIt contains the following software.\n\n'
  cat "$stage/godot.txt"
  printf '\n.NET %s\n====\n\n' "$runtime"
  cat "$notices/LICENSE.TXT"
  printf '\n\nParts of .NET by others\n=======================\n\n'
  cat "$notices/THIRD-PARTY-NOTICES.TXT"
} > "$stage/app/THIRD-PARTY.txt"
if grep -rlaF "$HOME/" "$stage/app"; then echo "These files contain the path of your home folder; nothing was packed." >&2; exit 1; fi
if [ -n "$suffix" ]; then
  data="$stage/app/gamedata/extracted"
  mkdir -p "$data/MAPS0001"
  # Only what the game reads: models, rules, sound and the multiplayer maps.
  cp -r gamedata/extracted/{3DDATA0001,MODEL0001,SOUND} "$data/"
  if [ -f gamedata/extracted/MISSIONS0001/header.tok ]; then # the campaign
    cp -r gamedata/extracted/MAPS0001/. "$data/MAPS0001/"
    cp -r gamedata/extracted/{CAMPAIGN0001,MISSIONS0001,STRINGS0001} "$data/"
    if [ -d gamedata/extracted/UI0001/SIDEBAR ]; then
      mkdir -p "$data/UI0001/SIDEBAR"
      cp gamedata/extracted/UI0001/SIDEBAR/SIDEBAR1.XBF "$data/UI0001/SIDEBAR/"
    fi
    if [ -d gamedata/extracted/UI0001/FRONTEND ]; then
      mkdir -p "$data/UI0001/FRONTEND"
      cp gamedata/extracted/UI0001/FRONTEND/CAMPAIGN.XBF "$data/UI0001/FRONTEND/"
    fi
  else
    cp -r gamedata/extracted/MAPS0001/'#M'* "$data/MAPS0001/"
  fi
fi
out="$PWD/dist/EmperorEngine-$version$suffix.exe"
makensis -V2 "-DSOURCE=$stage/app" "-DOUTPUT=$out" "-DVERSION=$version" "-DSIZE_KB=$(du -sk "$stage/app" | cut -f1)" packaging/installer.nsi
ls -lh "$out"
