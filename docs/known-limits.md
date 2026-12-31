# Known limits, and what is original and what is ours

Values come from the original `Rules.txt` wherever it has them. Where it is silent we had to choose, and this list says so.

- Speed: 25 ticks per second. The original files do not say so, but most of their comments that give a time both ways fit it; two fit 20.
- Saved games hold the choices at the start and every order given, not the state of the game. Loading plays all of it again, which takes a second or two for
  a quarter of an hour. So a saved game only works with the version that made it: once the rules, the maps or the way the simulation works have changed, it
  comes out differently, which is noticed, and it is refused. They are files in Godot's folder for user data (`saves`), and there is no button to delete them. In a
  loaded game, units that stand still may face another way until they move.
- High ground: the rules give one tile of range for each height level (`HeightRangeBonus`), except to the 39 types with
  `GetsHeightAdvantage = FALSE` (light infantry, most turrets, the Assault, Laser and Buzzsaw tanks and others), and infantry on infantry rock two tiles more range, 50% more damage
  and half the damage taken. The maps' plateaus lie about two tiles apart, so we take that for a level. That the bonus counts only the levels between shooter
  and target, and that `Armour = None, 50, InfRock` means half the damage, is our reading. Shots are not stopped by hills: whoever sees a target, or has a friend
  who does, can hit it. The computer gathers its units on higher
  ground if there is any close by.
- Infantry: heavy vehicles (`Crushes`) drive over enemy infantry (`Crushable`) instead of around it. Any hit has a chance of one in five (`SuppressionProb`) to
  pin down those that `CanBeSuppressed`, for 200 ticks. What that does to them is not explained and there is no animation for it: ours move and shoot at half speed.
  The computer neither hunts infantry with its tanks nor keeps its own out of their way.
- Engineers take over the buildings that `CanBeEngineered`, which leaves out turrets. Price, speed and health are the rules'. Our choices: they do so at once when they reach a wall,
  whatever the building's health, it keeps that health and its upgrade, what was in production is paid back to the former owner, and the new one can produce
  everything there that the former could. The Harkonnen engineer has a pistol, which he only uses against units. The computer keeps one ready when it has
  1000 credits to spare and sends him like a saboteur.
- The campaign: phases, tech levels, the map with its neighbours, the missions, their scripts, texts and goals are the original's. How it chose among them is not in the files, so these are ours:
  at first each territory belongs to the house whose capital is closest; missions are drawn from those for the phase and both houses; after each battle one of the enemies takes a territory from the other, and in 40% of the cases,
  but never twice in a row, one attacks a territory of the player's, preferably where something was left behind by an earlier mission; capitals can only be attacked in the third phase; winning a mission's own goal makes the minor houses
  friends that help in the mission that follows. The Harkonnen choose a side in their civil war. Lost missions between the phases can be tried again.
- Battles in the campaign: whoever holds the territory has a base, the other a construction vehicle, and an attacked enemy waits six minutes before the first attack. Each neighbouring territory, up to three, sends a small group
  of reserves, one every three minutes. The homeworld attacks have no spice in reach, so the player gets a yard and 5000 credits there.
- Mission scripts: nearly all of the 162 functions work. Not done: freezing the game and turning the camera in cut scenes, hints on units, sounds, nuclear strikes, crates other than money and units, and which way buildings face. Units that follow a script leave unarmed buildings alone until told to attack. The tutorial is left out. Nobody has played all of the missions here
  yet: a tool runs each for some minutes, and that shows no more than that they work, not that each can be won.
- Fog of war is in every mission. The three landings and the Harkonnen's Heighliner mission call `RemoveMapShroud`, which we take as uncovering only what the camera is sent to in their opening scenes,
  14 tiles around, for 10 seconds; that is the owner's wish, not known to be the original's behaviour.
- Voices in the campaign: which recording belongs to which text is in the original's `sounds.txt`; about 95% of the texts have one, the rest is only shown. Ours: messages
  wait for each other and for the announcer, whose news is dropped after 5 seconds of waiting; waiting messages are dropped when more than a minute of speech has piled up, as at high speed;
  a pause holds them; the debriefing comes before the next briefing, and choosing another mission interrupts it. N silences them with the other sounds.
  Subtitles are off until F2 turns them on. Without them no message is written during a mission, not even the few that have no recording; briefings and debriefings are written only if they cannot be heard.
