# What we know about the original files

Findings from reading the English version's files. Our readers are in `src/Emperor.Assets`. Thanks to these projects, which worked out much of it before us:

- [CorrinoEngine](https://github.com/cookgreen/CorrinoEngine), GPL-3.0, reviewed at `2a8a60e3cc9e747d59ad09a447facc7be9d00422`: map format, passable terrain and movement costs
- [ebfd-re](https://github.com/IceReaper/ebfd-re), MIT, reviewed at `3f4d162c8c091d947bf3ad05484cbd1649396578`: archives and models
- [xanlib](https://github.com/Lunaji/xanlib), MIT, reviewed at `54ea72df51508f65f50694b8b3ec7272b19ccc18`: models and animation; we compare our reader with it

Maps (`test.xbf`) start with an int32 version (1) and an int32 `metaEnd`, then records from offset 8 to `metaEnd`: a uint32 tag (`0xA0000000 | id`), an int32 length
and the content. Ids: 01 height, 02 map size, 03 tiles, 04 spice, 05 named points, 07 buildings, 09 spice mounds, 0B build time; 0A is unknown. The mesh
starts at `metaEnd + 8`. Tile types: 0 sand, 1 rock (the only one to build on), 2 cliff, 3 rock without building, 4 infantry rock, 5 dustbowl, 6 map edge, 7 ramp.

## Findings

- Disc 1 is an ISO 9660 image whose long names are only in the Joliet list. `INSTALL/Game1.cab` is a plain Microsoft cabinet with MSZIP and has the indexes of the large archives beside it. Discs 2 to 4
  are alike but for their contents; the names in `MUSIC.BAG` start with `AT_`, `HK_` or `OR_`.
- The BAG archives hold plain samples, IMA ADPCM and MP3. `Sfx.txt`, `UIDialog.txt` and `Music.txt` say what is played when. Guns
  sound under their name in the rules, units answer under theirs. Steps, building noises and explosions are cues in the models' effect
  data; about 40% of those name something the lists do not have. We try such names without the house and number; about 30% of all cues remain silent.
- `Sounds/sounds.txt` in the cabinet of disc 1 links the keys of the texts to recordings, under headings like those of the text files. A key that comes several times has a text recorded in
  parts, in that order. The last letter, always E, is not in the archives' names. The recordings are in `DIALOG.BAG`, one on each disc: 1 general, 2 Atreides, 3 Harkonnen, 4 Ordos.
- All 5,081 entries of the nine data archives extract. Compressed entries are an int32 size plus a zlib stream; plain entries have
  no header. ebfd-re's reader skips 6 bytes for both, which corrupts the plain ones.
- All 1,519 XBF files round-trip through xanlib byte for byte.
- All 82 maps parse and use only tile types 0-5 and 7; the two compared with their thumbnails match. Record 01 is the height of every
  tile corner, 05 holds named points in game units (the `Base` ones are the start positions). Some maps have unexplained data after 05.
- `MODEL0001/Rules.txt` holds the original rules. The game runs at 25 ticks per second: so say eleven comments, most of them in
  `AI0001`, such as `875 // 35 seconds`; two in `Rules.txt` (6600 ticks = 5.5 minutes) fit 20 instead.
- `MISSIONS0001/*.tok` are the mission scripts, one line of code per zero-terminated line, after two int32 (length and number of lines). 0x80 is followed by the number of a
  function, declaration or keyword (0 `ModelTick` to 161 `NormalConditionLose`, 162-164 `int`, `Obj`, `Pos`, 165 `if` to 180 `=`), 0x81 by a variable, 0x82 by an object type, 0x83 by a message and 0x84 by a hint.
  Numbers have seven bits per byte with the top bit set, one byte for variables and two for the rest. Everything else is plain text. The names of the functions are in the
  original program, in this order. The whole script runs once per tick. Object types count through the lists of explosions, spice mounds, splats, crates, debris, bullets, buildings and units in `Rules.txt`.
  Messages count through the `MissionMessages` of all files in `STRINGS0001`, in the order of the files' names.
- `MISSIONS0001/header.tok`: an int32 count, then 232 bytes per mission. Name at 0, int32 phase at 72, the player's house as three flags (Atreides, Ordos, Harkonnen) at 76, the enemies' at 86,
  whether the player defends at 97, int32 numbers of the hint, briefing and both debriefings at 104 to 116 and of the mission that follows there at 120, and at 219 one byte each for Ix, Tleilaxu, Fremen, Sardaukar and Guild (1 friend, -1 foe).
  Names ending in `Fail` and `Win` stand for the other outcome of the mission before.
- `UI0001/FRONTEND/CAMPAIGN.XBF` holds the flat shapes of the 33 territories as parts `F01` to `F33`; `CAMPAIGN0001/arrakis connections.txt` lists their neighbours. The map of territory 5 is `#T5`.
  In maps without territories the point `Base/Default` is the player's place, except on the homeworlds, where it is the stronghold that is attacked.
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
