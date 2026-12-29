# Emperor engine

A true 3D RTS engine aiming to support the graphics and mechanics of Emperor: Battle for Dune.
Licence: GPL-3.0 (see LICENSE). Needs the user's own game files; no game assets belong in this folder.

- `src/Emperor.Sim`: deterministic simulation (fixed tick, integers only, no engine dependency)
- `src/Emperor.Assets`: readers for the original game's archives, maps and rules, and a skirmish built from them
- `src/Emperor.Import`: command line tool to extract archives, check maps and rules, and let the computer play itself
- `tests/`: run with `dotnet test`; asset tests use made-up files only
- `game/`: Godot 4.8 (.NET) display and controls; it draws simulation state and only changes it through commands
- `reference/`: not in git; clone the third-party projects at the commits listed in the handoff
- `docs/handoff-2026-12-28.md`: goals, decisions, map format findings

## Running

Development needs Linux, the .NET 10 SDK and the Linux .NET build of Godot 4.8 (`Godot_v4.8-stable_mono_linux_x86_64.zip` from the
official godotengine/godot releases), unpacked into `tools/` or named by `$GODOT`.

    ./play.sh                          # build and play: a menu for house, opponent and map if the original files are there, else the built-in map
    ./play.sh --house=ordos --enemy=atreides   # skip the menu; any of atreides, harkonnen, ordos (also against itself)
    ./play.sh --fullscreen             # or --window; F11 switches while playing, and the choice is remembered
    ./play.sh --base                   # start with a whole base instead of just a construction vehicle
    ./play.sh --tech=3                 # limit both sides to a tech level, 1 to 8 (original maps)
    ./play.sh --map=M14                # any multiplayer map, or --map=builtin
    ./play.sh --selftest=/some/folder  # play a scripted game through input events and save screenshots
                                       # (add --parts=builtin, original, construction, aircraft, carryalls, mending, damage, shots, sound, houses, shields, deviator, promotions or screen for some of it)
    dotnet test                        # simulation tests

## Windows

`./package-windows.sh` builds an installer for 64-bit Windows in `dist/`, on Linux. It brings everything it needs, .NET included, installs for the
current user only and adds a start menu entry and an uninstaller. It is not signed, so Windows warns about an unknown publisher.

    ./package-windows.sh               # the engine alone, with the built-in map
    ./package-windows.sh --with-data   # with your own original files from gamedata/, for your own computers only: never pass this one on

To build it you need `makensis` (`sudo apt install nsis`) and, from the same Godot release, `Godot_v4.8-stable_mono_export_templates.tpz`: a zip file whose
`templates/version.txt` and `templates/windows_release_x86_64*.exe` go to `~/.local/share/godot/export_templates/4.8.stable.mono/`.

It starts in full screen, where the mouse stays inside so that the map scrolls at every edge. F11 or Alt+Enter switches to a window and back,
Esc opens the menu with the way out. From 900 pixels of height on, text and buttons grow with the window.

The installed game looks for the original files in `gamedata\extracted` next to `EmperorEngine.exe`, by default in
`%LOCALAPPDATA%\Programs\EmperorEngine`. Uninstalling removes that folder too. For error messages and options start `EmperorEngine.console.exe`,
with options after `--`, such as `EmperorEngine.console.exe -- --map=M14`.

## Original game files

The original maps, rules, models and textures are not part of this repository and must not be added to it or passed on. Without them
you can still play the built-in map. With your own copy of the game you can import them from its discs.

### Importing from your own discs

You need **disc 1**, for more music also discs 2 to 4, `7z` (`sudo apt install 7zip` on Ubuntu and Debian) and about 1.7 GB of space. Nothing on the disc has to be
installed or run. Tried with ISO images of the English version; other versions may be laid out differently.

1. In the project folder, unpack the installer files from the image. Replace the path with that of your own disc 1 image:

       7z x /path/to/disc1.iso -ogamedata/disc1 INSTALL -r

   With a real disc, copy its `INSTALL` folder to `gamedata/disc1/INSTALL` instead.

2. Unpack the cabinet that holds the archives' indexes and the smaller archives:

       7z x gamedata/disc1/INSTALL/Game1.cab -ogamedata/cab

