namespace Emperor.Sim;

/// <summary>Tile types, numbered as in the Emperor map format.</summary>
public enum Terrain : byte
{
    Sand = 0, Rock = 1, Cliff = 2, NonBuildRock = 3,
    InfantryRock = 4, Dustbowl = 5, MapEdge = 6, Ramp = 7,
}

/// <summary>How a unit gets around: a bit per passable <see cref="Terrain"/> type, or flying over everything.</summary>
public readonly record struct MoveClass(byte Passable, bool Flies = false)
{
    public static readonly MoveClass Vehicle = Over(Terrain.Sand, Terrain.Rock, Terrain.NonBuildRock, Terrain.Dustbowl, Terrain.Ramp);
    public static readonly MoveClass Infantry = new((byte)(Vehicle.Passable | 1 << (int)Terrain.InfantryRock));
    public static readonly MoveClass Air = new(0, true);

    public static MoveClass Over(params Terrain[] types)
    {
        int bits = 0;
        foreach (Terrain t in types) bits |= 1 << (int)t;
        return new MoveClass((byte)bits);
    }
}

public static class TerrainRules
{
    public static bool IsBuildable(Terrain t) => t == Terrain.Rock;

    public static bool CanPass(Terrain t, MoveClass c) => c.Flies || (c.Passable >> (int)t & 1) != 0;

    /// <summary>
    /// Percent cost of entering a tile. Must be at least 100 (the pathfinder's heuristic relies on it).
    /// Adapted from CorrinoEngine's MapNavigationData.cs (GPL-3.0); not found in the original rules, so unverified.
    /// </summary>
    public static int Cost(Terrain t, MoveClass c) => c.Flies ? 100 : t switch
    {
        Terrain.Sand => 115,
        Terrain.InfantryRock => 120,
        Terrain.Ramp => 125,
        Terrain.Dustbowl => 135,
        _ => 100,
    };
}
