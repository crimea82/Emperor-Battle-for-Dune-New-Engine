# Handover

For whoever goes on with the development on another machine. State of 2027-01-01, with the import of the discs: everything is on `main`, nothing is half done.
What the game can do is in the [README](../README.md), what is original and what is our guess in [known-limits.md](known-limits.md), what we know about the original's files in [file-formats.md](file-formats.md).

## Setting up

On Ubuntu or Debian; used so far with .NET SDK 10.0.116 and Godot 4.8 stable.

1. Packages: `sudo apt install git dotnet-sdk-10.0 7zip xvfb openbox nsis`. The last three are for the self-test without a screen, its full screen part and the Windows installer.
2. Clone the repository, and set the name and e-mail for commits in it (`git config user.name`, `git config user.email`). It is public: use GitHub's noreply address.
3. Unpack `Godot_v4.8-stable_mono_linux_x86_64.zip` into `tools/`, so that there is `tools/Godot_v4.8-stable_mono_linux_x86_64/`.
4. For the Windows installer also the export templates, see "Windows" in the README.
5. Import the assets once: `tools/Godot_v*/Godot_v*_mono_linux.x86_64 --headless --path game --import`.
6. Bring `gamedata/extracted` from the old machine, or import it again from the discs as the README says. Without it only the built-in map can be played, and most of the self-test is skipped.
7. Run the checks below before changing anything.

### What Git does not have

| Folder | What it is | How to get it |
| --- | --- | --- |
| `gamedata/extracted` | the original's files, which must never be committed or passed on | copy it, or import from the discs |
| `gamedata/` (the rest) | disc images and unpacked cabinets | not needed once `extracted` is there |
| `tools/` | Godot | download |
| `reference/` | CorrinoEngine, ebfd-re and xanlib, only to read; the commits are in `file-formats.md` | clone |
| `.venv-xanlib/` | Python environment to compare our model reader with xanlib | optional |
| `dist/` | built installers | `./package-windows.sh` |

Saved games and campaign progress are in Godot's folder for user data. Saved games only work with the version that made them.

## Checks

With the import of the discs: 294 simulation tests, 63 asset tests and 440 checks in the 31 parts of the self-test, all passing. Also useful:

    dotnet test
    dotnet run --project src/Emperor.Import -- missions gamedata/extracted        # the beginning of all 227 missions, "0 failed"
    dotnet run --project src/Emperor.Import -- skirmish gamedata/extracted all    # the computer against itself, to see what a change does to it

The parts of the self-test do not depend on each other. This runs all of them without a screen, six at a time; save it outside the repository and start it in the project folder with a folder for the
screenshots and logs:

```bash
#!/bin/bash
# usage: selftest.sh /folder/for/output [parts...]
export OUT=$(realpath -m "$1"); shift
export GODOT_BIN=$(ls tools/Godot_v*_mono_linux_x86_64/Godot_v*_mono_linux.x86_64)
mkdir -p "$OUT/screen"; rm -f "$OUT"/log-*
dotnet build game/EmperorGame.csproj -v quiet --nologo || exit 1
one() {
  if [ "$1" = screen ]; then # needs a window manager and a larger screen
    timeout 270 xvfb-run -a -s '-screen 0 2560x1600x24' bash -c "openbox & sleep 1; EMPEROR_WINDOW_MANAGER=1 $GODOT_BIN --path game -- --selftest=$OUT/screen --parts=screen; kill %1"
  else
    timeout 270 xvfb-run -a -s '-screen 0 1280x720x24' "$GODOT_BIN" --path game -- "--selftest=$OUT" "--parts=$1"
  fi > "$OUT/log-$1" 2>&1
}
export -f one
parts=${*:-sound houses saving construction builtin eye saboteur promotions stealth sight worms original shots deviator shields damage aircraft carryalls mending screen infantry digging abilities starport radar palace sides campaign minor sidebar import}
echo $parts | tr ' ' '\n' | xargs -P 6 -I{} bash -c 'sleep 0.$((RANDOM % 9)); one {}'
bad=0
for p in $parts; do
  grep -q 'SELFTEST PASSED' "$OUT/log-$p" || { bad=1; echo "$p failed"; grep -E '^FAIL|Exception' "$OUT/log-$p"; }
done
echo "$(cat "$OUT"/log-* | grep -c '^ok') checks ok"; exit $bad
```

With `EMPEROR_DISCS` set to the image of disc 1, the others beside it, the part `import` also imports the real discs: 4 checks more.

Look at the screenshots too when something about the display has changed; the checks do not notice what looks wrong.

## Rules of the project

- C# and Godot 4, everything has to run on Linux. True 3D. GPL-3.0; code may be adapted from CorrinoEngine, with attribution.
- **Never commit or publish original game files**, nor pictures of them, texts or scripts. The one exception is the screenshot `docs/battle.jpg` in the README, which the owner asked for. Unit tests use invented data. An installer with `PERSONAL` in its name contains the original's files and is for the owner's own computers only.
- No names, addresses or details of anybody's machines or network in files or commit messages.
- Stage files by name rather than with `git add -A`. Commits written with Claude end with a `Co-Authored-By` line and nothing else: no links to sessions.
- Commit and push when the owner has agreed to it.
- Say in `known-limits.md` which behaviour comes from the original's files and which is our own choice.

## Things to know before changing code

- The simulation must stay deterministic: integers only, no clock, no unordered enumeration that matters, random numbers only from the world's own generator, and changes only through commands.
- New state belongs in `World.StateHash`. A new command needs an example in `RecordingTests.EveryCommandSurvivesAFile`.
- Saved games are the setup and all orders, played again. When `GameSetup` changes, raise `SavedGame.CurrentFormat`.
- Do not add or remove units while `World.Step` goes through them.
- Warnings are errors in the libraries, and overflow checking is on.
- A new `game/*.cs` gets a `.cs.uid` file from Godot's import, which belongs into the commit.
- A new part of the self-test has to be listed in `SelfTest.Run` and its comment, in the README and in the script above.

Where to look: `World.cs` has the order of a tick in `Step`; `ComputerPlayer.cs` the opponent; `MissionScript.cs` and `SideOrders.cs` the campaign's scripts and what they tell their sides to do;
`OriginalRules.cs` turns `Rules.txt` into our types; `OriginalSkirmish.cs` and `OriginalMission.cs` set up games; `Campaign.cs` decides what comes next on the map of Arrakis; `Main.cs` connects everything to the display.

## What is next

1. Play. Nobody has played the campaign through; missions may be too hard, too easy or impossible to finish. Large battles have not been tried on a real graphics card.
2. An installer without the original's files can be passed on (`./package-windows.sh`, never with `--with-data`); it carries the licence notices of Godot and .NET. Importing the discs works on Windows, tried by the owner.
3. Multiplayer. The simulation is made for it (commands only, a hash of the state), but that it gives the same result on different machines has not been tested.
4. Smaller gaps: no button to delete saved games, about 30% of the sound cues in the models are silent, no videos or tutorial in the campaign, cut scenes without freezing the game or turning the camera, and the maps M45 to M48, M50 and M51 have no spice.