3. Extract the three archives that the game uses: models and textures, maps, and rules.

       dotnet run --project src/Emperor.Import -- extract gamedata/cab/data/3DDATA0001.RFH gamedata/disc1/INSTALL/DATA/3DDATA0001.RFD gamedata/extracted/3DDATA0001
       dotnet run --project src/Emperor.Import -- extract gamedata/cab/data/MAPS0001.RFH gamedata/disc1/INSTALL/DATA/MAPS0001.RFD gamedata/extracted/MAPS0001
       dotnet run --project src/Emperor.Import -- extract gamedata/cab/data/MODEL0001.RFH gamedata/cab/data/MODEL0001.RFD gamedata/extracted/MODEL0001

   They should report 3749, 533 and 2 entries, with 0 failed.

4. Check the maps. The third line from the end should say `82 maps, 0 failed`:

       dotnet run --project src/Emperor.Import -- maps gamedata/extracted/MAPS0001

5. For sound, copy the sound archives and their lists. Without them the game is silent.

       mkdir -p gamedata/extracted/SOUND
       cp gamedata/disc1/INSTALL/DATA/SFX/AUDIO.BAG gamedata/disc1/INSTALL/DATA/DIALOG/DIALOG.BAG gamedata/extracted/SOUND/
       cp gamedata/disc1/INSTALL/DATA/MUSIC/music.bag gamedata/extracted/SOUND/MUSIC1.BAG
       cp -r gamedata/cab/data/Sfx gamedata/cab/data/Dialog gamedata/cab/data/Music gamedata/extracted/SOUND/

   Disc 1 has only two pieces of in-game music for each house; ten more are on disc 2 (Atreides), 3 (Harkonnen) and 4 (Ordos):

       for n in 2 3 4; do 7z e /path/to/disc$n.iso -so MUSIC.BAG > gamedata/extracted/SOUND/MUSIC$n.BAG; done

   `dotnet run --project src/Emperor.Import -- sounds gamedata/extracted` checks them; it should name no missing sounds.

6. Start the game with `./play.sh`. It finds the files by itself and opens a menu for the first game.

Folder and file names are case-sensitive; the game looks for exactly `gamedata/extracted/3DDATA0001`, `MAPS0001` and `MODEL0001`.
Afterwards `gamedata/disc1` and `gamedata/cab` can be deleted. Git ignores everything in `gamedata/`.

### What we know about them

Findings from the real files:
- The BAG archives hold plain samples, IMA ADPCM and MP3. `Sfx.txt`, `UIDialog.txt` and `Music.txt` say what is played when. Guns
  sound under their name in the rules, units answer under theirs. Steps, building noises and explosions are cues in the models' effect
  data; about 40% of those name something the lists do not have. We try such names without the house and number; about 30% of all cues remain silent.
- All 5,081 entries of the nine data archives extract. Compressed entries are an int32 size plus a zlib stream; plain entries have
  no header. ebfd-re's reader skips 6 bytes for both, which corrupts the plain ones.
- All 1,519 XBF files round-trip through xanlib byte for byte.
- All 82 maps parse and use only tile types 0-5 and 7; the two compared with their thumbnails match. Record 01 is the height of every
  tile corner, 05 holds named points in game units (the `Base` ones are the start positions). Some maps have unexplained data after 05.
- `MODEL0001/Rules.txt` holds the original rules. The game runs at 20 ticks per second (6600 ticks = 5.5 minutes).
- One tile is 32 game units; ranges are in tiles, speeds in game units per tick. Passable terrain is listed per unit, and almost no
  ground unit may enter a dustbowl.
- Our own model reader gives the same part, vertex, face, key and shape totals as xanlib for the 1,271 models of `3DDATA0001`, and
  reads all 2,460 pictures there. `Emperor.Import models <folder>` prints the totals.
- Models are left-handed with 32 units per tile and face -Z. In 26 unit models the parts named "right" lie at -X, in 4 at +X.
- `MODEL0001/ArtIni.txt` names the model of each unit and building. `_H0` is the detailed, undamaged one.
- Animations are named frame ranges in the model's effect data, played at one frame per tick.
- Pure blue in textures marked `=` takes the player's colour, magenta is see-through, `!` marks glowing ones. Parts named `#...` are
  helpers and `?...` appear only in special states. These readings are inferred from how the models look.
