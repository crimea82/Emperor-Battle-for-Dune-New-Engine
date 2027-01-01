# Emperor engine

An open source engine for the real-time strategy game *Emperor: Battle for Dune* (Westwood Studios, 2001), written in C# with
Godot 4 for the display. It builds on earlier work by [CorrinoEngine](https://github.com/cookgreen/CorrinoEngine), [ebfd-re](https://github.com/IceReaper/ebfd-re)
and [xanlib](https://github.com/Lunaji/xanlib), which worked out much of the original's file formats. It reads the maps, rules, models, textures and sounds from **your own copy of the game**; none of them are included here.

![Harkonnen tanks and walkers attack an Atreides base](docs/battle.jpg)

*The engine with the files of an original copy of the game: the Harkonnen attack an Atreides base. The artwork in the picture belongs to its owners and is not part of this project.*

> **Unofficial fan project.** It is not affiliated with, endorsed by or supported by Electronic Arts, Westwood Studios or the holders of
> the Dune rights. All names and trademarks belong to their owners. You need a legal copy of the original game to play with its content.
> Please do not post original game files, or installers that contain them, in issues or pull requests.

## Download

**[Get the Windows installer from the releases page](https://github.com/crimea82/Emperor-Battle-for-Dune-New-Engine/releases)** (64-bit, no game files included).
On first start, choose the disc images of your own copy and the game imports what it needs. The installer is not signed, so Windows warns about an unknown publisher.

## Status

An early work in progress. Skirmishes against the computer are playable from the first building to the last, and there is the campaign.

What works:
- Atreides, Harkonnen and Ordos on the original's 34 multiplayer maps, one person against the computer, tech levels 1 to 8
- Building a base from a construction vehicle, power, spice harvesting, production, upgrades, repairing and selling
- Combat with the original's units, weapons, armour, blasts, turning turrets, shields, self-repair, the Deviator's gas, saboteurs, the Eye in the Sky, a starport with changing prices, a radar map, walls, palaces with their weapons, engineers, personnel carriers, poison pools, big guns that have to be set up, stealth and promotions
- Unexplored ground, fog of war and hills that block the view; high ground gives range
- Sandworms
- The minor houses Fremen, Sardaukar, Ix, Tleilaxu and Guild, two for each player, with their units and what those can do: riding worms, folding space, making copies, infecting soldiers and vehicles
- The campaign for Arrakis, for each of the three houses: the map of 33 territories, the original's missions with their scripts, texts, voices and goals, minor houses as friends, and enemies that strike back
- Saved games
- Aircraft, helipads, carryalls and repair vehicles
- The original's animated models, damaged buildings, terrain, light, sound effects, announcer and music
- Up to eight players on the larger maps, each for themselves or in alliances, one person and the rest computers
- A computer opponent that expands, attacks, retreats, repairs and raids, and three difficulty levels

What does not, so far:
- No multiplayer; no videos in the missions, and the tutorial is missing
- Tested on Linux, and on Windows only a little

[docs/known-limits.md](docs/known-limits.md) has the details, and says which behaviour is the original's and which is our guess.

## Running

To build it yourself, you need Linux (for Windows use the installer above), the .NET 10 SDK and the Linux .NET build of Godot 4.8 (`Godot_v4.8-stable_mono_linux_x86_64.zip` from the
official godotengine/godot releases), unpacked into `tools/` or named by `$GODOT`.

    ./play.sh                          # build and play: a menu for house, opponent and map if the original files are there, else the built-in map
    ./play.sh --house=ordos --enemy=atreides   # skip the menu; any of atreides, harkonnen, ordos (also against itself)
    ./play.sh --minor=fremen,ix        # up to two of fremen, sardaukar, ix, tleilaxu, guild; the computer gets as many, by chance
    ./play.sh --fullscreen             # or --window; F11 switches while playing, and the choice is remembered
    ./play.sh --base                   # start with a whole base instead of just a construction vehicle
    ./play.sh --tech=3                 # limit both sides to a tech level, 1 to 8 (original maps)
    ./play.sh --difficulty=hard        # easy, normal or hard (original maps)
    ./play.sh --sight=explored         # what has been explored stays in view; fog (the default) or all (original maps)
    ./play.sh --no-worms               # leaves the sandworms out (original maps)
    ./play.sh --map=M14                # any multiplayer map, or --map=builtin
    ./play.sh --selftest=/some/folder  # play a scripted game through input events and save screenshots
                                       # (add --parts=builtin, original, construction, aircraft, carryalls, mending, damage, shots, sound, houses, shields, deviator, promotions, saboteur, eye, stealth, sight, worms, saving, infantry, digging, abilities, starport, radar, palace, sides, minor, sidebar, campaign, import or screen for some of it)
    dotnet test                        # simulation tests

## Windows

`./package-windows.sh` builds an installer for 64-bit Windows in `dist/`, on Linux. It brings everything it needs, .NET included, installs for the
current user only and adds a start menu entry and an uninstaller. It is not signed, so Windows warns about an unknown publisher.

    ./package-windows.sh               # the engine alone, with the built-in map
    ./package-windows.sh --with-data   # with your own original files from gamedata/, for your own computers only: never pass this one on

To build it you need `makensis` (`sudo apt install nsis`) and, from the same Godot release, `Godot_v4.8-stable_mono_export_templates.tpz`: a zip file whose
`templates/version.txt` and `templates/windows_release_x86_64*.exe` go to `~/.local/share/godot/export_templates/4.8.stable.mono/`.

It starts in full screen, where the mouse stays inside so that the map scrolls at every edge. F11 or Alt+Enter switches to a window and back, F1 shows or hides the list of keys, F2 the subtitles,
Esc opens the menu with the way out. From 900 pixels of height on, text and buttons grow with the window.

The installed game keeps the original files in `gamedata\extracted` next to `EmperorEngine.exe`, by default in
`%LOCALAPPDATA%\Programs\EmperorEngine`. Uninstalling removes that folder too. For error messages and options start `EmperorEngine.console.exe`,
with options after `--`, such as `EmperorEngine.console.exe -- --map=M14`.

## Original game files

The original maps, rules, models and textures are not part of this repository and must not be added to it or passed on. Without them
you can still play [the built-in map](docs/built-in-map.png) with its placeholder shapes. With your own copy of the game you can import them from its discs.

### Importing from your own discs

Start the game. Without the original files it opens a screen for them:

1. Choose the images of your discs (`.iso`, `.bin`, `.img` or `.mdf`). One is enough if the others are in the same folder. You can also drop them on the window,
   or put a disc into a drive, real or virtual.
2. Press Import. It takes about 1.5 GB of space, and usually no more than a few minutes.

**Disc 1** is needed: it has the maps, models, sounds and the campaign. Discs 2 to 4 have more music and the voices of the campaign, for the Atreides, Harkonnen and Ordos in this order;
they can follow later through "Original game files…" in the menu (Esc). Without them the campaign's texts are only shown.

Tried with images of the English version on four CDs; others may be laid out differently. Nothing on the discs is installed or run, and nothing leaves your computer.

The same from the command line, for `./play.sh` and the tools:

    dotnet run --project src/Emperor.Import -- discs gamedata/extracted /path/to/disc1.iso

These check the result. The first should end with `82 maps, 0 failed`, the second name no missing sounds, and the third no missions that failed:

    dotnet run --project src/Emperor.Import -- maps gamedata/extracted/MAPS0001
    dotnet run --project src/Emperor.Import -- sounds gamedata/extracted
    dotnet run --project src/Emperor.Import -- missions gamedata/extracted

Git ignores everything in `gamedata/`. `--gamedata=/some/folder` makes the game look elsewhere.

What we found out about the files is in [docs/file-formats.md](docs/file-formats.md).

## How it is built

- `src/Emperor.Sim`: the simulation. Integers only, 25 fixed ticks per second and commands as its only input, so the same commands always give the same game. It does not know Godot.
- `src/Emperor.Assets`: readers for the original's archives, maps, models, sounds and rules
- `src/Emperor.Import`: command line tool that extracts archives, checks files and lets the computer play itself
- `game`: display and controls in Godot; it draws the simulation's state and changes it only through commands
- `tests`: unit tests with made-up data only. The game also tests itself with `./play.sh --selftest=/some/folder`.

To go on with the development on another machine, see [docs/handover.md](docs/handover.md).

Contributions are welcome. Please run `dotnet test` first, and never add original game files.

## Licence and thanks

[GPL-3.0](LICENSE). Parts are adapted from [CorrinoEngine](https://github.com/cookgreen/CorrinoEngine) (GPL-3.0), and the file formats were learned from it, from
[ebfd-re](https://github.com/IceReaper/ebfd-re) (MIT) and from [xanlib](https://github.com/Lunaji/xanlib) (MIT). Inspired by Dune Legacy.
Much of the code was written with Claude, Anthropic's AI model.
