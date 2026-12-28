namespace Emperor.Sim;

/// <summary>Tile types, numbered as in the Emperor map format.</summary>
public enum Terrain : byte
{
    Sand = 0, Rock = 1, Cliff = 2, NonBuildRock = 3,
    InfantryRock = 4, Dustbowl = 5, MapEdge = 6, Ramp = 7,
}

public enum MoveClass : byte { Infantry, Vehicle, Air }

/// <summary>
/// Pass rules and costs adapted from CorrinoEngine's MapNavigationData.cs (GPL-3.0).
/// They are CorrinoEngine's reading, NOT yet verified against the original game.
/// </summary>
public static class TerrainRules
{
    public static bool IsBuildable(Terrain t) => t == Terrain.Rock;

    public static bool CanPass(Terrain t, MoveClass c) => c == MoveClass.Air || t switch
    {
        Terrain.Sand or Terrain.Rock or Terrain.NonBuildRock or Terrain.Dustbowl or Terrain.Ramp => true,
        Terrain.InfantryRock => c == MoveClass.Infantry,
        _ => false,
    };

    /// <summary>Percent cost of entering a tile. Must be at least 100 (the pathfinder's heuristic relies on it).</summary>
    public static int Cost(Terrain t, MoveClass c) => c == MoveClass.Air ? 100 : t switch
    {
        Terrain.Sand => 115,
        Terrain.InfantryRock => 120,
        Terrain.Ramp => 125,
        Terrain.Dustbowl => 135,
        _ => 100,
    };
}