- Vertex animations come with a table that says which shape belongs to which frame; the numbers in front of the shapes do not.
- The ground: a map's `test.xbf` holds, behind its records, a normal model of the terrain with repeating textures (32 units per tile,
  rows of tiles towards -Z). `test.CPT` is a 2048 x 2048 DXT3 tint and `texture.dat` a shade picture of the same size, both 8 pixels per
  tile. Colour = texture * mix(white, tint, tint alpha) * (ambient + sun * (1 - shade)). `test.CPF` is the finished ground without the
  texture at 1 pixel per tile; the formula matches it within about 10% for all 22 different light setups.
- `test.lit`: direction to the sun, ambient and sun colour for objects, then the same two for the ground (some files leave part of it out).
- Building footprints are drawn in `Occupy` rows. We treat `b` as solid and s, d, p, n as open; that reading is a guess.

## Status, 2026-12-29

Playable on the original multiplayer maps with the original unit, weapon and building values, as Atreides, Harkonnen or Ordos against a computer of any house,
with the original animated models, terrain and light. Both sides start
with a construction vehicle, a few soldiers and 5000 credits (`./play.sh --base` starts with a whole base). The computer can play itself on all 34 multiplayer maps;
of 33 matches Atreides against Harkonnen, 27 have a winner within 20 minutes. On M45, M47, M48, M50 and M51 neither side finds any spice to harvest. The computer
opponent builds its base, harvests, replaces lost harvesters and a lost construction yard, repairs damaged buildings and defends its base.
While its army keeps up with the enemy's it saves for more harvesters, a second refinery, upgrades and the starport for the strongest tanks.
It attacks when it is stronger, gathers its units on the way and goes for production buildings first. Badly damaged vehicles go home if
they can recover there: the Ordos by themselves, the Atreides with a repair vehicle.
Aircraft raid where the least can shoot back.

Handoff steps 1-4 are done.
xanlib's tests: 74 passed, 1 skipped (these do not use real game files).

The simulation has terrain rules, A* pathfinding, movement with tile occupancy, building placement,
move/attack/harvest/stop orders, the harvester loop, combat, unit production with rally points, base construction,
power, turrets, construction vehicles that deploy and pack up again, repairing and selling buildings, upgrades, tech levels, aircraft with helipads, carryalls, repair vehicles, shots with a flight time, and a state hash.
C# and Godot 4 are confirmed by the user, provided everything runs on Linux.

Known limits:
- Turrets that turn all the way round in the rules (APC, Mongoose, air defence drones, Gunship, all gun turrets) turn at the original's speed and
  fire once they point at the target. We take `TurretYRotationAngle` for degrees per tick; the tolerance of 5 degrees is ours. The other
  vehicles turn as a whole, at once. Barrels do not go up and down, and second weapons do not turn.
- Models: only the most detailed version is drawn. Parts with separate rotation/scale/move keys stay still.
  Vertex animation jumps from shape to shape instead of blending.
- Some types have no `_H0` model in the archives read so far (silos, `HKRepairPad`, `ORHelipad`); they keep placeholder shapes.
- Damage: below two thirds and one third of its health a building switches to the original's damaged models (`_H1`, `_H2`), and most
  collapse with their `_H3` animation. Flames and smoke rise where helper points in the models are named `#fire`, `#flame`, `#smoke` or
  `#chimney`. The two limits, the size of the flames and how they move are ours. Vehicles burn below one third; the infantry's blood is not shown.
- Shots: rockets, shells, plasma and sonic waves fly at the original's speed and do their damage on arrival. Homing ones follow their target;
  the others can miss one that drives on, and then hit whichever enemy is there. Guns that the rules give speed -1 still hit at once and
  are drawn as a line. Ours are: the speed and arc of lobbed shells (16 units per tick; the original uses gravity), how close counts as
  a hit (3/4 tile), larger hits (three times, up to 1.5 tiles), the size limit on muzzle flashes, explosions at double speed, and the look of flames and smoke trails.
- Blasts use the original radius and the original's half damage to the shooter's own side. Unless the rules say otherwise the damage falls with
  distance; that it does so evenly, down to nothing at the edge, is ours, and so is sparing the shooter itself. The computer
  opponent does not take blasts into account. It hardly matters: in 68 self-play games its own units took about 2% as much blast damage as the
  enemy's, and a version that aimed its blasts with care won no more often (22 to 24), so that was left out.
- How spice looks is our own: an orange tint made with `spicetga_32.tga`. Spice mounds, dust and fog are not shown, and some terrain
  faces carry flags that we do not understand and ignore.