- Sandworms: how often they come, how long the surface worm stays, how far it feels units, its speed, health and bite and how much worms like each unit are
  the rules' values. Our choices, as nothing explains them: a worm comes only if somebody is on the sand, near one of those units, picked by how much worms
  like them; the sign shows for 75 ticks; those that burst out from below bite once, after 70 ticks, and swallow everything worms like within 1.5 tiles
  (every fourth is a big one: 3 tiles), whatever its health; only the surface worm can be shot at, it leaves instead of dying,
  and units attack it on their own. The computer gets its units out of the
  way of worms it can see; only armed ones stay when a surface worm comes. That saves it four units in five and wins it more games (31 to 19 in 68). Dust and flying sand are missing.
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
- Repair speed (12 health every 10 ticks) is the original `RepairRate`. Found no prices in the rules, so these are ours: a full repair costs
  half the building's price, and selling returns half of it in proportion to health, after 60 ticks. Few original models have a `Sell`
  animation; the others show their construction backwards.
- Shields and self-repair: the Ordos vehicles regain 1 point of each per tick, as the rules say. We let that go on under fire, and let a
  shield take damage as the unit's armour would; the rules do not say. The shape around the vehicle is the original's, lighting it up only
  when it is hit is our guess. Others get self-repair by promotion.
