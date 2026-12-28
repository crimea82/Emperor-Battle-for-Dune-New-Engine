using Emperor.Sim;

namespace Emperor.Game;

/// <summary>A built-in skirmish with invented stats, used until original maps and rules can be imported.</summary>
public static class Scenario
{
    public const int Human = 0;
    public const int Enemy = 1;
    private const int Size = 48;

    private static readonly Dictionary<string, int> Versus = new() { ["None"] = 40, ["Building"] = 60 };
    private static readonly Weapon Cannon = new("Cannon", 40, 5 * World.CellSize, 40, ArmourPercent: Versus);
    private static readonly Weapon Rifle = new("Rifle", 6, 4 * World.CellSize, 12, HitsAir: true,
        ArmourPercent: new Dictionary<string, int> { ["Heavy"] = 40, ["Building"] = 30 });

    public static readonly UnitType Harvester = new("Harvester", MoveClass.Vehicle, 80, 600, 6, 12, 600, "Heavy", Cost: 1000, BuildTicks: 400);
    public static readonly UnitType Tank = new("Tank", MoveClass.Vehicle, 110, MaxHealth: 300, Armour: "Heavy", Weapon: Cannon, Cost: 700, BuildTicks: 250);
    public static readonly UnitType Infantry = new("Infantry", MoveClass.Infantry, 60, MaxHealth: 80, Weapon: Rifle, Cost: 100, BuildTicks: 75);
    public static readonly BuildingType Refinery = new("Refinery", 3, 2, new Cell(1, 2), 1500);
    public static readonly BuildingType Barracks = new("Barracks", 2, 2, MaxHealth: 900, Produces: new[] { Infantry }, Exit: new Cell(0, 2));
    public static readonly BuildingType Factory = new("Factory", 3, 2, MaxHealth: 1400, Produces: new[] { Tank, Harvester }, Exit: new Cell(1, 2));

    public static World Create()
    {
        var world = new World(CreateMap());
        Player human = world.AddPlayer(1000), enemy = world.AddPlayer(1000);

        world.AddBuilding(human, Refinery, new(8, 34));
        world.AddBuilding(human, Barracks, new(5, 30));
        world.AddBuilding(human, Factory, new(8, 39));
        world.AddUnit(human, Harvester, new(13, 34));
        world.AddUnit(human, Harvester, new(13, 36));
        for (int i = 0; i < 4; i++) world.AddUnit(human, Tank, new(9 + 2 * i, 30));
        for (int i = 0; i < 4; i++) world.AddUnit(human, Infantry, new(10 + 2 * i, 28));

        world.AddBuilding(enemy, Refinery, new(37, 9));
        world.AddBuilding(enemy, Barracks, new(31, 8));
        world.AddBuilding(enemy, Factory, new(40, 5));
        world.AddUnit(enemy, Harvester, new(35, 10));
        world.AddUnit(enemy, Harvester, new(35, 12));
        for (int i = 0; i < 3; i++) world.AddUnit(enemy, Tank, new(33 + 3 * i, 15));
        for (int i = 0; i < 3; i++) world.AddUnit(enemy, Infantry, new(32 + 3 * i, 17));
        return world;
    }

    private static GridMap CreateMap()
    {
        var terrain = new Terrain[Size * Size];
        var spice = new int[Size * Size];
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                bool Near(int cx, int cy, int r) => (x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r;

                if (Near(11, 36, 10) || Near(37, 11, 9)) terrain[i] = Terrain.Rock;
                if (Near(8, 14, 5)) terrain[i] = Terrain.Dustbowl;
                if (Near(38, 38, 4)) terrain[i] = Terrain.InfantryRock;
                // A diagonal ridge with a gap in the middle.
                int ridge = y - 20 - (x - 24) / 4;
                if (ridge is 0 or 1 && x is >= 10 and <= 40 && x is < 22 or > 27 && x is >= 10 and <= 40) terrain[i] = Terrain.Cliff;
                if (terrain[i] == Terrain.Sand && (Near(27, 34, 5) || Near(22, 8, 5))) spice[i] = 300;
            }
        return new GridMap(Size, Size, terrain, spice);
    }
}