- Movement costs per terrain come from CorrinoEngine and are not checked against the game.
- Not used from the original rules yet: abilities, and weapons that need infantry to dig in (the Kindjal's big gun).
- Repair speed (12 health every 10 ticks) is the original `RepairRate`. Found no prices in the rules, so these are ours: a full repair costs
  half the building's price, and selling returns half of it in proportion to health, after 3 seconds. Few original models have a `Sell`
  animation; the others show their construction backwards.
- Shields and self-repair: the Ordos vehicles regain 1 point of each per tick, as the rules say. We let that go on under fire, and let a
  shield take damage as the unit's armour would; the rules do not say. The shape around the vehicle is the original's, lighting it up only
  when it is hit is our guess. Others get self-repair by promotion.
- Promotions: whoever deals the last blow to an enemy gets its `Score`, and rises at the original's `VeterancyLevel`s with the original's gains, sound
  and chevrons. As the comments there say, damage, armour and range are percentages. We let a later level replace an earlier one's
  percentage, except where that would be a loss (the Sonic Tank's third). More health is added on the spot. A turned unit keeps
  what it earns. The sniper's cloak at the third level is missing, and we do not know what `Elite` means.
- The Deviator: a vehicle that is hit changes sides for `DeviateDuration`. The rules give that twice, 400 and 500 ticks; we take the later one.
  Infantry is immune, as listed there. Our choices: the gas works through shields, Deviators on
  their own only pick armed vehicles, a turned harvester stands still until told to work, a turned
  construction vehicle cannot be deployed, and nobody is beaten while turned units will still come back.
- Repairing units: as in the original rules only Atreides can, with a repair vehicle; the Harkonnen repair pad is commented out there. It
  takes on vehicles and aircraft within 10 tiles by itself (`RepairTileRange`), but no infantry. Found no speed or price of its own,
  so it works as fast as repairing buildings and costs nothing.
- Upgrades: costs, tech levels and what they unlock are original. The rules give a time only for the refinery pad (720 ticks); we use it
  for every building. That production goes on during an upgrade is our choice. Upgraded buildings look the same as others: the original
  files have no separate models for them.
- Aircraft: strike craft carry as many shots as their gun's `TurretBulletCount` and refill at a helipad, one shot per 50 ticks. That is how
  we read `RearmRate`; its unit is not given. They hover to shoot instead of circling, and their flight height is ours. As in the
  original, a player with nothing but aircraft has lost.
- Carryalls: every new harvester brings one for free, as the original's description says. It carries harvesters on ways of more than 10 tiles
  (`MinCarryTileDist`) and takes them home when they are hit. An advanced carryall picks up any ground unit, enemies included, and can be
  hit by every weapon while it does. Picking up an enemy takes 60 ticks (`AdvCarryallPickupEnemyDelay`); 30 for our own units and for
  setting down is our choice. If a carryall is shot down, its load is lost too; that is our guess. The computer opponent has the free
  carryalls, but neither replaces lost ones nor uses advanced ones.
- The harvesting rate, starting escort and starting credits are ours.
- Deploying and packing up take as long as the original animations (192 frames). Damage carries over in proportion; that is our guess.
- The yard only offers buildings that do something here: windtrap, barracks, factory, refinery and turrets, hangar and helipad, plus the
  starport because the strongest tanks need it; that one does nothing else yet. No walls, extra refinery pads, outpost or palace. Buildings cannot be turned.
- Low power stops the turrets that the original rules name (`DisableWithLowPower`). That it also halves production speed is our choice.
- Building and placing: at most 6 tiles from an own building (`MaxBuildingPlacementTileDist`); we measure between footprints.
- Units occupy one tile whatever their size, so large ones can overlap.
- Prices are paid gradually during production; whether Emperor does the same is not checked.
- The built-in map's numbers are invented.
- Two units meeting in a corridor one tile wide block each other until a move order gives up.
- There is no line of sight. Units fire only when standing still.
- The computer opponent sees the whole map, and has one difficulty (`ComputerSettings`).
- Every other player is an enemy; there are no alliances.
- Sound: volumes, how often the announcer repeats itself and how many sounds play at once are our choice. Nobody has compared it with the original by ear yet.
- The Ordos lack saboteurs and Eye in the Sky. Computer against computer they won 33 of 66 games and lost 24.
- Determinism is tested within one process, not yet across machines.
