using System.Text;
using Emperor.Sim;

namespace Emperor.Assets;

/// <summary>Who plays. Sides of the same team are allies.</summary>
/// <param name="Minor">The minor houses on its side; null for none.</param>
public sealed record Seat(House House, int Team, IReadOnlyList<MinorHouse>? Minor = null);

/// <summary>
/// Sets up a game on an original map, by default Atreides (player 0) against Harkonnen (player 1).
/// Each side starts with a construction vehicle and an escort.
/// </summary>
public sealed class OriginalSkirmish
{
    public required World World { get; init; }
    public required MapFile Map { get; init; }
    /// <summary>The map's folder.</summary>
    public required string Folder { get; init; }
    public required string Name { get; init; }
    public required IReadOnlyList<Cell> Starts { get; init; }
    /// <summary>For <see cref="World.SetWorms"/>, which is not done yet.</summary>
    public WormRules? Worms { get; init; }

    /// <summary>Slower and with wider eyes than the built-in game's, to suit larger maps.</summary>
    public static ComputerSettings Computer { get; } =
        new(ThinkInterval: 20, FirstAttackTick: 4800, FirstWave: 8, WaveGrowth: 3, MaxWave: 24, DefendRadius: 24, NoticeRadius: 14);

    /// <summary>The computer sees no more than a person at first, then everything: TicksUntilAISeesIntoShroud in the original's ai.ini.</summary>
    public const int ComputerSeesAllFrom = 3000;

    /// <summary>Ids of the multiplayer maps, such as "M8", with their folder.</summary>
    public static SortedDictionary<string, string> Maps(string data)
    {
        var maps = new SortedDictionary<string, string>(Comparer<string>.Create((a, b) => (a.Length, a).CompareTo((b.Length, b))));
        foreach (string folder in Directory.GetDirectories(Path.Combine(data, "MAPS0001"), "#M*"))
            maps[Path.GetFileName(folder)[1..].Split(' ', '_')[0]] = folder;
        return maps;
    }

    /// <param name="data">Folder with the extracted archives.</param>
    /// <param name="fullBase">Start with a working base and harvesters instead of a construction vehicle.</param>
    /// <param name="difficulty">For the first player and allies; the others get the opposite.</param>
    public static OriginalSkirmish Create(string data, string mapId, bool fullBase = false, int techLevel = World.MaxTechLevel, House? first = null, House? second = null, Difficulty difficulty = Difficulty.Normal) =>
        Create(data, mapId, [new(first ?? House.Atreides, 0), new(second ?? House.Harkonnen, 1)], fullBase, techLevel, difficulty);

    /// <summary>How many can play on a map.</summary>
    public static int Room(string data, string mapId) => Maps(data).TryGetValue(mapId, out string? folder) ? MapFile.Parse(File.ReadAllBytes(Path.Combine(folder, "test.xbf"))).StartPositions.Count : 0;

    /// <summary>The first player gets the first place, allies the ones close to it, and enemies those far away.</summary>
    private static List<Cell> Places(List<Cell> all, IReadOnlyList<Seat> sides)
    {
        static int Between(Cell a, Cell b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);
        var left = all.ToList();
        var places = new Cell[sides.Count];
        foreach (int i in Enumerable.Range(0, sides.Count).OrderBy(i => i == 0 ? 0 : sides[i].Team == sides[0].Team ? 1 : 2))
        {
            places[i] = i == 0 ? left[0] : sides[i].Team == sides[0].Team ? left.MinBy(c => Between(c, places[0])) : left.MaxBy(c => Between(c, places[0]));
            left.Remove(places[i]);
        }
        return places.ToList();
    }