- Promotions: whoever deals the last blow to an enemy gets its `Score`, and rises at the original's `VeterancyLevel`s with the original's gains, sound
  and chevrons. As the comments there say, damage, armour and range are percentages. We let a later level replace an earlier one's
  percentage, except where that would be a loss (the Sonic Tank's third). More health is added on the spot. A turned unit keeps
  what it earns. We do not know what the sniper's `Elite` means.
- The Deviator: a vehicle that is hit changes sides for `DeviateDuration`. The rules give that twice, 400 and 500 ticks; we take the later one.
  Infantry is immune, as listed there. Our choices: the gas works through shields, Deviators on
  their own only pick armed vehicles, a turned harvester stands still until told to work, a turned
  construction vehicle cannot be deployed, and nobody is beaten while turned units will still come back.
- The Saboteur: price, speed, health, the bomb (3000 damage within 3 tiles, not fading) and the smaller one that goes off when he is killed (1500 within
  1 tile) are the rules'; the original's description confirms the latter, and that he goes for units as well. He is not cloaked and cannot be deviated.
  With the warhead's 70% against buildings one of them destroys a windtrap or helipad; most others take two, a construction yard six.
  Both bombs hurt his own side in full, as the rules give no other share. Our choices: he steps through the wall before
  it goes off and cannot be called back from there, he takes no targets on his own, and he goes off on the spot (F) after 30 ticks, the length
  of the original's `Deploy Gun` animation, whose sound says it is for priming; until then an order stops him. The laughter that his model asks for
  is not in the sound archive. The computer trains up to two when it has an army and 1000 credits to spare, and sends them one after the other, as the original's AI script does, to where they
  destroy the most, but only if there is a way around all guns, or all but one.
  It takes an enemy saboteur for a threat only within 10 tiles of a building, what most buildings see in the rules.
  The explosion is drawn as large as its blast, and the announcer does not call it a loss when he goes off as ordered.
- The Eye in the Sky: price, speed, health and the bomb (400 damage within 2 tiles, fading) are the rules'. That it can go off at any time, and that its
  pilot, "a trained saboteur", then parachutes down, comes from the original's description; that he can come down inside an enemy building is told by
  players. The description also calls it stealthy, but its rules have no such setting, so everybody sees it. Our choices: ordered to attack, it goes off right above
  the target; the bomb hits at once instead of falling; the pilot hangs on his parachute for 60 ticks, where nobody can hit him; on an enemy building he falls
  into it and blows it up from inside, elsewhere he lands on the nearest free tile and goes on to the target; shot down, it takes him and the bomb along.
  The parachute is drawn by us, as the original files have none.
  The computer keeps at most one, and only with 1000 credits left over, so that it is a rare sight: 5 drops in 66 self-play games. Buying it
  sooner, or never, changed the winner of none of them.
- Stealth: who hides while standing still (the scouts, the Atreides APC, the sniper from his third promotion), the delay after moving (30 ticks) and after
  a shot (10), and from how far scouts and turrets find hidden units come from the rules. Hidden units cannot be aimed at, but blasts hurt them. The
  descriptions add that hidden units stay so while "moving short distances"; here any step gives them away. Our choices: everybody on the
  ground sees what is on the next tile, whoever has no building left cannot hide, and how fast the shimmer moves; its textures are the original's.
  The computer does not see hidden units either, so once it has met any that can hide
  it sends a scout along with its attackers.
- Big guns: Kindjal, Mortar infantry and Kobra set theirs up on the spot (F) and cannot move until it is packed up; both guns and their ranges are the rules'.
  Our choices: each way takes 60 ticks, about as long as the animations, a move or an attack that is out of range packs up by itself, and nobody sets it up unasked. The computer sets
  guns up wherever they reach somebody, which won it 43 games to 14 against a version that does not.
- Personnel carriers: five soldiers on foot get in (right click on the vehicle) and out (F); the number is from the original's description. Our choices: they get out on the nearest free
  tiles, and die with the vehicle. The computer does not use the seats.
- Inkvine: the pool, its 1000 ticks, its damage and that a shot sets it on fire, after which it is gone five times as fast, are the rules'. We take the damage of
  its two bullets for damage per tick, and the poison spares the shooter's own side as listed there. Another hit on the same spot renews the pool instead of adding one.
- Sonic waves go through everything up to the end of their range, friends included at half damage, as the original's description says; that they are one tile wide is ours. The
  computer takes no care of its own units there. The chemical trooper's `LingerDamage` is not used.
- The Devastator's reactor (F): the blast is the rules' (5000 damage within 3 tiles, to everybody). That it takes 100 ticks and can be stopped until then is ours. The computer does not use it.
- Vehicles with `HitSlowDownAmount` lose that much speed for 100 ticks after damage that got through the shield. The Buzzsaw destroys the spice it drives over (`RemoveSpice`).
- The Dust Scout dives into dustbowls (F) until it is told otherwise. Down there it is hidden like others that stand still: seen from the next tile and by whoever finds hidden units, and
  hurt by blasts. It cannot shoot meanwhile. The computer does not use this.
- Outpost: with one, and enough power, the map of the whole territory shows. That it needs power is taken from the original's sounds for the radar going on and off. Where the
  map sits, its colours, and that a right click on it sends units there are ours.
- Walls: price and health are the rules', and so are the pieces they are drawn with. A stretch goes up at once, up to 16 tiles long, each piece paid at the full price; that and that walls
  do not extend the area for building are our choices. Units shoot at walls only when told to. The computer breaks through where there is no other way, but builds none. Shots pass over walls.
- Palaces: charging times, blast, fallout, the size of the areas and how long panic and madness last are the rules'. They start to charge by themselves, more slowly when power is short.
  Ours: the Death Hand misses by up to three tiles each way ("accuracy is poor", say the rules' texts, without a number), its path, the time until a strike takes hold, that carryalls are spared,
  and that units in panic run ten tiles away. The rules also give damage for the hawk and the lightning; it is left out, as the descriptions speak only of panic and chaos.
  With two palaces, the one that is ready first is used. The computer builds one late, when nothing else is missing, and waits for a target that is worth it.
- Minor houses: buildings, units, prices, weapons and times are the rules'. In the menu each player gets up to two, and the computer players as many as the person, by chance. What the units do
  comes from the original's descriptions where the rules only have a switch for it. Our choices:
  - Fremen are hidden on the move too, until they shoot or somebody is next to them. A Fedaykin calls a worm on sand (F), which takes 100 to 2000 ticks as the rules say, and rides it for 1000.
    The worm has its own health; if it is killed, he is too; otherwise he gets off (F, or when the time is up) as healthy as he was before.
  - The elite Sardaukar uses his knife on whoever is on the next tile, along with his laser.
  - The infiltrator is a saboteur on wheels. Going off, it also shows hidden enemies within 10 tiles for 100 ticks.
  - The projector copies any unit on the ground that it can see (F, then a click), one at a time, for 6000 ticks. A copy moves and shoots like the original but does no harm, and is gone at the first scratch.
    Its owner sees it shimmer. The computer is not fooled, as it judges armies by the damage they can do.
  - A contaminator's touch turns a soldier at once, whatever his health. A leech's larva takes 2 health per tick; it goes away when shots have done 200 damage to the vehicle or a repair vehicle comes. When the vehicle
    dies of anything, a leech hatches.
  - The maker keeps worms from everybody within 6 tiles. The NIAB tank folds space (F, then a click) to any place that has been explored, or the nearest free tile within 4, and rests for 93 ticks; its bolt goes through everybody in line.
  - The computer puts their buildings up after its second refinery, and uses them like its own, folds space to gather and to retreat, but calls no worms and makes no copies. That won it no more and no fewer games (28 to 28 in 68).
- Starport: which units it sells (`Starportable`), prices that change every 1500 ticks by up to 40% either way, the chance of 90% every 1000 ticks that one more comes in, at most
  six per order, and 2500 ticks until the frigate lands are the rules'. Our choices: it sells what belongs to its own house, its minor houses or to none; each kind starts with three and never has more
  than nine in stock; a purchase is paid when it goes into the basket, at that moment's price, and refunded at the same; one order at a time, whichever starport it came from; a carryall is
  not included with a harvester here; without a starport the frigate waits 1000 ticks (`FrigateTimeout`) for another one, then the money comes back; it cannot be shot at, and how it flies.
  The computer replaces lost carryalls and harvesters there, and buys tanks below the normal price when it is rich. That changed nothing in 68 games (30 to 30).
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
  setting down is our choice. If a carryall is shot down, its load is lost too; that is our guess. The computer opponent does not use
  advanced ones.
- The harvesting rate, starting escort and starting credits are ours.
- Deploying and packing up take as long as the original animations (192 frames). Damage carries over in proportion; that is our guess.
- The sidebar is the original's own model (`SIDEBAR1.XBF`) with its textures, pictures, names and tabs, laid out as in screenshots of the original. Our own choices: pictures of what cannot be ordered yet are grey
  instead of missing, and none keeps a fixed place; the colours rise in the picture while something is made; with several buildings of a kind the selected one gets the order, or the one with the least to do; the marker at the
  power scale is in the middle when all power is used; the map does not turn with the view. Guard mode, retreat and waypoints are there in blue, but do nothing. The mouse wheel, or a click on the open tab, turns the page. The built-in map, and games without the original's files, keep the plain lists.
- The yard only offers buildings that do something here: windtrap, barracks, factory, refinery and turrets, hangar and helipad, starport, outpost, walls and what the minor houses have. No extra refinery pads. Buildings cannot be turned.
- Low power stops the turrets that the original rules name (`DisableWithLowPower`). That it also halves production speed is our choice.
- Building and placing: at most 6 tiles from an own building (`MaxBuildingPlacementTileDist`); we measure between footprints.
- Units occupy one tile whatever their size, so large ones can overlap.
- Prices are paid gradually during production; whether Emperor does the same is not checked.
- The built-in map's numbers are invented.
- Two units meeting in a corridor one tile wide block each other until a move order gives up.
- Units fire only when standing still.
- Sight: how far everything sees is the rules' `ViewRange`. Many units have two numbers there, such as `4,8,InfRock`, which nobody explains. We take the
  larger one, as with the smaller one most vehicles would shoot much further than they see. As in the original there is a choice whether explored
  ground is covered again (fog of war); seeing the whole map is our addition. Our choices: hills block the view of everybody
  on the ground (eyes are one tile up, those of buildings two; aircraft see and are seen over everything), buildings do not, each height level adds as much to
  the view as to the range of weapons, it is updated every 5 ticks, a building that was seen once stays on show and can be attacked, and what happens out of sight is not
  heard. A remembered building disappears when it is gone, even if nobody saw that. Spice and the way through unexplored ground are known to
  harvesters and path finding, and spice changes show on explored ground. The built-in map is always in view.
- More than two players: as many as the map has start positions. Our choices: allies start close to each other and enemies far away, allies share what they see but no money or
  production, whoever has a house that is taken gets another colour, and the player loses when their own side is beaten, even if allies are left. A computer takes on the closest
  enemy first and deals with the others only when they come to its base.
- The computer opponent has the same sight as the player for the first 3000 ticks and then sees everything except for hidden units: the original's
  `ai.ini` has `TicksUntilAISeesIntoShroud`.
- Difficulty: the rules give each level a percentage for prices and building times (easy 50% and 75%, hard 125% both). Comments there say that the computer
  gets the easy prices when the player chooses hard, and the other way round. We take it that the player gets those of the chosen level, and that the times go
  with the prices; upgrades, repairs and sales follow as well. The computer thinks the same way on every level. The original also slows it down
  by tech level (`ai_difficulty.ini`), which is not used here.
  The levels are far apart: computer against computer, on 9 maps, the side with the easy prices won every game, and with equal prices it was 3 to 3, with 3 undecided.
- Sound: volumes, how often the announcer repeats itself and how many sounds play at once are our choice. Nobody has compared it with the original by ear yet.
- Balance between the houses, computer against computer: over 198 games in three slightly different setups the Ordos won 85 and lost 82 with saboteurs, and won 83
  and lost 80 without. Single sets of 66 games ranged from 21 to 33 wins, so smaller differences than that say little.
- Determinism is tested within one process, not yet across machines.

## How the computer plays

It builds its base, harvests, replaces lost harvesters and a lost construction yard, repairs damaged buildings and defends its base. While its army keeps
up with the enemy's it saves for more harvesters, a second refinery, upgrades and the starport for the strongest tanks. It attacks when it is stronger,
gathers its units on the way and goes for production buildings first. Badly damaged units go home if they can recover there: by themselves, or at a
repair vehicle. Aircraft raid where the least can shoot back.

`Emperor.Import skirmish` lets it play itself. Of 33 matches Atreides against Harkonnen, 27 have a winner within 24000 ticks; small changes move such
numbers by a few games by chance. The maps M45, M46, M47, M48, M50 and M51 have no spice, so nobody earns anything there.
