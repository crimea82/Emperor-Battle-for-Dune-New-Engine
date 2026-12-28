using System.Text;
using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>
/// Sets up a two-player game on an original map: Atreides (player 0) against Harkonnen (player 1).
/// The original starts with a construction vehicle; ours starts with the construction yard already standing.
/// </summary>
public sealed class OriginalSkirmish
{
    public required World World { get; init; }
    public required MapFile Map { get; init; }
    /// <summary>The map's folder.</summary>
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<Cell> Starts { get; init; }

    /// <summary>Slower and with wider eyes than the built-in game's, to suit larger maps.</summary>
    public static ComputerSettings Computer { get; } =
        new(ThinkInterval: 20, FirstAttackTick: 240 * OriginalRules.TicksPerSecond, FirstWave: 8, WaveGrowth: 3, MaxWave: 24, DefendRadius: 24, NoticeRadius: 14);

    /// <summary>Ids of the multiplayer maps, such as "M8", with their folder.</summary>
    public static SortedDictionary<string, string> Maps(string data)
    {
        var maps = new SortedDictionary<string, string>(Comparer<string>.Create((a, b) => (a.Length, a).CompareTo((b.Length, b))));
        foreach (string folder in Directory.GetDirectories(Path.Combine(data, "MAPS0001"), "#M*"))
            maps[Path.GetFileName(folder)[1..].Split(' ', '_')[0]] = folder;
        return maps;
    }

    /// <param name="data">Folder with the extracted archives.</param>
    /// <param name="fullBase">Start with a working base and harvesters instead of just the construction yard.</param>
    public static OriginalSkirmish Create(string data, string mapId, bool fullBase = false)
    {
        if (!Maps(data).TryGetValue(mapId, out string? folder)) throw new ArgumentException($"There is no map {mapId}.");
        MapFile file = MapFile.Parse(File.ReadAllBytes(Path.Combine(folder, "test.xbf")));
        var rules = new OriginalRules(RulesFile.Parse(File.ReadAllText(Path.Combine(data, "MODEL0001", "Rules.txt"), Encoding.Latin1)));

        // Spice bytes are only ever 0 or 255 in the original maps: no spice, or a full tile.
        var grid = new GridMap(file.Width, file.Height, file.Tiles.Select(t => (Terrain)t).ToArray(),
            (file.Spice.Length > 0 ? file.Spice : new byte[file.Tiles.Length]).Select(s => s * rules.SpiceValue / 255).ToArray());
        var world = new World(grid);

        var all = file.StartPositions.Select(p => new Cell(p.X, p.Y)).ToList();
        if (all.Count < 2) throw new InvalidDataException($"Map {mapId} has fewer than two start positions.");
        Cell first = all[0];
        Cell[] starts = [first, all.MaxBy(c => (c.X - first.X) * (c.X - first.X) + (c.Y - first.Y) * (c.Y - first.Y))];
        string[] houses = ["AT", "HK"];
        string[][] escorts = [["ATInfantry", "ATInfantry", "ATInfantry", "ATTrike", "ATTrike"], ["HKLightInf", "HKLightInf", "HKLightInf", "HKBuzzsaw", "HKBuzzsaw"]];
        for (int i = 0; i < 2; i++)
        {
            Player player = world.AddPlayer(5000);
            foreach (string building in fullBase ? new[] { "ConYard", "Refinery", "Barracks", "Factory", "SmWindtrap" } : ["ConYard"])
                Place(world, player, rules.Building(houses[i] + building), starts[i]);
            foreach (string unit in (fullBase ? new[] { "Harvester", "Harvester" } : []).Concat(escorts[i]))
                Place(world, player, rules.Unit(unit), starts[i]);
        }
        return new OriginalSkirmish { World = world, Map = file, Name = Path.GetFileName(folder), Folder = folder, Starts = starts };
    }

    private static void Place(World world, Player player, BuildingType type, Cell near)
    {
        // Prefer a free strip all around, so that units can get between buildings.
        foreach (int gap in new[] { 2, 1, 0 })
            if (Placement.Find(world, type, near, gap, 40) is { } site)
            {
                world.AddBuilding(player, type, site);
                return;
            }
        throw new InvalidDataException($"No room for {type.Name} near {near}.");
    }

    private static void Place(World world, Player player, UnitType type, Cell near)
    {
        foreach (Cell c in Placement.Around(near, 40))
        {
            if (!world.Map.CanPass(c, type.MoveClass) || world.Map.BuildingAt(c) != 0) continue;
            // Leave as much room as the unit looks like it needs.
            if (Placement.Around(c, type.Size).Any(n => world.Map.Contains(n) && world.OccupantAt(n) != 0)) continue;
            world.AddUnit(player, type, c);
            return;
        }
        throw new InvalidDataException($"No room for {type.Name} near {near}.");
    }
}
