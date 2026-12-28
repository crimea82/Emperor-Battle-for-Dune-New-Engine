# Emperor engine

A true 3D RTS engine aiming to support the graphics and mechanics of Emperor: Battle for Dune.
Licence: GPL-3.0 (see LICENSE). Needs the user's own game files; no game assets belong in this folder.

- `src/Emperor.Sim`: deterministic simulation (fixed tick, integers only, no engine dependency)
- `tests/Emperor.Sim.Tests`: run with `dotnet test`
- `reference/`: not in git; clone the third-party projects at the commits listed in the handoff
- `docs/handoff-2026-12-28.md`: goals, decisions, map format findings

## Status, 2026-12-28

Handoff steps 1-4 are done.
xanlib's tests: 74 passed, 1 skipped (these do not use real game files).

The simulation has terrain rules, A* pathfinding, movement with tile occupancy, building placement,
move/attack/harvest/stop orders, the harvester loop, combat and a state hash. It has no production or map loading yet.
C# and Godot 4 are confirmed by the user, provided everything runs on Linux.

Known limits:
- Terrain rules and costs come from CorrinoEngine and are not checked against the game.
- Harvester, unit, weapon and credit numbers are placeholders.
- Two units meeting in a corridor one tile wide block each other until a move order gives up.
- Shots hit instantly: no projectiles, splash, turning or line of sight. Units fire only when standing still.
- Every other player is an enemy; there are no alliances.
- Determinism is tested within one process, not yet across machines.

Next: the Godot display (placeholder shapes work without game files), then the XBF round-trip and importer once the ISOs are available.
