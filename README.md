# Emperor engine

A true 3D RTS engine aiming to support the graphics and mechanics of Emperor: Battle for Dune.
Licence: GPL-3.0 (see LICENSE). Needs the user's own game files; no game assets belong in this folder.

- `src/Emperor.Sim`: deterministic simulation (fixed tick, integers only, no engine dependency)
- `src/Emperor.Assets`: readers for the original game's archives and maps
- `src/Emperor.Import`: command line tool to extract archives and check maps
- `tests/`: run with `dotnet test`; asset tests use made-up files only
- `game/`: Godot 4.8 (.NET) display and controls; it draws simulation state and only changes it through commands
- `reference/`: not in git; clone the third-party projects at the commits listed in the handoff
- `docs/handoff-2026-12-28.md`: goals, decisions, map format findings

## Running

Needs Linux, the .NET 10 SDK and the Linux .NET build of Godot 4.8 (`Godot_v4.8-stable_mono_linux_x86_64.zip` from the
official godotengine/godot releases), unpacked into `tools/` or named by `$GODOT`.

    ./play.sh                          # build and play
    ./play.sh --selftest=/some/folder  # play a scripted game through input events and save screenshots
    dotnet test                        # simulation tests

## Original game files

Kept in `gamedata/`, which git ignores. The archives' `.RFH` indexes and the smaller archives are inside `INSTALL/Game1.cab` on
disc 1 (a normal Microsoft cabinet, `7z x` opens it); the large `.RFD` files are next to it in `INSTALL/DATA`.

    dotnet run --project src/Emperor.Import -- extract <index.RFH> <data.RFD> <target folder>
    dotnet run --project src/Emperor.Import -- maps <folder> [picture folder]

Findings from the real files:
- All 5,081 entries of the nine data archives extract. Compressed entries are an int32 size plus a zlib stream; plain entries have
  no header. ebfd-re's reader skips 6 bytes for both, which corrupts the plain ones.
- All 1,519 XBF files round-trip through xanlib byte for byte.
- All 82 maps parse, use only tile types 0-5 and 7, and match their thumbnails. Records 01 and 05 are still unknown.
- `MODEL0001/Rules.txt` holds the original rules. The game runs at 20 ticks per second (6600 ticks = 5.5 minutes).
- Passable terrain is listed per unit there. The harvester's list has no dustbowl, unlike CorrinoEngine's rules, which we still use.

## Status, 2026-12-28

The first milestone is playable with placeholder shapes, a built-in map and invented stats. The computer
opponent harvests, replaces lost harvesters, builds an army, defends its base and attacks in growing waves.

Handoff steps 1-4 are done.
xanlib's tests: 74 passed, 1 skipped (these do not use real game files).

The simulation has terrain rules, A* pathfinding, movement with tile occupancy, building placement,
move/attack/harvest/stop orders, the harvester loop, combat, unit production with rally points and a state hash.
Buildings cannot be constructed during a game yet, and there is no map loading.
C# and Godot 4 are confirmed by the user, provided everything runs on Linux.

Known limits:
- Terrain rules and costs come from CorrinoEngine and are not checked against the game.
- Prices are paid gradually during production; whether Emperor does the same is not checked.
- Harvester, unit, weapon, price and credit numbers are placeholders.
- Two units meeting in a corridor one tile wide block each other until a move order gives up.
- Shots hit instantly: no projectiles, splash, turning or line of sight. Units fire only when standing still.
- The computer opponent sees the whole map, sends its waves without regrouping, and has one difficulty (`ComputerSettings`).
- Every other player is an enemy; there are no alliances.
- Determinism is tested within one process, not yet across machines.

Next: use the original rules and maps in the game, show the original models, and base building.