    public static OriginalSkirmish Create(string data, string mapId, IReadOnlyList<Seat> players, bool fullBase = false, int techLevel = World.MaxTechLevel, Difficulty difficulty = Difficulty.Normal)
    {
        if (!Maps(data).TryGetValue(mapId, out string? folder)) throw new ArgumentException($"There is no map {mapId}.");
        MapFile file = MapFile.Parse(File.ReadAllBytes(Path.Combine(folder, "test.xbf")));
        RulesFile values = RulesFile.Parse(File.ReadAllText(Path.Combine(data, "MODEL0001", "Rules.txt"), Encoding.Latin1));
        // Each side has its own prices and building times.
        OriginalRules[] sides = players.Select(p => new OriginalRules(values, p.Team == players[0].Team ? difficulty : difficulty.ForComputer(), p.Minor)).ToArray();

        // Spice bytes are only ever 0 or 255 in the original maps: no spice, or a full tile.
        var grid = new GridMap(file.Width, file.Height, file.Tiles.Select(t => (Terrain)t).ToArray(),
            (file.Spice.Length > 0 ? file.Spice : new byte[file.Tiles.Length]).Select(s => s * sides[0].SpiceValue / 255).ToArray(), file.TileHeights());
        var world = new World(grid) { Ground = sides[0].Ground(), Infantry = sides[0].Infantry(), Market = sides[0].Market() };

        var all = file.StartPositions.Select(p => new Cell(p.X, p.Y)).ToList();
        if (all.Count < players.Count) throw new InvalidDataException($"Map {mapId} has only {all.Count} start positions.");
        List<Cell> starts = Places(all, players);
        House[] houses = players.Select(p => p.House).ToArray();
        for (int i = 0; i < players.Count; i++)
        {
            Player player = world.AddPlayer(5000, sides[i].Building(houses[i].Code + "ConYard"), techLevel, players[i].Team);
            Settle(world, player, sides[i], houses[i], starts[i], fullBase);
        }
        return new OriginalSkirmish { World = world, Map = file, Name = Path.GetFileName(folder), Folder = folder, Starts = starts, Worms = sides[0].Worms() };
    }

    /// <summary>What a player begins with.</summary>
    internal static void Settle(World world, Player player, OriginalRules rules, House house, Cell start, bool fullBase)
    {
        BuildingType yard = player.Yard!;
        Cell? keepFree = null;
        if (fullBase)
        {
            foreach (string building in new[] { "ConYard", "Refinery", "Barracks", "Factory", "SmWindtrap" })
                Place(world, player, rules.Building(house.Code + building), start);
        }
        else
        {
            // Where it can be deployed at once, and with room for more buildings around it.
            keepFree = Placement.Find(world, yard, start, 2, 40) ?? Placement.Find(world, yard, start, 0, 40) ??
                throw new InvalidDataException($"No room for {yard.Name} near {start}.");
            world.AddUnit(player, yard.PacksInto!, new Cell(keepFree.Value.X + yard.Width / 2, keepFree.Value.Y + yard.Height / 2));
        }
        foreach (string unit in (fullBase ? new[] { "Harvester", "Harvester" } : []).Concat(house.Escort))
            Place(world, player, rules.Unit(unit), start, c => keepFree is not { } k ||
                c.X < k.X || c.Y < k.Y || c.X >= k.X + yard.Width || c.Y >= k.Y + yard.Height);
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

    private static void Place(World world, Player player, UnitType type, Cell near, Func<Cell, bool> allowed)
    {
        foreach (Cell c in Placement.Around(near, 40))
        {
            if (!world.Map.CanPass(c, type.MoveClass) || world.Map.BuildingAt(c) != 0 || !allowed(c)) continue;
            // Leave as much room as the unit looks like it needs.
            if (Placement.Around(c, type.Size).Any(n => world.Map.Contains(n) && world.OccupantAt(n) != 0)) continue;
            world.AddUnit(player, type, c);
            if (type.ComesWith is { } extra) world.AddUnit(player, extra, c);
            return;
        }
        throw new InvalidDataException($"No room for {type.Name} near {near}.");
    }
}
