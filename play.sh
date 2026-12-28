#!/usr/bin/env bash
# Builds and starts the game. Arguments are passed to the game, e.g. --selftest=/some/folder
# Uses $GODOT if set, else the Godot .NET build unpacked under tools/.
set -euo pipefail
cd "$(dirname "$0")"
godot="${GODOT:-$(ls -d "$PWD"/tools/Godot_v*_mono_linux_x86_64/Godot_v*_mono_linux.x86_64 2>/dev/null | sort -V | tail -1)}"
if [ ! -x "$godot" ]; then
  echo "Godot not found. Unpack the Linux .NET build into tools/ or set GODOT." >&2
  exit 1
fi
dotnet build game/EmperorGame.csproj -v quiet --nologo
[ -d game/.godot/imported ] || "$godot" --headless --path game --import
exec "$godot" --path game -- "$@"
