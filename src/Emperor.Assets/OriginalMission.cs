using System.Text;
using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>Everything that decides how a mission of the campaign begins.</summary>
/// <param name="Map">Id of its map, such as "T5" for the fifth territory.</param>
/// <param name="Entry">Name in the original's list of missions; null for a plain battle.</param>
/// <param name="IsBattle">Both sides have bases, and the script only adds to that. Otherwise it brings everything.</param>
/// <param name="Defends">The player already has a base there, instead of the enemy.</param>
/// <param name="Neighbours">How many territories next to it can send reserves: the player's and the enemy's.</param>
public sealed record MissionStart(string Map, string? Entry, string House, string Enemy, bool IsBattle, bool Defends, int TechLevel, IReadOnlyList<string> Minor, IReadOnlyList<int> Neighbours);

/// <summary>Sets up missions with the original's maps and scripts.</summary>
public static class OriginalMission
{
    /// <summary>More sides than any original script adds.</summary>
    public const int MostSides = 20;
    /// <summary>Whoever attacks a stronghold gets some time to settle; our own choice, as the original leaves that to its computer player.</summary>
    public static IReadOnlyList<ComputerPlayer> Computers(MissionStart start) => Enumerable.Range(1, MostSides)
        .Select(p => new ComputerPlayer(p, p == 1 && start.IsBattle && !start.Defends ? OriginalSkirmish.Computer with { FirstAttackTick = 9000, FirstWave = 6, WaveGrowth = 2 } : OriginalSkirmish.Computer)).ToList();

    private const int ReserveInterval = 3 * 60 * OriginalRules.TicksPerSecond; // our own choice, like all about reserves

    public static bool Available(string data) => new[] { "MISSIONS0001/header.tok", "CAMPAIGN0001/PhaseRules.txt" }.All(f => File.Exists(Path.Combine(data, f))) && Directory.Exists(Path.Combine(data, "STRINGS0001"));

    /// <summary>Ids of the maps that belong to the campaign, with their folders.</summary>
    public static IReadOnlyDictionary<string, string> Maps(string data)
    {
        var maps = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (string folder in Directory.GetDirectories(Path.Combine(data, "MAPS0001"), "#*").Where(f => !Path.GetFileName(f).StartsWith("#M")))
            maps[Path.GetFileName(folder)[1..].Split(' ', '_')[0]] = folder;
        return maps;
    }

