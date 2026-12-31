# Emperor engine

An open source engine for the real-time strategy game *Emperor: Battle for Dune* (Westwood Studios, 2001), written from scratch in C# with
Godot 4 for the display. It reads the maps, rules, models, textures and sounds from **your own copy of the game**; none of them are included here.

![The built-in map, which needs no original files](docs/built-in-map.png)

*The built-in map with placeholder shapes, playable without the original files. With them you get the original's maps, models, terrain and sound.*

> **Unofficial fan project.** It is not affiliated with, endorsed by or supported by Electronic Arts, Westwood Studios or the holders of
> the Dune rights. All names and trademarks belong to their owners. You need a legal copy of the original game to play with its content.
> Please do not post original game files, or installers that contain them, in issues or pull requests.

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

You need Linux (for Windows see below), the .NET 10 SDK and the Linux .NET build of Godot 4.8 (`Godot_v4.8-stable_mono_linux_x86_64.zip` from the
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
                                       # (add --parts=builtin, original, construction, aircraft, carryalls, mending, damage, shots, sound, houses, shields, deviator, promotions, saboteur, eye, stealth, sight, worms, saving, infantry, digging, abilities, starport, radar, palace, sides, minor, sidebar, campaign or screen for some of it)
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

The installed game looks for the original files in `gamedata\extracted` next to `EmperorEngine.exe`, by default in
`%LOCALAPPDATA%\Programs\EmperorEngine`. Uninstalling removes that folder too. For error messages and options start `EmperorEngine.console.exe`,
with options after `--`, such as `EmperorEngine.console.exe -- --map=M14`.

## Original game files

The original maps, rules, models and textures are not part of this repository and must not be added to it or passed on. Without them
you can still play the built-in map. With your own copy of the game you can import them from its discs.

### Importing from your own discs

You need **disc 1**, for more music and the voices of the campaign also discs 2 to 4, `7z` (`sudo apt install 7zip` on Ubuntu and Debian) and about 2 GB of space. Nothing on the disc has to be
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

   The same discs have the voices of the campaign, those of the Atreides, Harkonnen and Ordos; a list on disc 1 says which text each belongs to. Without them the texts are only shown:

       cp gamedata/cab/data/Sounds/sounds.txt gamedata/extracted/SOUND/
       for n in 2 3 4; do 7z e /path/to/disc$n.iso -so DIALOG.BAG > gamedata/extracted/SOUND/DIALOG$n.BAG; done

   `dotnet run --project src/Emperor.Import -- sounds gamedata/extracted` checks them; it should name no missing sounds. The numbers of spoken texts only appear once step 6 is done.

6. For the campaign, extract four more archives: its rules, the missions, the texts and the map of the territories. They should report 19, 230, 9 and 300 entries.

       for a in CAMPAIGN0001 MISSIONS0001 STRINGS0001 UI0001; do dotnet run --project src/Emperor.Import -- extract gamedata/cab/data/$a.RFH gamedata/cab/data/$a.RFD gamedata/extracted/$a; done

   `dotnet run --project src/Emperor.Import -- missions gamedata/extracted` plays the beginning of all 227 missions and should name none that failed.

7. Start the game with `./play.sh`. It finds the files by itself and opens a menu for the first game.

Folder and file names are case-sensitive; the game looks for exactly `gamedata/extracted/3DDATA0001`, `MAPS0001` and `MODEL0001`, and for the campaign the four above.
Afterwards `gamedata/disc1` and `gamedata/cab` can be deleted. Git ignores everything in `gamedata/`.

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
