# What we know about the original files

Findings from reading the English version's files. Our readers are in `src/Emperor.Assets`. Thanks to these projects, which worked out much of it before us:

- [CorrinoEngine](https://github.com/cookgreen/CorrinoEngine), GPL-3.0, reviewed at `2a8a60e3cc9e747d59ad09a447facc7be9d00422`: map format, passable terrain and movement costs
- [ebfd-re](https://github.com/IceReaper/ebfd-re), MIT, reviewed at `3f4d162c8c091d947bf3ad05484cbd1649396578`: archives and models
- [xanlib](https://github.com/Lunaji/xanlib), MIT, reviewed at `54ea72df51508f65f50694b8b3ec7272b19ccc18`: models and animation; we compare our reader with it

Maps (`test.xbf`) start with an int32 version (1) and an int32 `metaEnd`, then records from offset 8 to `metaEnd`: a uint32 tag (`0xA0000000 | id`), an int32 length
and the content. Ids: 01 height, 02 map size, 03 tiles, 04 spice, 05 named points, 07 buildings, 09 spice mounds, 0B build time; 0A is unknown. The mesh
starts at `metaEnd + 8`. Tile types: 0 sand, 1 rock (the only one to build on), 2 cliff, 3 rock without building, 4 infantry rock, 5 dustbowl, 6 map edge, 7 ramp.

## Findings

- The BAG archives hold plain samples, IMA ADPCM and MP3. `Sfx.txt`, `UIDialog.txt` and `Music.txt` say what is played when. Guns
  sound under their name in the rules, units answer under theirs. Steps, building noises and explosions are cues in the models' effect
  data; about 40% of those name something the lists do not have. We try such names without the house and number; about 30% of all cues remain silent.
- All 5,081 entries of the nine data archives extract. Compressed entries are an int32 size plus a zlib stream; plain entries have
  no header. ebfd-re's reader skips 6 bytes for both, which corrupts the plain ones.
- All 1,519 XBF files round-trip through xanlib byte for byte.
- All 82 maps parse and use only tile types 0-5 and 7; the two compared with their thumbnails match. Record 01 is the height of every
  tile corner, 05 holds named points in game units (the `Base` ones are the start positions). Some maps have unexplained data after 05.
- `MODEL0001/Rules.txt` holds the original rules. The game runs at 25 ticks per second: so say eleven comments, most of them in
  `AI0001`, such as `875 // 35 seconds`; two in `Rules.txt` (6600 ticks = 5.5 minutes) fit 20 instead.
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
