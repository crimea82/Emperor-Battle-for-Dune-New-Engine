using Emperor.Sim;

namespace Emperor.Sim.Tests;

internal static class TestMaps
{
    // Placeholder stats: the real ones come from the original game's rules.
    public static readonly Weapon Cannon = new("Cannon", Damage: 40, Range: 3 * World.CellSize, ReloadTicks: 20,
        ArmourPercent: new Dictionary<string, int> { ["None"] = 50 });
    public static readonly Weapon Flak = new("Flak", Damage: 10, Range: 4 * World.CellSize, ReloadTicks: 5, HitsGround: false, HitsAir: true);
    public static readonly UnitType FlakTrack = new("Flak track", MoveClass.Vehicle, 200, Weapon: Flak);
    public static readonly UnitType Harvester = new("Harvester", MoveClass.Vehicle, 128, 200, 5, 10);
    public static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 200, MaxHealth: 300, Armour: "Heavy", Weapon: Cannon);
    public static readonly UnitType Infantry = new("Infantry", MoveClass.Infantry, 90);
    public static readonly UnitType Flyer = new("Flyer", MoveClass.Air, 300);
    public static readonly BuildingType Refinery = new("Refinery", 3, 2, new Cell(1, 2));

    /// <summary>. sand, * sand with spice, # rock, X cliff, i infantry rock, d dustbowl</summary>
    public static GridMap Parse(int spicePerTile, params string[] rows)
    {
        string all = string.Concat(rows);
        return new GridMap(rows[0].Length, rows.Length,
            all.Select(c => c switch
            {
                '.' or '*' => Terrain.Sand,
                '#' => Terrain.Rock,
                'X' => Terrain.Cliff,
                'i' => Terrain.InfantryRock,
                'd' => Terrain.Dustbowl,
                _ => throw new ArgumentException($"Unknown tile {c}"),
            }).ToArray(),
            all.Select(c => c == '*' ? spicePerTile : 0).ToArray());
    }

    public static GridMap Parse(params string[] rows) => Parse(100, rows);

    public static GridMap Base(int spice = 100) => Parse(spice,
        "################",
        "################",
        "################",
        "################",
        "................",
        "....XXXXXX......",
        ".........X......",
        ".........X..***.",
        "............***.",
        "............***.");

    public static void Run(this World world, int ticks)
    {
        for (int i = 0; i < ticks; i++) world.Step();
    }
}
