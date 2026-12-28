using System.Text;
using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>
/// Sets up a two-player game on an original map: Atreides (player 0) against Harkonnen (player 1).
/// The original starts with a construction vehicle; until buildings can be built, each side gets a small base.
/// </summary>
public sealed class OriginalSkirmish
{
    public required World World { get; init; }
    public required MapFile Map { get; init; }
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
    public static OriginalSkirmish Create(string data, string mapId)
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
            foreach (string building in new[] { "ConYard", "Refinery", "Barracks", "Factory" })
                Place(world, player, rules.Building(houses[i] + building), starts[i]);
            foreach (string unit in new[] { "Harvester", "Harvester" }.Concat(escorts[i]))
                Place(world, player, rules.Unit(unit), starts[i]);
        }
        return new OriginalSkirmish { World = world, Map = file, Name = Path.GetFileName(folder), Starts = starts };
    }

    private static void Place(World world, Player player, BuildingType type, Cell near)
    {
        // Prefer a free strip all around, so that units can get between buildings.
        foreach (int gap in new[] { 2, 1, 0 })
        {
            var padded = new BuildingType(type.Name, type.Width + 2 * gap, type.Height + 2 * gap);
            foreach (Cell c in Around(new Cell(near.X - type.Width / 2, near.Y - type.Height / 2), 40))
            {
                if (!world.CanPlace(type, c) || !world.CanPlace(padded, new Cell(c.X - gap, c.Y - gap))) continue;
                world.AddBuilding(player, type, c);
                return;
            }
        }
        throw new InvalidDataException($"No room for {type.Name} near {near}.");
    }

    private static void Place(World world, Player player, UnitType type, Cell near)
    {
        foreach (Cell c in Around(near, 40))
        {
            if (!world.Map.CanPass(c, type.MoveClass) || world.Map.BuildingAt(c) != 0) continue;
            // Leave as much room as the unit looks like it needs.
            if (Around(c, type.Size).Any(n => world.Map.Contains(n) && world.OccupantAt(n) != 0)) continue;
            world.AddUnit(player, type, c);
            return;
        }
        throw new InvalidDataException($"No room for {type.Name} near {near}.");
    }

    /// <summary>Tiles in growing rings.</summary>
    private static IEnumerable<Cell> Around(Cell centre, int radius)
    {
        for (int r = 0; r <= radius; r++)
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                    if (Math.Max(Math.Abs(x), Math.Abs(y)) == r) yield return new Cell(centre.X + x, centre.Y + y);
    }
}
