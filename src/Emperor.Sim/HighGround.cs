namespace Emperor.Sim;

/// <summary>What the ground does for whoever stands on it.</summary>
/// <param name="HeightRange">Range gained for each level that a shooter stands above its target.</param>
/// <param name="RockRange">Range that infantry gains on infantry rock.</param>
/// <param name="RockDamage">Percent more damage that it deals there.</param>
/// <param name="RockDamageTaken">Percent of the damage that still gets through to it there.</param>
public sealed record GroundRules(int HeightRange = 0, int RockRange = 0, int RockDamage = 0, int RockDamageTaken = 100);

public sealed partial class World
{
    /// <summary>Without any, the ground makes no difference to a fight.</summary>
    public GroundRules Ground { get; init; } = new();

    private static Cell CellOf((int X, int Y) at) => new(at.X / CellSize, at.Y / CellSize);

    /// <summary>Only infantry gets there on foot; aircraft above it do not count.</summary>
    private bool IsOnInfantryRock(Entity e, (int X, int Y) at) => e is Unit { Type.MoveClass.Flies: false } && Map.TerrainAt(CellOf(at)) == Terrain.InfantryRock;

    /// <summary>The level somebody stands on, or null if he is in the air.</summary>
    private int? LevelOf(Entity e) => e is Unit { Type.MoveClass.Flies: true } ? null : Map.LevelAt(CellOf(e switch
    {
        Unit u => u.Position,
        Worm w => w.Position,
        _ => Centre((Building)e),
    }));

    private static bool GainsFromHeight(Entity shooter) => shooter is Unit u ? u.Type.HeightBonus && !u.Type.MoveClass.Flies : ((Building)shooter).Type.HeightBonus;

    /// <summary>How far a weapon carries from there to the target.</summary>
    private int ReachOf(Entity shooter, (int X, int Y) from, Entity target, Weapon weapon)
    {
        int range = weapon.Range + (IsOnInfantryRock(shooter, from) ? Ground.RockRange : 0);
        if (Ground.HeightRange == 0 || !GainsFromHeight(shooter) || LevelOf(target) is not { } low) return range;
        return range + Math.Max(0, Map.LevelAt(CellOf(from)) - low) * Ground.HeightRange;
    }

    /// <summary>The most that <see cref="ReachOf"/> can be from anywhere on the map.</summary>
    private int LongestReach(Unit shooter, Entity target, Weapon weapon) => weapon.Range +
        (shooter.Type.MoveClass.Flies ? 0 : (TerrainRules.CanPass(Terrain.InfantryRock, shooter.Type.MoveClass) ? Ground.RockRange : 0) + (GainsFromHeight(shooter) && LevelOf(target) is { } low ? Math.Max(0, Map.TopLevel - low) * Ground.HeightRange : 0));

    private bool Reaches(Entity shooter, (int X, int Y) from, Entity target, Weapon weapon) => InRange(from, target, ReachOf(shooter, from, target, weapon));
}
