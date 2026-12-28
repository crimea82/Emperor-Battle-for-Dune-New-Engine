# Emperor engine

A true 3D RTS engine aiming to support the graphics and mechanics of Emperor: Battle for Dune.
Licence: GPL-3.0 (see LICENSE). Needs the user's own game files; no game assets belong in this folder.

- `src/Emperor.Sim`: deterministic simulation (fixed tick, integers only, no engine dependency)
- `tests/Emperor.Sim.Tests`: run with `dotnet test`
- `game/`: Godot 4.8 (.NET) display and controls; it draws simulation state and only changes it through commands
- `reference/`: not in git; clone the third-party projects at the commits listed in the handoff
- `docs/handoff-2026-12-28.md`: goals, decisions, map format findings

## Running

Needs Linux, the .NET 10 SDK and the Linux .NET build of Godot 4.8 (`Godot_v4.8-stable_mono_linux_x86_64.zip` from the
official godotengine/godot releases), unpacked into `tools/` or named by `$GODOT`.

    ./play.sh                          # build and play
    ./play.sh --selftest=/some/folder  # play a scripted game through input events and save screenshots
    dotnet test                        # simulation tests

## Status, 2026-12-28

The first milestone is playable with placeholder shapes, a built-in map and invented stats. The enemy has no AI:
it harvests and shoots at what comes into range.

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
- Every other player is an enemy; there are no alliances.
- Determinism is tested within one process, not yet across machines.

Next: base building and an enemy AI, then the XBF round-trip and importer once the ISOs are available.