    public static OriginalSkirmish Create(string data, MissionStart start, Difficulty difficulty, ulong seed)
    {
        if (!Maps(data).TryGetValue(start.Map, out string? folder)) throw new InvalidDataException($"There is no map {start.Map}.");
        MapFile file = MapFile.Parse(File.ReadAllBytes(Path.Combine(folder, "test.xbf")));
        string text = File.ReadAllText(Path.Combine(data, "MODEL0001", "Rules.txt"), Encoding.Latin1);
        RulesFile values = RulesFile.Parse(text);
        House mine = Side(start.House), theirs = Side(start.Enemy);
        var rules = new OriginalRules(values, difficulty, start.Minor.Select(m => MinorHouse.Find(m)!).ToList());
        var enemies = new OriginalRules(values, difficulty.ForComputer());
        var world = new World(new GridMap(file.Width, file.Height, file.Tiles.Select(t => (Terrain)t).ToArray(),
            (file.Spice.Length > 0 ? file.Spice : new byte[file.Tiles.Length]).Select(s => s * rules.SpiceValue / 255).ToArray(), file.TileHeights()))
        { Ground = rules.Ground(), Infantry = rules.Infantry(), Market = rules.Market() };
        Player player = world.AddPlayer(start.IsBattle || start.Map.StartsWith('A') ? 5000 : 0, rules.Building(mine.Code + "ConYard"), start.TechLevel);
        Player enemy = world.AddPlayer(start.IsBattle || start.Map.StartsWith('A') ? 5000 : 0, enemies.Building(theirs.Code + "ConYard"), start.TechLevel);

        List<Cell> Points(string name) => file.Markers.GetValueOrDefault(name)?.Select(p => new Cell(Math.Clamp(p.X, 0, file.Width - 1), Math.Clamp(p.Y, 0, file.Height - 1))).ToList() ?? [];
        List<Cell> bases = Points("Base/Primary");
        if (bases.Count == 0) bases = Points("Base/Default");
        if (start.IsBattle)
        {
            if (bases.Count < 2) bases = bases.Concat(Points("Base/Default")).Distinct().ToList();
            if (bases.Count < 2) throw new InvalidDataException($"Map {start.Map} has no room for two bases.");
            static int Between(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
            // Capitals stand ready on their maps. Elsewhere whoever holds the territory has the first place, and the attacker the one furthest away.
            MapBuilding? capital = file.Buildings.FirstOrDefault(b => b.Owner == 1 && b.Name.EndsWith("ConYard", StringComparison.OrdinalIgnoreCase));
            Cell held = capital != null ? bases.MinBy(b => Between(b, new Cell(capital.X, capital.Y))) : bases[0], other = bases.MaxBy(b => Between(b, held));
            Cell[] used = start.Defends ? [held, other] : [other, held];
            bases = used.Concat(bases.Except(used)).ToList();
            OriginalSkirmish.Settle(world, player, rules, mine, bases[0], fullBase: start.Defends);
            if (capital == null) OriginalSkirmish.Settle(world, enemy, enemies, theirs, bases[1], fullBase: !start.Defends);
            // Scripts often ask for a place that nobody uses.
            if (bases.Count == 2) bases.Add(Points("Resource/Spice").Concat(Points("Base/Default")).DefaultIfEmpty(new Cell(file.Width / 2, file.Height / 2)).MaxBy(p => Math.Min(Between(p, held), Between(p, other))));
        }
        else
        {
            // The default place is the stronghold that is attacked on the homeworlds, and the person's everywhere else.
            List<Cell> all = Points("Base/Primary").Take(1).Concat(Points("Base/Default").Take(1)).DefaultIfEmpty(new Cell(file.Width / 2, file.Height / 2)).ToList();
            if (start.Map[0] is not ('A' or 'D')) all.Reverse();
            bases = [all[0], all[^1], all[^1]]; // the person's, the enemy's, and one for whoever asks
            // Nothing to harvest there, but a yard and some money to build with; our own choice.
            if (start.Map.StartsWith('A')) OriginalSkirmish.Settle(world, player, rules, mine, bases[0], fullBase: false);
        }

        IReadOnlyList<ScriptStep> script = [];
        if (start.Entry is { } entry)
        {
            string path = Path.Combine(data, "MISSIONS0001", entry + ".tok");
            // The list and the files do not always agree about capital letters.
            path = File.Exists(path) ? path : Directory.GetFiles(Path.Combine(data, "MISSIONS0001")).FirstOrDefault(f => Path.GetFileName(f).Equals(entry + ".tok", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException($"There is no script {entry}.");
            script = MissionFile.Parse(File.ReadAllBytes(path));
        }
        IReadOnlyList<string> names = MissionFile.NamesIn(text);
        var things = MissionFile.ThingsIn(script).ToDictionary(id => id, id => ThingOf(id < names.Count ? names[id] : "", rules));
        var points = Enumerable.Range(1, 24).Select(n => file.Markers.FirstOrDefault(m => m.Key.EndsWith($"/Script{n}", StringComparison.OrdinalIgnoreCase)).Value is [var p, ..]
            ? new Cell(Math.Clamp(p.X, 0, file.Width - 1), Math.Clamp(p.Y, 0, file.Height - 1)) : (Cell?)null).ToList();
        var reserves = new List<Reserves>();
        for (int p = 0; start.IsBattle && p < 2 && p < start.Neighbours.Count; p++)
            if (start.Neighbours[p] > 0) reserves.Add(new Reserves(p, GroupOf(p == 0 ? mine : theirs, start.TechLevel).Select((p == 0 ? rules : enemies).Unit).ToList(), ReserveInterval, start.Neighbours[p]));
        if (rules.Worms() is { } worms) world.SetWorms(worms, seed);
        world.StartMission(new MissionSetup(script, things, points, bases, Points("Entrance/Connected_Entrance"), start.IsBattle, reserves, ObjectsOn(file, rules, enemies)), seed);
        return new OriginalSkirmish { World = world, Map = file, Name = Path.GetFileName(folder), Folder = folder, Starts = bases.Count > 0 ? bases : [new Cell(file.Width / 2, file.Height / 2)], Worms = rules.Worms() };
    }

    /// <summary>What the map file itself holds: strongholds, civilians, wrecks and crates.</summary>
    private static List<MissionObject> ObjectsOn(MapFile file, OriginalRules rules, OriginalRules enemies)
    {
        var objects = new List<MissionObject>();
        var things = new Dictionary<(string, bool), MissionThing>();
        foreach (MapBuilding b in file.Buildings)
        {
            var cell = new Cell(b.X, b.Y);
            if (b.X < 0 || b.Y < 0 || b.X >= file.Width || b.Y >= file.Height) continue;
            int player = Math.Clamp(b.Owner, 0, 2); // 3 is for wrecks, which belong to nobody either
            if (b.Name.EndsWith("Crate", StringComparison.OrdinalIgnoreCase))
            {
                string inside = b.Name[..^5];
                UnitType? gift = Gifts.TryGetValue(inside, out string? unit) ? ThingOf(unit, rules).Unit : null;
                objects.Add(new(player, cell, null, new Crate(0, cell, gift == null ? World.CrateCash : 0, gift)));
                continue;
            }
            if (!things.TryGetValue((b.Name, player == 1), out MissionThing? thing)) things[(b.Name, player == 1)] = thing = ThingOf(b.Name, player == 1 ? enemies : rules);
            if (thing.Unit != null || thing.Building != null) objects.Add(new(player, cell, thing));
        }
        return objects;
    }

    private static readonly Dictionary<string, string> Gifts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sardaukar"] = "IMSardaukar", ["ADVSardaukar"] = "IMADVSardaukar", ["Leech"] = "TLLeech", ["Contaminator"] = "TLContaminator", ["Infiltrator"] = "IXInfiltrator", ["Projector"] = "IXProjector", ["Niab"] = "GUNIABTank",
    };

    private static House Side(string name) => House.Find(name) ?? throw new InvalidDataException($"There is no house {name}.");

    /// <summary>Some things that scripts mention are only there to be looked at, and some have no usable rules.</summary>
    private static MissionThing ThingOf(string name, OriginalRules rules)
    {
        if (name.Length == 0) return new("");
        try
        {
            return rules.KindOf(name) switch
            {
                "BuildingTypes" => new(name, Building: rules.Building(name)),
                "UnitTypes" => new(name, Unit: rules.Unit(name)),
                "BulletTypes" => new(name, Bomb: rules.BombOf(name)),
                _ => new(name),
            };
        }
        catch (InvalidDataException)
        {
            return new(name);
        }
    }

    /// <summary>A small group that suits the time; our own choice.</summary>
    private static IEnumerable<string> GroupOf(House house, int techLevel)
    {
        string[] better = house == House.Atreides ? ["ATMongoose", "ATMinotaurus"] : house == House.Harkonnen ? ["HKAssault", "HKMissile"] : ["ORLaserTank", "ORKobra"];
        return house.Escort.Concat(techLevel >= 3 ? better.Take(1) : []).Concat(techLevel >= 6 ? better.Skip(1) : []);
    }
}
